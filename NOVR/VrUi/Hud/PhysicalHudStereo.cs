using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.PhysicalHUD.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NOVR.VrUi;

// 0.35 submits its indirect marker draws to this specific camera. Keep that
// camera and the game's weapon/instrument update order, but render the actual
// meshes in each XR eye before NOVR's menus. A duplicate camera misses markers.
// The game's desktop target stays allocated so we can hand it back on exit.
internal sealed class PhysicalHudStereo
{
    private readonly bool _requested;
    private HUDModeManager? _failed;
    private PhysicalHUDRoot? _root;
    private Camera? _main, _overlay;
    private UniversalAdditionalCameraData? _data;
    private List<Camera>? _stack;
    private bool _allowXr, _post;
    private CameraRenderType _type;
    private CameraClearFlags _clear;
    private StereoTargetEyeMask _eyes;
    private static PhysicalHudStereo? _active;

    internal PhysicalHudStereo(bool requested) => _requested = requested;
    internal static bool IsCamera(Camera camera) => _active != null && _active._overlay == camera;
    internal static PhysicalHUDRoot? Current
    {
        get
        {
            var active = _active;
            return active != null && XRSettings.enabled && active._overlay != null && active._overlay.isActiveAndEnabled &&
                active._root != null && active._root == SceneSingleton<PhysicalHUDRoot>.i ? active._root : null;
        }
    }

    // An explicit switch to legacy is always respected. A failed configuration
    // stays on the safe canvas until the next scene, without rebuilding sights
    // on every frame. The game initializes the physical rig in LateUpdate (3).
    internal bool RequestedFor(HUDModeManager mode) => _requested && !ReferenceEquals(mode, _failed) &&
        mode.CurrentMode == HUDMode.Physical3D;

    internal bool Present(HUDModeManager mode)
    {
        if (!RequestedFor(mode) || !XRSettings.enabled)
        {
            Release();
            return true;
        }
        var state = SceneSingleton<CameraStateManager>.i;
        if (state == null || CameraStateManager.cameraMode != CameraMode.cockpit || DynamicMap.mapMaximized ||
            state.followingUnit is not Aircraft aircraft || aircraft.disabled ||
            aircraft.cockpit == null || aircraft.cockpit.IsDetached())
        {
            Release();
            return true;
        }
        var root = SceneSingleton<PhysicalHUDRoot>.i;
        var main = APIBus.MainCamera;
        var ui = APIBus.CockpitHudCamera;
        if (root == null || !root.isActiveAndEnabled || root.CurrentAircraft != aircraft ||
            root.HUDOverlayCamera == null || !root.HUDOverlayCamera.isActiveAndEnabled || root.HUDRenderTexture == null)
            return Fail(mode, "native HUD rig unavailable");
        var overlay = root.HUDOverlayCamera;
        if (main == null || main != state.mainCamera || !main.isActiveAndEnabled || ui == null ||
            overlay == main || overlay == ui || (overlay.cullingMask & (1 << 9)) == 0)
            return Fail(mode, "tracked base camera or HUD layer unavailable");
        var baseData = main.GetComponent<UniversalAdditionalCameraData>();
        var data = overlay.GetComponent<UniversalAdditionalCameraData>();
        if (data == null || !data.clearDepth || baseData == null || baseData.renderType != CameraRenderType.Base ||
            !baseData.allowXRRendering || baseData.cameraStack == null || !baseData.cameraStack.Contains(ui))
            return Fail(mode, "incompatible XR camera stack");

        var stack = baseData.cameraStack;
        if (_root != root || _main != main || _overlay != overlay || _data != data || _stack != stack)
        {
            Release();
            if (stack.Contains(overlay) || data.renderType != CameraRenderType.Base || overlay.targetTexture != root.HUDRenderTexture)
                return Fail(mode, "native HUD camera already redirected");
            _root = root;
            _main = main;
            _overlay = overlay;
            _stack = stack;
            _data = data;
            _type = data.renderType;
            _allowXr = data.allowXRRendering;
            _post = data.renderPostProcessing;
            _clear = overlay.clearFlags;
            _eyes = overlay.stereoTargetEye;
            _active = this;
            Application.onBeforeRender += FollowPose;
            Debug.Log("[NOVR] HUD Physical3D stereo active, native meshes and markers in XR camera stack, desktop glow bypassed.");
        }

        // Handle target reallocation on window resize and a rebuilt UI stack.
        if (overlay.targetTexture != null) overlay.targetTexture = null;
        if (overlay.stereoTargetEye != StereoTargetEyeMask.Both) overlay.stereoTargetEye = StereoTargetEyeMask.Both;
        if (overlay.clearFlags != CameraClearFlags.Depth) overlay.clearFlags = CameraClearFlags.Depth;
        if (data.renderType != CameraRenderType.Overlay) data.renderType = CameraRenderType.Overlay;
        if (!data.allowXRRendering) data.allowXRRendering = true;
        if (data.renderPostProcessing) data.renderPostProcessing = false;
        var index = stack.IndexOf(overlay);
        if (index < 0 || index + 1 != stack.IndexOf(ui))
        {
            if (index >= 0) stack.RemoveAt(index);
            stack.Insert(stack.IndexOf(ui), overlay);
        }
        return true;
    }

    private void FollowPose()
    {
        if (_main != null && _overlay != null && _overlay.isActiveAndEnabled)
            _overlay.transform.SetPositionAndRotation(_main.transform.position, _main.transform.rotation);
    }

    private bool Fail(HUDModeManager mode, string reason)
    {
        _failed = mode;
        Release();
        Debug.LogWarning($"[NOVR] HUD Physical3D fallback to LegacyCanvas, {reason}.");
        return false;
    }

    internal void Release()
    {
        if (!ReferenceEquals(this, _active))
            return;
        _active = null;
        Application.onBeforeRender -= FollowPose;
        _stack?.Remove(_overlay!);
        if (_data != null)
        {
            _data.allowXRRendering = _allowXr;
            _data.renderPostProcessing = _post;
            _data.renderType = _type;
        }
        if (_overlay != null)
        {
            _overlay.stereoTargetEye = _eyes;
            _overlay.clearFlags = _clear;
            if (_overlay.targetTexture == null && _root != null)
                _overlay.targetTexture = _root.HUDRenderTexture;
        }
        _root = null;
        _main = _overlay = null;
        _stack = null;
        _data = null;
    }
}

// Never composite the stale desktop-sized texture over either eye. No other
// renderer feature or camera is disabled, including during native map use.
[HarmonyPatch(typeof(HUDUnifiedGlowFeature), nameof(HUDUnifiedGlowFeature.AddRenderPasses))]
internal static class PhysicalHudGlowPatch
{
    [HarmonyPrefix]
    internal static bool Prefix() => PhysicalHudStereo.Current == null;
}
