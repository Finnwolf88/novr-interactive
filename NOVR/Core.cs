using System;
using NOVR.VrCamera;
using NOVR.VrTogglers;
using NOVR.VrUi;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace NOVR;

public class Core : MonoBehaviour
{
    private static Core? _instance;

    private bool _quitting;

    private NOVRHeadsetData? _headsetData;
    private NOUIManager? _vrUi;
    private VrTogglerManager? _vrTogglerManager;
    private Action? _beforeQuit;
    private readonly VrStartRetry _vrRetry = new();
    private readonly VrSessionRecovery _sessions = new();
    private VrStartNotice? _vrNotice;
    private bool _vrStartupBlocked;

    private Aircraft? _aircraft;

    public static void Create()
    {
        if (_instance != null)
            return;
        var root = new GameObject("NOVR")
        {
            hideFlags = HideFlags.DontUnloadUnusedAsset
        };
        _instance = root.AddComponent<Core>();
    }

    private void Awake()
    {
        _instance = this;
        gameObject.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        DontDestroyOnLoad(gameObject);
        gameObject.AddComponent<VrCameraManager>();
        gameObject.AddComponent<VrCameraZoom>();
        gameObject.AddComponent<APIBus>();
        gameObject.AddComponent<MotionControls.CockpitProfiles>();
        gameObject.AddComponent<VrUi.SpecialBehavior.HudElementStyleDriver>();
        gameObject.AddComponent<VrUi.SpecialBehavior.CockpitHudWidgets>();
        gameObject.AddComponent<VrUi.SpecialBehavior.CockpitStatusSources>();
        gameObject.AddComponent<VrUi.SpecialBehavior.VrDamageOverlay>();
        gameObject.AddComponent<VrUi.SpecialBehavior.CockpitMapWidget>();
        gameObject.AddComponent<VrUi.SpecialBehavior.MapStickHints>();
        gameObject.AddComponent<VrCamera.AircraftWalkaround>();
        gameObject.AddComponent<VrUi.Controllers.MenuControllerModels>();
        gameObject.AddComponent<MotionControls.CockpitLayout>();
        gameObject.AddComponent<MotionControls.MotionFlightController>();
        gameObject.AddComponent<MotionControls.HelmetNightVision>();
        gameObject.AddComponent<Rendering.MonocularNightVision>();
        gameObject.AddComponent<MotionControls.PilotHandVisuals>();
        gameObject.AddComponent<MotionControls.PilotHandUiDepth>();
        gameObject.AddComponent<MotionControls.FlightControlUiDepth>();
        gameObject.AddComponent<Comfort.SeatClearance>();
        gameObject.AddComponent<VrUi.SpecialBehavior.CockpitWidgetDepthMaterials>();
        gameObject.AddComponent<MotionControls.InteractionAudio>();
        gameObject.AddComponent<MotionControls.ControllerActions>();
        gameObject.AddComponent<MotionControls.NativeHandOptionWheel>();
        gameObject.AddComponent<MotionControls.TargetAcquisitionCue>();
        gameObject.AddComponent<MotionControls.PcVrCapabilities>();
#if !NOVR_UNITY6
        gameObject.AddComponent<Rendering.FixedFoveationRuntime>();
#endif
        gameObject.AddComponent<Rendering.VrImageQuality>();
        gameObject.AddComponent<Rendering.VrShaderWarmup>();
#if NOVR_UNITY6
        if (Rendering.FixedFoveationRuntime.WindowsRenderer)
            gameObject.AddComponent<Rendering.FixedFoveationRuntime>();
        else
        {
            var gaze = Application.platform == RuntimePlatform.LinuxPlayer
                ? gameObject.AddComponent<Rendering.LinuxFoveationRuntime>() : null;
            Rendering.LinuxGazeShading.Attach(gameObject, gaze);
        }
        Rendering.SharedEyeShadows.Attach(gameObject);
        Rendering.CockpitBenchmark.AttachIfRequested(gameObject);
#endif
        gameObject.AddComponent<Rendering.CockpitScreenCadence>();
        Rendering.DesktopMirror.Attach(gameObject, Environment.GetEnvironmentVariable("NOVR_DESKTOP_MIRROR"));
        gameObject.AddComponent<VrUi.WristMenu>();
        Compatibility.ThirdPartyModBridges.Install();
    }

    private void OnApplicationQuit()
    {
        _quitting = true;
        ShutdownVr();
        NOVRPlugin.ConfigSaves?.Flush(always: true);
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(_instance, this))
            _instance = null;
        ShutdownVr();
        if (_quitting)
            return;
        NOVRPlugin.ConfigSaves?.Flush();
        Debug.Log("NOVR has been destroyed. This shouldn't have happened. Recreating...");

        Create();
    }

    private void Start()
    {
        Compatibility.ThirdPartyModBridges.Install();
        _headsetData = NOVRBehaviour.Create<NOVRHeadsetData>(transform);
        _vrUi = NOVRBehaviour.Create<NOUIManager>(transform);
        _vrNotice = gameObject.AddComponent<VrStartNotice>();
        _vrTogglerManager = new VrTogglerManager();
        _beforeQuit = ShutdownVr;
        Compatibility.VrModeRestart.BeforeQuit = _beforeQuit;
        ReportVrStart();
    }

    private void ShutdownVr()
    {
        if (_beforeQuit != null && ReferenceEquals(Compatibility.VrModeRestart.BeforeQuit, _beforeQuit))
            Compatibility.VrModeRestart.BeforeQuit = null;
        var manager = _vrTogglerManager;
        _vrTogglerManager = null;
        if (manager != null && !manager.TryDisable())
            Debug.LogWarning("[NOVR] Could not cleanly shut down VR: " + (manager.LastFailure ?? "unknown error."));
        Rendering.VrFramePacing.Sync(false);
    }

    private void Update()
    {
        NOVRPlugin.ConfigSaves?.Tick(Time.unscaledTime);
        if (_vrTogglerManager == null || _vrStartupBlocked)
            return;
        var now = Time.unscaledTime;
        if (_vrTogglerManager.IsVrEnabled)
        {
            // On Windows (including Proton), OpenXRRestarter owns asynchronous
            // startup and recovery. A sleeping headset can take several seconds
            // to send XrReady after the loader has already reported success.
            if (Application.platform != RuntimePlatform.LinuxPlayer || !_sessions.Due(now)) return;
            var display = UnityEngine.Experimental.Rendering.XRSystem.GetActiveDisplay();
            var state = UnityEngine.XR.OpenXR.OpenXRUtility.LinuxSessionState;
            var recovery = _sessions.Inspect(now, display != null && display.running, state);
            if (recovery == VrSessionRecovery.Action.None) return;
            MotionControls.MotionFlightController.Instance?.ResetGrips();
            if (!_vrTogglerManager.TryDisable())
            {
                // Never allocate a new loader over a provider still in use.
                _vrStartupBlocked = true;
                _vrNotice?.Show("XR shutdown failed. Restart this preview after closing SteamVR.", -1f, false);
                Debug.LogWarning("[NOVR] XR recovery stopped: " + _vrTogglerManager.LastFailure);
                return;
            }
            Rendering.VrFramePacing.Sync(false);
            const string reason = "The VR session ended. Reconnect the headset.";
            if (recovery == VrSessionRecovery.Action.Retry) _vrRetry.Failed(now);
            _vrNotice?.Show(reason, _vrRetry.SecondsUntilRetry(now));
            Debug.LogWarning($"[NOVR] XR session ended. Recovery={recovery}, state={state}.");
            return;
        }
        // A headset that was still waking up gets a few automatic attempts;
        // after that the key leaves the timing to the player.
        if (_vrRetry.Due(now) || Keyboard.current?.f11Key.wasPressedThisFrame == true)
        {
            _vrTogglerManager.TryEnable();
            ReportVrStart();
        }
        else if (_vrNotice != null)
            _vrNotice.SecondsUntilRetry = _vrRetry.SecondsUntilRetry(now);
    }

    private void ReportVrStart()
    {
        if (_vrTogglerManager == null)
            return;
        if (_vrTogglerManager.IsVrEnabled)
        {
            _vrStartupBlocked = false;
            Rendering.VrFramePacing.Sync(XRSettings.enabled);
            if (_vrNotice != null && _vrNotice.enabled)
                Debug.Log("[NOVR] VR started.");
            _vrRetry.Succeeded();
            _sessions.Started(Time.unscaledTime);
            if (_vrNotice != null)
                _vrNotice.Hide();
            return;
        }
        if (Application.platform == RuntimePlatform.WindowsPlayer &&
            !Compatibility.D3D11Startup.ProtonVulkan &&
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 &&
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            _vrStartupBlocked = true;
            var apiReason = "Game is running on " + SystemInfo.graphicsDeviceType +
                            " instead of Direct3D 11. Restart with -force-d3d11 (or launch through Steam without -force-vulkan / -force-d3d12).";
            Debug.LogWarning("[NOVR] VR did not start: " + apiReason);
            if (_vrNotice != null)
                _vrNotice.Show(apiReason, -1f, retryable: false);
            return;
        }
        if (_vrTogglerManager.IsFatalSetupFailure)
        {
            _vrStartupBlocked = true;
            var setupReason = _vrTogglerManager.LastFailure ?? "NOVR's OpenXR runtime files are missing or mismatched.";
            if (_vrTogglerManager.LastException != null)
                Debug.LogError("[NOVR] VR did not start: " + setupReason + "\n" + _vrTogglerManager.LastException);
            else
                Debug.LogWarning("[NOVR] VR did not start: " + setupReason);
            if (_vrNotice != null)
                _vrNotice.Show(setupReason, -1f, retryable: false);
            return;
        }
        var now = Time.unscaledTime;
        _vrRetry.Failed(now);
        var reason = _vrTogglerManager.LastFailure ?? "The VR runtime did not start.";
        if (Compatibility.D3D11Startup.ProtonVulkan)
            reason += " To switch back to Direct3D 11, remove NOVR_PROTON_VULKAN and -force-vulkan and restart.";
        Debug.LogWarning("[NOVR] VR did not start: " + reason + (_vrRetry.WaitingToRetry
            ? " Trying again in " + _vrRetry.SecondsUntilRetry(now).ToString("0") + " s."
            : " Press F11 to try again, or use Restart without VR on the desktop window (launch option: -novr-flat)."));
        if (_vrNotice != null)
            _vrNotice.Show(reason, _vrRetry.SecondsUntilRetry(now));
    }

    private void FixedUpdate()
    {
        var previousAircraft = _aircraft;
        GameManager.GetLocalAircraft(out _aircraft);
        if (_aircraft != null && _aircraft != previousAircraft)
            NOVRHeadsetData.EnsureSeatOrigin();
    }

}
