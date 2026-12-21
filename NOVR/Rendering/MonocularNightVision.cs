using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NOVR.Rendering;

// The game's night vision swaps two global post-processing volumes: its own night vision
// volume on, the level's normal volume off. NOVR draws each eye as its own pass of the VR
// camera (left, then right), and URP evaluates the volumes again at the start of every pass
// and for every overlay camera inside it. So for one eye the swap can be undone while that
// eye draws, giving night vision to one eye only, like an attack helicopter helmet's monocle.
// The game's own state is put back before any other camera draws and at the end of every
// frame, so its toggle, gain updates and every other camera see night vision as they set it.
[DefaultExecutionOrder(-29000)]
internal sealed class MonocularNightVision : MonoBehaviour
{
    private static readonly AccessTools.FieldRef<NightVision, Volume> NightVisionVolume =
        AccessTools.FieldRefAccess<NightVision, Volume>("postProcessing");

    private Volume? _nightVision, _level;
    private bool _nightVisionWas, _levelWas, _changed, _reported;
    private int _frame = -1, _eyePasses;
    private Aircraft? _aircraft;
    private bool _rotorcraft;

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += BeginCamera;
        RenderPipelineManager.endContextRendering += EndContext;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCamera;
        RenderPipelineManager.endContextRendering -= EndContext;
        Restore();
    }

    private void EndContext(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras) => Restore();

    private void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        var main = APIBus.MainCamera;
        if (main == null || !XRSettings.enabled)
        {
            Restore();
            return;
        }
        if (!ReferenceEquals(camera, main))
        {
            // Overlay cameras of the eye being drawn render inside its pass and post-process
            // with the eye's volumes. Every other camera gets the game's own state.
            if (!_changed || !InStack(main, camera))
                Restore();
            return;
        }

        var frame = Time.frameCount;
        if (frame != _frame)
        {
            _frame = frame;
            _eyePasses = 0;
        }
        var eye = _eyePasses++;
        Restore();
        if (eye > 1 || !Wanted())
            return;
        var nightVisionEye = ModConfiguration.Instance.NightVisionEye.Value == NightVisionEye.Left ? 0 : 1;
        // A camera that caches its volumes would keep the first eye's look for both.
        EvaluateEveryPass(main);
        if (eye == nightVisionEye)
            return;
        // The bare eye: the level's normal look instead of night vision.
        _nightVisionWas = _nightVision!.enabled;
        _levelWas = _level!.enabled;
        _changed = true;
        _nightVision.enabled = false;
        _level.enabled = true;
        if (!_reported)
        {
            _reported = true;
            Debug.Log("[NOVR] Night vision shown to the " + (nightVisionEye == 0 ? "left" : "right") + " eye only.");
        }
    }

    private bool Wanted()
    {
        var nightVision = NightVision.i;
        if (nightVision == null || CameraStateManager.cameraMode != CameraMode.cockpit)
            return false;
        _nightVision = NightVisionVolume(nightVision);
        var levelInfo = NetworkSceneSingleton<LevelInfo>.i;
        _level = levelInfo != null ? levelInfo.PostProcessing : null;
        if (_nightVision == null || _level == null || !_nightVision.enabled)
            return false;
        var config = ModConfiguration.Instance;
        return IsRotorcraft() ? config.OneEyeNightVisionHelicopters.Value : config.OneEyeNightVisionPlanes.Value;
    }

    private bool IsRotorcraft()
    {
        var hud = SceneSingleton<CombatHUD>.i;
        var aircraft = hud != null ? hud.aircraft : null;
        if (!ReferenceEquals(aircraft, _aircraft))
        {
            _aircraft = aircraft;
            _rotorcraft = aircraft != null && aircraft.GetComponentInChildren<RotorShaft>(true) != null;
        }
        return _rotorcraft;
    }

    private static void EvaluateEveryPass(Camera main)
    {
        if (!main.TryGetComponent(out UniversalAdditionalCameraData data))
            return;
        EvaluateEveryPass(main, data);
        var stack = data.cameraStack;
        for (var i = 0; i < stack.Count; i++)
            if (stack[i] != null && stack[i].TryGetComponent(out UniversalAdditionalCameraData overlay))
                EvaluateEveryPass(stack[i], overlay);
    }

    private static void EvaluateEveryPass(Camera camera, UniversalAdditionalCameraData data)
    {
        if (data.requiresVolumeFrameworkUpdate)
            return;
        camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);
        Debug.Log("[NOVR] '" + camera.name + "' now evaluates post-processing every pass for one-eye night vision.");
    }

    private static bool InStack(Camera main, Camera camera)
    {
        if (!main.TryGetComponent(out UniversalAdditionalCameraData data))
            return false;
        var stack = data.cameraStack;
        for (var i = 0; i < stack.Count; i++)
            if (ReferenceEquals(stack[i], camera))
                return true;
        return false;
    }

    private void Restore()
    {
        if (!_changed)
            return;
        _changed = false;
        if (_nightVision != null)
            _nightVision.enabled = _nightVisionWas;
        if (_level != null)
            _level.enabled = _levelWas;
    }
}
