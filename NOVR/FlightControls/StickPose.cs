using System;
using UnityEngine;

namespace NOVR.MotionControls;

// The provider can deliver a valid quaternion with a one-frame orientation
// jump. Reject the outlier before deriving pitch, roll, twist or visual tilt.
internal sealed class StickRotationGuard
{
    private Quaternion _accepted;
    private float _acceptedAt;
    private int _frame;
    private bool _skipped;

    internal bool TrySample(Quaternion raw, bool continuing, float now, int frame, out Quaternion rotation)
    {
        // Physics and Update share a single cached hand sample for this frame.
        rotation = _accepted;
        if (continuing && _frame == frame) return true;
        _frame = frame;
        // The minimum jump exceeds a full custom throw. Give a long frame
        // proportionally more travel. Quaternion.Angle treats q and -q alike.
        if (continuing && Quaternion.Angle(_accepted, raw) > Math.Max(75f, 1800f * (now - _acceptedAt)))
        {
            // Bridge one bad sample. Continued jumps invalidate only this grip
            // and require a fresh squeeze instead of accepting a new neutral.
            if (_skipped) return false;
            _skipped = true;
            return true;
        }
        _skipped = false;
        _acceptedAt = now;
        rotation = _accepted = raw;
        return true;
    }
}

internal static class StickPose
{
    // Invert the two projected atan2 measurements from SampleStick. Sequential
    // Euler rotations distort diagonal movement. Twist about the tilted shaft
    // last so rudder never changes where the stick points.
    internal static Quaternion Rotation(float pitchDegrees, float rollDegrees, float yawDegrees)
    {
        const float radians = (float)Math.PI / 180f;
        var shaft = new Vector3((float)Math.Tan(rollDegrees * radians), 1f, (float)Math.Tan(pitchDegrees * radians));
        return Quaternion.FromToRotation(Vector3.up, shaft) * Quaternion.AngleAxis(yawDegrees, Vector3.up);
    }
}
