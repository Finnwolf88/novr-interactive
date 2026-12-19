using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace NOVR.Rendering;

// Connect the production Unity 6 pass entry directly to the production reader.
internal sealed partial class FixedFoveationRuntime
{
    private static FixedFoveationRuntime? _instance;
    private static bool IsAvailable => _instance != null;
    private FixedFoveationLevel _level = FixedFoveationLevel.Maximum;
    private float _nextStatus;

    internal static void CheckUnity6(GazeControl stream, Action<bool, string> check)
    {
        var owner = _instance = new FixedFoveationRuntime();
        var camera = new Camera();
        var projection = new Matrix4x4 { m00 = 1, m11 = 1, m02 = .2f, m12 = .1f };
        InputDevices.Head.Set(CommonUsages.centerEyeRotation, Quaternion.identity);
        stream.Value.isTracked = true;
        stream.Value.rotation = Quaternion.Angles(.2f, -.15f, 0);
        var reads = stream.Reads;
        Time.frameCount++;
        bool Render(int eye, out float x, out float y) =>
            owner.ResolveCenter(camera, default, projection, eye, 2048, 2048, eye == 1, out x, out y);
        check(Render(0, out var x, out var y) && stream.Reads == reads && x == .4f && y == .55f,
            "fixed rendering never samples the device");
        SetEyeTracking(true);
        check(owner._nextStatus == 0 && Render(0, out x, out y) && x > .45f && y < .5f &&
              owner.RenderLevelForEye(0) == FixedFoveationLevel.Maximum, "active gaze moves the protected region");
        check(Render(1, out var rightX, out var rightY) && x == rightX && Math.Abs(1 - y - rightY) < 1e-5f &&
              stream.Reads == reads + 1, "both eyes share input with correct flipped target");
        InputState.currentTime += .06;
        Time.frameCount++;
        check(Render(0, out x, out y) && x == .4f && y == .55f &&
              owner.RenderLevelForEye(0) == FixedFoveationLevel.Strong, "strict profile clamps stale input immediately");
        InputState.currentTime -= .06;
        Time.frameCount++;
        stream.DisconnectDuringRead = true;
        check(Render(0, out x, out _) && x == .4f && Render(1, out rightX, out _) && rightX == .4f &&
              Debug.Warnings.Count == 1 && !Debug.Warnings[0].Contains("Simulated"),
            "device exception keeps both eyes fixed without logging input details");
        Time.frameCount++;
        stream.DisconnectDuringRead = false;
        check(Render(0, out x, out _) && x > .45f && owner.RenderLevelForEye(0) == FixedFoveationLevel.Maximum,
            "fresh gaze restores the selected profile");
        SetEyeTracking(false);
        check(Render(0, out x, out _) && x == .4f, "switching off clears the centre immediately");
        _instance = null;
    }
}
