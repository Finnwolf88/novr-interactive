using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NOVR.VrUi.Hud;

// Nuclear Option 0.35's Physical3D HUD is real geometry on the HUD layer (9): the HUD
// symbology is collimated ahead of the cockpit, and the helmet symbology (HMD, weapons,
// threat display) around the head. On the desktop a separate base camera draws that
// layer into a screen-sized texture which the post-processing renderer blends over the
// frame. Neither step works in the multi-pass VR stack, so in VR draw the layer directly
// with an overlay camera on the VR flight camera: every eye then sees the symbology at
// its real collimated distance. Glow is not reproduced.
[DefaultExecutionOrder(1000)]
internal sealed class PhysicalHudVrCamera : MonoBehaviour
{
    private const string CameraName = "NOVR Physical HUD Camera";
    // The VR HUD camera while it is drawing, for draws the game aims at its own HUD camera only.
    internal static Camera? Active { get; private set; }
    private static readonly HarmonyLib.AccessTools.FieldRef<PhysicalHUDMarkerManager, float> MarkerScale =
        HarmonyLib.AccessTools.FieldRefAccess<PhysicalHUDMarkerManager, float>("markerScaleMultiplier");
    private Camera? _base;
    private UniversalAdditionalCameraData? _baseData;
    private Camera? _hud;
    private bool _reported;

    internal static void Attach(Camera trackedCamera)
    {
        if (trackedCamera.GetComponent<PhysicalHudVrCamera>() == null)
            trackedCamera.gameObject.AddComponent<PhysicalHudVrCamera>();
    }

    private void Awake()
    {
        _base = GetComponent<Camera>();
        _baseData = GetComponent<UniversalAdditionalCameraData>();
        var go = new GameObject(CameraName);
        go.transform.SetParent(transform, false);
        _hud = go.AddComponent<Camera>();
        _hud.clearFlags = CameraClearFlags.Depth;
        _hud.cullingMask = 1 << (int)LayerHelper.Layers.HUD;
        _hud.nearClipPlane = 0.5f;
        _hud.farClipPlane = 2500f;
        _hud.allowMSAA = false;
        _hud.stereoTargetEye = StereoTargetEyeMask.Both;
        _hud.depth = _base != null ? _base.depth + 0.5f : 0f;
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderType = CameraRenderType.Overlay;
        data.allowXRRendering = true;
        data.renderShadows = false;
        data.renderPostProcessing = false;
        data.requiresDepthOption = CameraOverrideOption.Off;
        data.requiresColorOption = CameraOverrideOption.Off;
        VrCamera.VrCameraManager.IgnoredCameras.Add(_hud);
        _hud.enabled = false;
    }

    private void LateUpdate()
    {
        if (_hud == null || _baseData == null)
            return;
        var root = SceneSingleton<PhysicalHUDRoot>.i;
        var gameCamera = root != null ? root.HUDOverlayCamera : null;
        // Follow the game's own decision of when the physical HUD is shown
        // (cockpit view, attached cockpit, map closed, Physical3D mode).
        var show = XRSettings.enabled && gameCamera != null && gameCamera.enabled && root!.gameObject.activeInHierarchy;
        if (_hud.enabled != show)
            _hud.enabled = show;
        Active = show ? _hud : null;
        var markers = PhysicalHUDMarkerManager.i;
        if (markers != null)
            MarkerScale(markers) = show ? ModConfiguration.Instance.PhysicalHudMarkerScale.Value : 1f;
        var stack = _baseData.cameraStack;
        var index = stack.IndexOf(_hud);
        if (!show)
        {
            if (index >= 0)
                stack.RemoveAt(index);
            return;
        }
        _hud.cullingMask = gameCamera!.cullingMask;
        _hud.farClipPlane = Mathf.Max(gameCamera.farClipPlane, 200f);
        // The VR flight camera must not draw the layer a second time underneath.
        if (_base != null && (_base.cullingMask & _hud.cullingMask) != 0)
            _base.cullingMask &= ~_hud.cullingMask;
        if (index < 0)
        {
            // Draw after the cockpit, before NOVR's own interface camera.
            var uiIndex = stack.FindIndex(c => c != null && c.name == "VrCockpitHudCamera");
            stack.Insert(uiIndex >= 0 ? uiIndex : stack.Count, _hud);
        }
        if (!_reported)
        {
            _reported = true;
            Debug.Log("[NOVR] Drawing the Physical3D HUD in VR (mask 0x" + _hud.cullingMask.ToString("X") + ", far " + _hud.farClipPlane +
                      " m, collimation " + root!.CollimationDistance.ToString("F0") + " m).");
        }
    }

    private void OnDestroy()
    {
        if (Active == _hud)
            Active = null;
        if (_hud != null)
        {
            _baseData?.cameraStack.Remove(_hud);
            Destroy(_hud.gameObject);
        }
    }
}
