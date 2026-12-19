using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using NOVR.MotionControls;
using NOVR.VrCamera;
using NOVR.VrUi;
using NOVR.VrUi.SpecialBehavior;
using NuclearOption.MissionEditorScripts;
using NuclearOption.UI;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace NOVR.Rendering;

// Application cadence and optional CPU camera diagnostics. No GPU fences or compositor hooks.
[DefaultExecutionOrder(30000)]
internal sealed class CockpitBenchmark : MonoBehaviour
{
    private CockpitBenchmarkSeries _series = null!;
    private Dictionary<string, string>? _start;
    private int? _initialStereoFrames;
    private int _initialCollections;
    private int _initialCloudPasses;
    private int _initialMirrorFrames;
    private int _initialShadowFrames;
    private bool _sampling;
    private Task<string>? _writing;

    internal static void AttachIfRequested(GameObject root)
    {
        try
        {
            var series = CockpitBenchmarkSeries.Read(Environment.GetEnvironmentVariable,
                BepInEx.Paths.BepInExRootPath, Stopwatch.Frequency);
            if (series == null)
                return;
            series.ValidatePlayer(Application.platform.ToString(), SystemInfo.graphicsDeviceType.ToString());
            root.AddComponent<CockpitBenchmark>()._series = series;
            Debug.Log($"[NOVR] Cockpit benchmark armed ({series.Mode}). Keep flying for {series.Warmup}s warmup and {series.Duration}s capture. Menus restart the timer.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NOVR] Cockpit benchmark disabled. " + e.Message);
        }
    }

    private static bool Eligible(out Aircraft aircraft)
    {
        aircraft = null!;
        return CameraStateManager.cameraMode == CameraMode.cockpit && XRSettings.enabled &&
            TrackedControllers.Available && PilotView.TryGetPiloted(out _, out aircraft) &&
            Time.timeScale > 0 && GameManager.flightControlsEnabled && !GameplayUI.GameIsPaused &&
            CursorManager.GetFlags() == CursorFlags.None && !DynamicMap.mapMaximized &&
            !WristMenu.IsOpen && !CockpitLayout.Active && !CockpitHudWidgets.Editing &&
            !NativeHandOptionWheel.IsOpen && !NativeRadialMenuState.IsBlockingInput &&
            !InputFieldChecker.InsideInputField && !LeaderboardMenu.IsOpen() &&
            (GameManager.controlMapper == null || !GameManager.controlMapper.isOpen) &&
            XRSettings.eyeTextureWidth > 0 && XRSettings.eyeTextureHeight > 0;
    }

    private void OnDisable() => CockpitScreenCadence.StopMeasurement();

    private void LateUpdate()
    {
        try
        {
            if (_writing != null)
            {
                if (!_writing.IsCompleted)
                    return;
                enabled = false;
                Debug.Log("[NOVR] Cockpit benchmark saved to " + _writing.GetAwaiter().GetResult());
                return;
            }
            var tick = Stopwatch.GetTimestamp();
            if (!Eligible(out var aircraft))
            {
                _series.Interrupt();
                if (_start != null)
                {
                    CockpitScreenCadence.StopMeasurement();
                    Debug.Log("[NOVR] Cockpit benchmark interrupted. Waiting for a fresh warmup.");
                }
                _start = null;
                return;
            }
            switch (_series.Sample(Time.frameCount, tick, aircraft.GetInstanceID()))
            {
                case CockpitBenchmarkSeries.Step.Prepare:
                    _sampling = false;
                    _initialStereoFrames = null;
                    _start = Metadata(aircraft);
                    // Install camera callbacks outside the timed window.
                    CockpitScreenCadence.StartMeasurement();
                    Debug.Log("[NOVR] Cockpit benchmark warmup complete. Sampling application frame intervals.");
                    break;
                case CockpitBenchmarkSeries.Step.Sampling:
                    // The first timed LateUpdate is the starting boundary.
                    // Each subsequent LateUpdate follows the previous render.
                    if (!_sampling)
                    {
                        _sampling = true;
                        CockpitScreenCadence.StartMeasurement();
                        _initialCollections = GC.CollectionCount(0);
                        _initialCloudPasses = CloudRenderScale.ReducedPasses;
                        _initialMirrorFrames = DesktopMirror.SubmittedFrames;
                        _initialShadowFrames = SharedEyeShadows.ReusedFrames;
                        if (LinuxGazeShading.Requested)
                            _initialStereoFrames = LinuxGazeShading.StereoFrames;
                    }
                    break;
                case CockpitBenchmarkSeries.Step.Complete:
                    var collections = GC.CollectionCount(0) - _initialCollections;
                    var cameras = CockpitScreenCadence.StopMeasurement();
                    var start = _start!;
                    var changed = new List<string>();
                    foreach (var pair in Metadata(aircraft))
                        if (pair.Value != start[pair.Key])
                            changed.Add(pair.Key);
                    start["changed_at_end"] = string.Join(" ", changed);
                    start["gc_collections"] = collections.ToString(CultureInfo.InvariantCulture);
                    start["reduced_cloud_passes"] = (CloudRenderScale.ReducedPasses - _initialCloudPasses).ToString(CultureInfo.InvariantCulture);
                    start["mirror_frames"] = (DesktopMirror.SubmittedFrames - _initialMirrorFrames).ToString(CultureInfo.InvariantCulture);
                    start["shared_shadow_frames"] = (SharedEyeShadows.ReusedFrames - _initialShadowFrames).ToString(CultureInfo.InvariantCulture);
                    SaveTiming(start, "tactical", cameras.Tactical);
                    SaveTiming(start, "target", cameras.Target);
                    SaveTiming(start, "target_ui", cameras.TargetUi);
                    start["vrs_stereo_frames"] = _initialStereoFrames.HasValue
                        ? (LinuxGazeShading.StereoFrames - _initialStereoFrames.Value).ToString(CultureInfo.InvariantCulture)
                        : "";
                    var series = _series;
                    _writing = Task.Run(() => series.Write(start));
                    break;
            }
        }
        catch (Exception e)
        {
            enabled = false;
            Debug.LogWarning("[NOVR] Cockpit benchmark stopped. " + e.Message);
        }
    }

    private static void SaveTiming(Dictionary<string, string> result, string name, CockpitScreenCadence.CameraTiming timing)
    {
        result[name + "_renders"] = timing.Renders.ToString(CultureInfo.InvariantCulture);
        result[name + "_cpu_ms"] = timing.Milliseconds.ToString("F3", CultureInfo.InvariantCulture);
        if (name != "target_ui")
            result[name + "_skips"] = timing.Skips.ToString(CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, string> Metadata(Aircraft aircraft)
    {
        var native = Application.platform == RuntimePlatform.LinuxPlayer;
        var display = XRSystem.GetActiveDisplay();
        if (display == null || !display.running || !display.TryGetDisplayRefreshRate(out var hz) ||
            !(hz > 0) || float.IsInfinity(hz))
            hz = native ? OpenXRUtility.LinuxDisplayRefreshRate : 0f;
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        var graphics = PlayerSettings.graphics;
        var detail = PlayerSettings.DetailSettings;
        var mission = MissionManager.CurrentMission;
        var image = ModConfiguration.Instance.ImageQuality;
        var controls = ModConfiguration.Instance.MotionControls;
        var eyes = XRSettings.eyeTextureDesc;
        static bool Flag(string name) => Environment.GetEnvironmentVariable(name) == "1";
        static string Value(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return new Dictionary<string, string>
        {
            ["platform"] = Application.platform.ToString(),
            ["unity"] = Application.unityVersion,
            ["game"] = Application.version,
            ["novr"] = Value(typeof(CockpitBenchmark).Assembly.GetName().Version),
            ["cpu"] = SystemInfo.processorType,
            ["logical_cpus"] = Value(SystemInfo.processorCount),
            ["gpu"] = SystemInfo.graphicsDeviceName,
            ["graphics_api"] = SystemInfo.graphicsDeviceType.ToString(),
            ["render_thread"] = SystemInfo.renderingThreadingMode.ToString(),
            ["color_space"] = QualitySettings.activeColorSpace.ToString(),
            ["driver"] = SystemInfo.graphicsDeviceVersion,
            ["mode"] = GameManager.gameState.ToString(),
            ["scene"] = SceneManager.GetActiveScene().name,
            ["mission"] = mission?.Name ?? "",
            ["map"] = Path.GetFileName(mission?.MapKey.Path ?? ""),
            ["aircraft"] = aircraft.definition?.jsonKey ?? "",
            ["time_scale"] = Value(Time.timeScale),
            // LinuxXR supplies the Unity XR display, not the UnityOpenXR
            // native library. The manifest is a hint, not a queried version.
            ["xr_provider"] = XRSettings.loadedDeviceName,
            ["provider_sha256"] = Environment.GetEnvironmentVariable("NOVR_PROVIDER_SHA256") ?? "",
            ["launch_config_sha256"] = Environment.GetEnvironmentVariable("NOVR_LAUNCH_CONFIG_SHA256") ?? "",
            ["xr_runtime"] = native ? "" : OpenXRRuntime.name,
            ["xr_version"] = native ? "" : OpenXRRuntime.version,
            ["xr_manifest"] = Path.GetFileName(Environment.GetEnvironmentVariable("XR_RUNTIME_JSON") ?? ""),
            ["headset"] = InputDevices.GetDeviceAtXRNode(XRNode.Head).name ?? "",
            ["refresh_hz"] = hz > 0 && !float.IsInfinity(hz) ? Value(hz) : "",
            ["stereo"] = XRSettings.stereoRenderingMode.ToString(),
            ["xr_passes"] = display != null && display.running ? Value(display.GetRenderPassCount()) : "",
            ["eye_format"] = eyes.graphicsFormat.ToString(),
            ["eye_dimension"] = eyes.dimension.ToString(),
            ["eye_msaa"] = Value(eyes.msaaSamples),
            ["dynamic_width"] = Value(ScalableBufferManager.widthScaleFactor),
            ["dynamic_height"] = Value(ScalableBufferManager.heightScaleFactor),
            ["eye_width"] = Value(XRSettings.eyeTextureWidth),
            ["eye_height"] = Value(XRSettings.eyeTextureHeight),
            ["eye_scale"] = Value(XRSettings.eyeTextureResolutionScale),
            ["viewport_scale"] = Value(XRSettings.renderViewportScale),
            ["urp_scale"] = Value(pipeline?.renderScale),
            ["urp_msaa"] = Value(pipeline?.msaaSampleCount),
            ["desktop"] = $"{Screen.width}x{Screen.height}",
            ["mirror_override"] = Value(Flag("NOVR_DESKTOP_MIRROR")),
            ["physical_hud"] = Value(Flag("NOVR_PHYSICAL_HUD")),
            ["half_screens_requested"] = Value(Flag("NOVR_HALF_SCREENS")),
            ["lighter_clouds_requested"] = Value(CloudRenderScale.Requested),
            ["shared_shadows_requested"] = Value(Flag("NOVR_SHARED_SHADOWS")),
            ["single_pass_requested"] = Value(Flag("NOVR_LINUX_SINGLE_PASS")),
            ["gaze_requested"] = Value(Flag("NOVR_LINUX_FOVEATION")),
            ["vrs_requested"] = Value(Flag("NOVR_LINUX_VRS")),
            ["fps_cap"] = Value(Application.targetFrameRate),
            ["vsync"] = Value(QualitySettings.vSyncCount),
            ["quality"] = Value(QualitySettings.GetQualityLevel()),
            ["aa"] = Value(graphics?.AntiAliasing),
            ["game_smaa"] = Value(ModConfiguration.Instance.VrGameAntialiasing.Value),
            ["far_clip_m"] = Value(APIBus.MainCamera?.farClipPlane),
            ["mip_limit"] = Value(graphics?.MipmapLevel),
            ["anisotropy"] = Value(graphics?.AnisotropicFiltering),
            ["shadows"] = Value(graphics?.ShadowQuality),
            ["shadow_distance"] = Value(graphics?.ShadowDistance),
            ["soft_shadows"] = Value(graphics?.SoftShadows),
            ["lod_bias"] = Value(graphics?.LodBias),
            ["clouds"] = Value(graphics?.CloudDetail),
            ["volumetric_cloud_quality"] = Value(graphics?.VolumetricCloudQuality),
            ["grass"] = Value(detail?.GrassEnabled),
            ["tree_range"] = Value(detail?.TreeRangeMultiplier),
            ["half_rate_screens"] = Value(CockpitScreenCadence.Enabled),
            ["filter_screens"] = Value(image.FilterCockpitScreens.Value),
            ["smooth_map"] = Value(image.SmoothCockpitMap.Value),
            ["motion_controls"] = Value(controls.Enabled.Value),
            ["roll_center_sensitivity"] = Value(controls.RollCenterSensitivity.Value),
            ["gloves"] = Value(controls.RiggedGloves.Value),
            ["arms"] = Value(controls.PilotArms.Value),
            ["hud_declutter"] = Value(ModConfiguration.Instance.HudDeclutter.Value),
            ["focused_hud"] = Value(ModConfiguration.Instance.FocusedFlightHud.Value),
            ["dither"] = Value(image.DitherGradients.Value),
            ["foveation"] = LinuxGazeShading.Status
        };
    }
}
