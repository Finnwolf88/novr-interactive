using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace NOVR.Rendering;

// LinuxXR has its own OpenXR instance and input actions. Do not load UnityOpenXR,
// open another session or feed eye movements into the cockpit's head-directed cue.
internal sealed class LinuxFoveationRuntime : MonoBehaviour
{
    // Values mirror LinuxXR_NOVR_ReadGazeV1 in the optional LinuxXR provider.
    internal enum State
    {
        Waiting, Unsupported, NoDevice, Unbound, Unfocused, Untracked,
        NoClock, Stale, Invalid, Tracked
    }
    [Flags]
    internal enum Capabilities : uint
    {
        AdvertisesGaze = 1, EnabledGaze = 2, DeviceGaze = 4, BoundGaze = 8,
        OffersFragmentDensity = 16, OffersShadingRate = 32, OffersEyeFoveation = 64
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Sample
    {
        internal Capabilities Caps;
        internal float X, Y, Z, AgeMs;
    }
    [DllImport("LinuxXR", EntryPoint = "LinuxXR_NOVR_ReadGazeV1", CallingConvention = CallingConvention.Cdecl)]
    private static extern State ReadGaze(out Sample sample, int size);
    private const int SampleSize = 20;
    private const string Off = "Off";
    private const string Waiting = "Off, waiting for LinuxXR";
    private const Capabilities Gaze = Capabilities.AdvertisesGaze | Capabilities.EnabledGaze |
        Capabilities.DeviceGaze | Capabilities.BoundGaze;
    private State _lastState;
    private Capabilities _lastCaps;
    private bool _reported;
    private bool _reportedTracking;
    private bool _requested;
    private int _frame = -1;
    private Vector3 _direction;
    internal static string Status { get; private set; } = Off;

    private void Awake()
    {
        _requested = Application.platform == RuntimePlatform.LinuxPlayer &&
            Environment.GetEnvironmentVariable("NOVR_LINUX_FOVEATION") == "1";
        Status = _requested ? Waiting : Off;
        if (!_requested)
            enabled = false;
    }

    private void LateUpdate()
    {
        if (!_requested)
            return;
        if (!XRSettings.enabled)
        {
            Forget();
            Status = Waiting;
            return;
        }
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan)
        {
            Stop("Vulkan required");
            return;
        }
        try
        {
            var state = ReadGaze(out var sample, SampleSize);
            if (state < State.Waiting || state > State.Tracked)
            {
                Stop("incompatible gaze provider");
                return;
            }
            UpdateSample(state, sample);
        }
        catch (Exception e)
        {
            // The ordinary LinuxXR build deliberately has no NOVR gaze export.
            Stop("gaze provider unavailable (" + e.GetType().Name + ")");
        }
    }

    internal void UpdateSample(State state, Sample sample)
    {
        _frame = -1;
        _direction = default;
        if (state == State.Tracked)
        {
            var norm = sample.X * sample.X + sample.Y * sample.Y + sample.Z * sample.Z;
            if ((sample.Caps & Gaze) == Gaze && sample.AgeMs >= 0 && sample.AgeMs <= 100 &&
                sample.Z > 0 && norm >= .99f && norm <= 1.01f)
            {
                _frame = Time.frameCount;
                _direction = new Vector3(sample.X, sample.Y, sample.Z);
            }
            else
                state = State.Invalid;
        }
        if (state == State.Waiting)
        {
            Forget();
            Status = Waiting;
            return;
        }
        if (_reported && _lastState == state && _lastCaps == sample.Caps)
            return;

        // Only the render graph can report an actual attachment. Tracking
        // alone is useful for diagnostics but does not establish coverage.
        var mode = Environment.GetEnvironmentVariable("NOVR_LINUX_VRS") == "1"
            ? "Gaze VRS requested" : "Off (eye input only)";
        Status = $"{mode}, gaze={state}, " +
            $"capabilities={sample.Caps}, Unity={SystemInfo.foveatedRenderingCaps}";
        if (!_reported || _lastCaps != sample.Caps || (!_reportedTracking && state == State.Tracked))
            Debug.Log("[NOVR] Linux XR foveation: " + Status);
        _reportedTracking |= state == State.Tracked;
        _reported = true;
        _lastState = state;
        _lastCaps = sample.Caps;
    }

    // Only a head-relative direction from this frame. No gaze data is persisted.
    internal bool TryGetDirection(out Vector3 direction)
    {
        if (_frame == Time.frameCount && XRSettings.enabled)
        {
            direction = _direction;
            return true;
        }
        direction = default;
        return false;
    }
    private void Forget()
    {
        _frame = -1;
        _direction = default;
        _reported = false;
        _reportedTracking = false;
    }
    private void Stop(string reason)
    {
        _requested = false;
        enabled = false;
        Forget();
        Status = "Off, " + reason;
        Debug.LogWarning("[NOVR] Linux XR foveation: " + Status);
    }
    private void OnDisable()
    {
        Forget();
        Status = Off;
    }
}
