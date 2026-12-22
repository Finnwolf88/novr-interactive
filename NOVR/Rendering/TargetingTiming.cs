using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace NOVR.Rendering;

// Writes log lines per target selection (up to a dozen a session) comparing the frame time
// just before a target was selected with the frame time while it stays selected, plus the CPU time
// URP spends submitting the target camera and its interface camera. A rise much larger than
// the two cameras' times points at something else that changes with a target, such as the HUD.
// Stalls (frames over two and a half times the usual) and garbage collections are counted on
// both sides: a flicker every few seconds with a target selected shows up there.
internal sealed class TargetingTiming : MonoBehaviour
{
    private const float BeforeSeconds = 3f, SettleSeconds = 1f, MeasureSeconds = 6f, MinimumBefore = 1f;
    private const int MaximumReports = 12;

    private static Camera? _camera, _interface;
    private readonly Queue<(float Time, float Delta, int Collections)> _before = new();
    private bool _wasActive, _hooked;
    private int _reports;
    private float _settleUntil = -1f, _measureUntil = -1f, _beforeMs;
    private double _frameSeconds;
    private int _frames;
    private long _cameraTicks, _interfaceTicks, _cameraStart, _interfaceStart;
    private int _cameraRenders, _interfaceRenders;
    private int _beforeStalls, _stalls, _collectionsAtStart;
    private float _beforeSeconds, _beforeLongest, _longest;
    private int _beforeCollections;

    internal static void Track(Camera? camera, Camera? interfaceCamera)
    {
        if (camera == null)
            return;
        _camera = camera;
        _interface = ReferenceEquals(interfaceCamera, camera) ? null : interfaceCamera;
    }

    private void OnDisable() => Unhook();

    private void Update()
    {
        var now = Time.unscaledTime;
        var delta = Time.unscaledDeltaTime;
        // A target selection, not the target camera: some aircraft have no target camera at all.
        var hud = SceneSingleton<CombatHUD>.i;
        var targets = hud != null ? hud.GetTargetList() : null;
        var active = targets != null && targets.Count > 0;
        if (active != _wasActive)
        {
            _wasActive = active;
            if (active)
                BeginSelection(now);
            else
                EndSelection();
            return;
        }
        if (!active)
        {
            _before.Enqueue((now, delta, System.GC.CollectionCount(0)));
            while (_before.Count > 0 && now - _before.Peek().Time > BeforeSeconds)
                _before.Dequeue();
            return;
        }
        if (_settleUntil > 0f && now >= _settleUntil)
        {
            _settleUntil = -1f;
            _measureUntil = now + MeasureSeconds;
            _collectionsAtStart = System.GC.CollectionCount(0);
            Hook();
            return;
        }
        if (_measureUntil <= 0f)
            return;
        _frameSeconds += delta;
        _frames++;
        if (delta > _longest)
            _longest = delta;
        if (delta * 1000f > _beforeMs * 2.5f)
            _stalls++;
        if (now >= _measureUntil)
            Report();
    }

    private void BeginSelection(float now)
    {
        _settleUntil = _measureUntil = -1f;
        if (_reports >= MaximumReports || !XRSettings.enabled || _before.Count < 10 ||
            now - _before.Peek().Time < MinimumBefore)
        {
            _before.Clear();
            return;
        }
        double sum = 0;
        foreach (var sample in _before)
            sum += sample.Delta;
        _beforeMs = (float)(sum * 1000.0 / _before.Count);
        _beforeStalls = 0;
        _beforeLongest = 0f;
        int? firstCollections = null, lastCollections = null;
        foreach (var sample in _before)
        {
            if (sample.Delta * 1000f > _beforeMs * 2.5f)
                _beforeStalls++;
            if (sample.Delta > _beforeLongest)
                _beforeLongest = sample.Delta;
            firstCollections ??= sample.Collections;
            lastCollections = sample.Collections;
        }
        _beforeCollections = (lastCollections ?? 0) - (firstCollections ?? 0);
        _beforeSeconds = (float)sum;
        _stalls = 0;
        _longest = 0f;
        _before.Clear();
        _frameSeconds = 0;
        _frames = _cameraRenders = _interfaceRenders = 0;
        _cameraTicks = _interfaceTicks = 0;
        _settleUntil = now + SettleSeconds;
    }

    private void EndSelection()
    {
        if (_measureUntil > 0f && _frames > 0)
            Report();
        _settleUntil = _measureUntil = -1f;
        Unhook();
        _before.Clear();
    }

    private void Report()
    {
        _measureUntil = -1f;
        Unhook();
        if (_frames == 0)
            return;
        _reports++;
        var withMs = (float)(_frameSeconds * 1000.0 / _frames);
        var collections = System.GC.CollectionCount(0) - _collectionsAtStart;
        var seconds = (float)_frameSeconds;
        Debug.Log("[NOVR] Targeting stalls: " + _stalls + " in " + seconds.ToString("F1") + " s with a target (longest " + (_longest * 1000f).ToString("F0") +
                  " ms, " + collections + " garbage collections) vs " + _beforeStalls + " in " + _beforeSeconds.ToString("F1") + " s before (longest " +
                  (_beforeLongest * 1000f).ToString("F0") + " ms, " + _beforeCollections + " garbage collections).");
        var config = ModConfiguration.Current;
        var light = config != null && config.LightTargetCamera.Value;
        Debug.Log("[NOVR] Targeting timing: frame " + withMs.ToString("F1") + " ms with a target vs " + _beforeMs.ToString("F1") +
                  " ms before (" + (withMs - _beforeMs).ToString("+0.0;-0.0") + " ms, " + (1000f / withMs).ToString("F0") + " vs " +
                  (1000f / _beforeMs).ToString("F0") + " fps). Target camera " + PerRender(_cameraTicks, _cameraRenders) + " CPU on " +
                  Share(_cameraRenders) + " of frames, its interface camera " + PerRender(_interfaceTicks, _interfaceRenders) + " on " +
                  Share(_interfaceRenders) + ". Light camera " + (light ? "on" : "off") +
                  (config == null ? "" : ", half-rate " + (CockpitScreenCadence.Enabled ? "on, 1/" + CockpitScreenCadence.TargetInterval : "off") +
                   ", resolution " + config.TargetCameraResolution.Value.ToString("0.##") + ", detail " + config.TargetCameraDetail.Value.ToString("0.##") +
                   ", clouds " + (config.TargetCameraClouds.Value ? "on" : "off")) + ", camera mode " + CameraStateManager.cameraMode + ".");
    }

    private string PerRender(long ticks, int renders) =>
        renders == 0 ? "not drawn" : (ticks * 1000.0 / Stopwatch.Frequency / renders).ToString("F2") + " ms";

    private string Share(int renders) => (_frames == 0 ? 0 : 100 * renders / _frames) + "%";

    private void Hook()
    {
        if (_hooked)
            return;
        _hooked = true;
        RenderPipelineManager.beginCameraRendering += BeginCamera;
        RenderPipelineManager.endCameraRendering += EndCamera;
    }

    private void Unhook()
    {
        if (!_hooked)
            return;
        _hooked = false;
        RenderPipelineManager.beginCameraRendering -= BeginCamera;
        RenderPipelineManager.endCameraRendering -= EndCamera;
    }

    private void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        if (ReferenceEquals(camera, _camera))
            _cameraStart = Stopwatch.GetTimestamp();
        else if (ReferenceEquals(camera, _interface))
            _interfaceStart = Stopwatch.GetTimestamp();
    }

    private void EndCamera(ScriptableRenderContext context, Camera camera)
    {
        if (ReferenceEquals(camera, _camera) && _cameraStart != 0)
        {
            _cameraTicks += Stopwatch.GetTimestamp() - _cameraStart;
            _cameraStart = 0;
            _cameraRenders++;
        }
        else if (ReferenceEquals(camera, _interface) && _interfaceStart != 0)
        {
            _interfaceTicks += Stopwatch.GetTimestamp() - _interfaceStart;
            _interfaceStart = 0;
            _interfaceRenders++;
        }
    }
}
