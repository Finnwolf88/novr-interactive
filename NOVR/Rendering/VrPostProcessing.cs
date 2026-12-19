using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NOVR.Rendering;

// Nuclear Option 0.35 runs its exposure, colour grading and tonemapping (the game's
// post-processing Volume, which ExposureController darkens in daylight) on a separate
// post-processing overlay camera. That camera turns the multi-pass VR stack black, so
// VrCameraManager leaves it out, and without it the world and the HDR HUD render at full
// exposure, untonemapped: washed out, with bright HUD symbols and the target window clipping
// to white. Run URP's own post-processing on the last world/HUD camera of the VR stack
// instead, reading the game's Volume. NOVR's own interface camera comes after it, untouched.
[DefaultExecutionOrder(1001)]
internal sealed class VrPostProcessing : MonoBehaviour
{
    private static readonly string[] WorldCameraNames = { "cockpitRenderer", "NOVR Physical HUD Camera" };
    private readonly List<UniversalAdditionalCameraData> _owned = new();
    private UniversalAdditionalCameraData? _base;
    private UniversalAdditionalCameraData? _current;
    private bool _reported;
    // A global volume one step above the game's that only overrides post exposure, set to
    // the game's live value plus the VR brightness offset. The game's own exposure control
    // keeps running on its profile untouched.
    private Volume? _boostVolume;
    private ColorAdjustments? _boost;

    internal static void Attach(Camera trackedCamera)
    {
        if (trackedCamera.GetComponent<VrPostProcessing>() == null)
            trackedCamera.gameObject.AddComponent<VrPostProcessing>();
    }

    private void Awake() => _base = GetComponent<UniversalAdditionalCameraData>();

    private void LateUpdate()
    {
        if (_base == null)
            return;
        var wanted = XRSettings.enabled && ModConfiguration.Instance.ImageQuality.GamePostProcessing.Value
            ? PickTarget() : null;
        // URP draws its final post-processing pass through the XR visibility mesh with
        // UberPost pass 1, which the game's shipped UberPost shader does not have: every
        // eye turns black. Without the visibility mesh URP uses the ordinary full-screen pass.
        if (wanted != null && XRSRPSettings.useVisibilityMesh)
        {
            XRSRPSettings.useVisibilityMesh = false;
            Debug.Log("[NOVR] Turned off the XR visibility mesh so the game's post-processing shader can draw in VR.");
        }
        UpdateBrightness(wanted != null);
        if (wanted == _current)
            return;
        Release();
        if (wanted == null)
            return;
        var stateManager = SceneSingleton<CameraStateManager>.i;
        var volume = stateManager != null ? stateManager.GetPostProcessVolume() : null;
        if (volume != null)
            wanted.volumeLayerMask |= 1 << volume.gameObject.layer;
        wanted.renderPostProcessing = true;
        _owned.Add(wanted);
        _current = wanted;
        if (!_reported)
        {
            _reported = true;
            Debug.Log($"[NOVR] Running the game's post-processing on '{wanted.name}' in VR (volume {(volume != null ? volume.name + " layer " + volume.gameObject.layer : "not found")}).");
        }
    }

    // The last enabled camera that still draws the world or the 3D HUD, so exposure and
    // tonemapping cover both, as on the desktop.
    private UniversalAdditionalCameraData? PickTarget()
    {
        UniversalAdditionalCameraData? target = _base;
        foreach (var camera in _base!.cameraStack)
        {
            if (camera == null || !camera.isActiveAndEnabled || System.Array.IndexOf(WorldCameraNames, camera.name) < 0)
                continue;
            var data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data != null)
                target = data;
        }
        return target;
    }

    private void UpdateBrightness(bool active)
    {
        var offset = ModConfiguration.Instance.ImageQuality.VrBrightness.Value;
        var stateManager = SceneSingleton<CameraStateManager>.i;
        var volume = active && Mathf.Abs(offset) > .001f && stateManager != null ? stateManager.GetPostProcessVolume() : null;
        if (volume == null)
        {
            if (_boostVolume != null)
                _boostVolume.enabled = false;
            return;
        }
        // Read the profile the volume already uses: asking Volume.profile first would
        // detach it from its shared profile (see RestingVignette).
        var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
        var gameExposure = profile != null && profile.TryGet<ColorAdjustments>(out var game) && game.active && game.postExposure.overrideState
            ? game.postExposure.value : 0f;
        if (_boostVolume == null)
        {
            var go = new GameObject("NOVR VR Brightness Volume");
            go.transform.SetParent(transform, false);
            _boostVolume = go.AddComponent<Volume>();
            _boostVolume.isGlobal = true;
            var boostProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _boost = boostProfile.Add<ColorAdjustments>(false);
            _boost.postExposure.overrideState = true;
            _boostVolume.sharedProfile = boostProfile;
        }
        _boostVolume.gameObject.layer = volume.gameObject.layer;
        _boostVolume.priority = volume.priority + 1;
        _boostVolume.weight = 1f;
        _boostVolume.enabled = true;
        _boost!.postExposure.value = gameExposure + offset;
    }

    private void OnDestroy()
    {
        if (_boostVolume != null)
        {
            Destroy(_boostVolume.sharedProfile);
            Destroy(_boostVolume.gameObject);
        }
    }

    private void Release()
    {
        foreach (var data in _owned)
            if (data != null)
                data.renderPostProcessing = false;
        _owned.Clear();
        _current = null;
    }

    private void OnDisable() => Release();
}
