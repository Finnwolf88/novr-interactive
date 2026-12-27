using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace NOVR.Rendering;

// Interleaved half-rate rendering for cockpit off-screen instrument cameras
// (tactical screen on even frames, target camera on odd frames). Cameras are
// suppressed immediately before rendering and restored right after rendering
// (and before any game FixedUpdate/Update) so game scripts always see the true
// camera.enabled state.
[DefaultExecutionOrder(-30000)]
internal sealed class CockpitScreenCadence : MonoBehaviour
{
    private sealed class Entry
    {
        internal readonly Camera Primary;
        internal Camera? Secondary;
        internal int Phase;
        internal bool Warmed;
        internal RenderTexture? LastTarget;
        internal RenderTexture? Blanked;

        internal Entry(Camera primary, Camera? secondary, int phase)
        {
            Primary = primary;
            Secondary = secondary;
            Phase = phase;
        }
    }

    private static readonly List<Entry> Entries = new();
    private static readonly List<Camera> Suppressed = new();
    private static int _lastSkippedFrame = -1000;
    private static int _appliedFrame = -1;

    // An explicit test run can still be switched off in the wrist menu, without
    // accidentally carrying a change over to the next comparison run.
    private static bool? _override = System.Environment.GetEnvironmentVariable("NOVR_HALF_SCREENS") == "1"
        ? true : null;
    internal static bool Enabled => _override ?? (ModConfiguration.Current?.HalfRateCockpitScreens.Value == true);
    internal static void SetEnabled(bool enabled)
    {
        if (_override.HasValue)
            _override = enabled;
        else
            ModConfiguration.Instance.HalfRateCockpitScreens.Value = enabled;
    }
    // With half-rate on, the target camera draws one frame in this many (2 to 4). The tactical
    // screen keeps every other frame.
    internal static int TargetInterval => System.Math.Min(System.Math.Max(ModConfiguration.Current?.TargetCameraInterval.Value ?? 2, 2), 4);

    // Off skips the target camera (which is also the landing camera) entirely while in VR, in
    // any view and whether or not half-rate is on.
    internal static bool TargetCameraOn => ModConfiguration.Current?.TargetCamera.Value != false;

    // True while half-rate suppression is actively skipping cockpit screen frames.
    internal static bool Active => Time.frameCount - _lastSkippedFrame < 10;

    internal static void TrackTactical(Camera? camera) => Track(camera, null, 0);

    internal static void TrackTarget(Camera? worldCamera, Camera? uiCamera) =>
        Track(worldCamera, ReferenceEquals(uiCamera, worldCamera) ? null : uiCamera, 1);

    // Only subscribe during timed captures. URP callbacks measure CPU elapsed
    // time around camera submission, including any waits, never GPU execution.
    internal struct CameraTiming
    {
        internal int Renders;
        internal int Skips;
        internal long Ticks;
        internal double Milliseconds => Ticks * 1000.0 / Stopwatch.Frequency;
        internal Camera? Active;
        private long _begin;

        internal void Begin(Camera camera)
        {
            Active = camera;
            _begin = Stopwatch.GetTimestamp();
        }

        internal void End(Camera camera)
        {
            if (!ReferenceEquals(Active, camera))
                return;
            Active = null;
            Renders++;
            Ticks += Stopwatch.GetTimestamp() - _begin;
        }
    }

    internal struct Measurement
    {
        internal CameraTiming Tactical, Target, TargetUi;
    }

    private static Measurement _stats;
    private static bool _measuring;

    internal static void StartMeasurement()
    {
        if (!_measuring)
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
            _measuring = true;
        }
        _stats = default;
    }

    internal static Measurement StopMeasurement()
    {
        if (_measuring)
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            _measuring = false;
        }
        _stats.Tactical.Active = _stats.Target.Active = _stats.TargetUi.Active = null;
        return _stats;
    }

    private static void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            if (ReferenceEquals(entry.Primary, camera))
            {
                if (entry.Phase == 0)
                    _stats.Tactical.Begin(camera);
                else
                    _stats.Target.Begin(camera);
            }
            else if (ReferenceEquals(entry.Secondary, camera))
                _stats.TargetUi.Begin(camera);
            else
                continue;
            return;
        }
    }

    private static void EndCamera(ScriptableRenderContext context, Camera camera)
    {
        _stats.Tactical.End(camera);
        _stats.Target.End(camera);
        _stats.TargetUi.End(camera);
    }

    private static void Track(Camera? primary, Camera? secondary, int phase)
    {
        if (primary == null)
            return;
        Entry? existing = null;
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            if (entry.Primary == null)
            {
                Entries.RemoveAt(i);
                continue;
            }
            if (ReferenceEquals(entry.Primary, primary))
                existing = entry;
        }
        if (existing != null)
        {
            existing.Secondary = secondary;
            existing.Phase = phase;
            existing.Warmed = false;
        }
        else
        {
            Entries.Add(new Entry(primary, secondary, phase));
        }
    }

    private void OnEnable()
    {
        Application.onBeforeRender -= BeforeRender;
        Application.onBeforeRender += BeforeRender;
        RenderPipelineManager.endContextRendering -= AfterContext;
        RenderPipelineManager.endContextRendering += AfterContext;
        _appliedFrame = -1;
    }

    private void FixedUpdate() => Restore();

    private void Update() => Restore();

    private void BeforeRender()
    {
        var frame = Time.frameCount;
        if (_appliedFrame == frame)
            return;
        Restore();
        _appliedFrame = frame;

        ApplyTargetSwitch(XRSettings.enabled && !TargetCameraOn);

        if (!Enabled || !XRSettings.enabled ||
            CameraStateManager.cameraMode != CameraMode.cockpit ||
            DynamicMap.mapMaximized)
        {
            ResetWarmthAndPrune();
            return;
        }

        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            var primary = entry.Primary;
            if (primary == null)
            {
                Entries.RemoveAt(i);
                continue;
            }
            if (entry.Secondary == null)
                entry.Secondary = null;

            var target = primary.targetTexture;
            if (!primary.enabled || !primary.gameObject.activeInHierarchy ||
                target == null || !target.IsCreated())
            {
                entry.Warmed = false;
                continue;
            }

            if (!entry.Warmed || !ReferenceEquals(entry.LastTarget, target))
            {
                entry.Warmed = true;
                entry.LastTarget = target;
                continue;
            }

            var interval = entry.Phase == 0 ? 2 : TargetInterval;
            if (frame % interval != entry.Phase % interval)
            {
                _lastSkippedFrame = frame;
                if (_measuring)
                {
                    if (entry.Phase == 0)
                        _stats.Tactical.Skips++;
                    else
                        _stats.Target.Skips++;
                }
                Suppress(primary);
                var secondary = entry.Secondary;
                if (secondary != null && secondary.enabled)
                    Suppress(secondary);
            }
        }
    }

    private void AfterContext(ScriptableRenderContext context, List<Camera> cameras)
    {
        _stats.Tactical.Active = _stats.Target.Active = _stats.TargetUi.Active = null;
        Restore();
    }

    private static void ApplyTargetSwitch(bool off)
    {
        foreach (var entry in Entries)
        {
            if (entry.Phase == 0)
                continue;
            if (!off)
            {
                entry.Blanked = null;
                continue;
            }
            var primary = entry.Primary;
            if (primary == null || !primary.enabled)
                continue;
            // Blank the screen once, or it would keep showing its last picture.
            var target = primary.targetTexture;
            if (target != null && (!ReferenceEquals(entry.Blanked, target) || !target.IsCreated()))
            {
                var active = RenderTexture.active;
                RenderTexture.active = target;
                GL.Clear(true, true, Color.black);
                RenderTexture.active = active;
                entry.Blanked = target;
            }
            Suppress(primary);
            if (entry.Secondary != null && entry.Secondary.enabled)
                Suppress(entry.Secondary);
        }
    }

    private static void Suppress(Camera camera)
    {
        camera.enabled = false;
        Suppressed.Add(camera);
    }

    private static void ResetWarmthAndPrune()
    {
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            if (entry.Primary == null)
                Entries.RemoveAt(i);
            else
                entry.Warmed = false;
        }
    }

    private static void Restore()
    {
        for (var i = 0; i < Suppressed.Count; i++)
        {
            var camera = Suppressed[i];
            if (camera != null)
                camera.enabled = true;
        }
        Suppressed.Clear();
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= BeforeRender;
        RenderPipelineManager.endContextRendering -= AfterContext;
        _appliedFrame = -1;
        _lastSkippedFrame = -1000;
        StopMeasurement();
        Restore();
        ResetWarmthAndPrune();
    }

    private void OnDestroy() => OnDisable();
}
