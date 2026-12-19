using NOVR.MotionControls;
using UnityEngine;

namespace NOVR.VrUi;

// All inputs and outputs are relative to the tracking rig. Motion of the rig
// itself must never be included in the low-pass filter. Only the menu moves,
// never the controller sample used to point at or operate it.
internal static class WristMenuMotion
{
    internal static void Follow(ref Vector3 position, ref Quaternion rotation,
        Vector3 target, Quaternion facing, float elapsed)
    {
        var delta = target - position;
        var distance = delta.magnitude;
        const float quiet = .0018f;
        if (distance > quiet && FlightControlMath.IsFinite(distance))
        {
            // Small corrections settle gently. A deliberate sweep catches
            // up faster. Subtract the quiet radius to avoid crossing a step.
            var response = 12f + 14f * FlightControlMath.Clamp(distance / .075f, 0f, 1f);
            var blend = FlightControlMath.SmoothingWeight(elapsed, response);
            position += delta * (blend * (1f - quiet / distance));
        }
        var degrees = Quaternion.Angle(rotation, facing);
        const float still = .22f;
        if (degrees > still && FlightControlMath.IsFinite(degrees))
        {
            var response = 12f + 14f * FlightControlMath.Clamp(degrees / 9f, 0f, 1f);
            var blend = FlightControlMath.SmoothingWeight(elapsed, response);
            rotation = Quaternion.Slerp(rotation, facing, blend * (1f - still / degrees));
        }
    }
}
