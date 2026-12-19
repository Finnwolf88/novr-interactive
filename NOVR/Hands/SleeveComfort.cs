using System;
using UnityEngine;

namespace NOVR.MotionControls;

// Guard against intersections at the eyes and collapsed elbows. The glove
// and its contact position remain independent of the sleeve.
internal static class SleeveComfort
{
    private static float Ramp(float value)
    {
        var x = Mathf.Clamp01(value);
        return x * x * (3 - 2 * x);
    }

    internal static float ShoulderVisibility(Vector3 eyes, Vector3 shoulder, Vector3 back)
    {
        var panel = back - shoulder;
        var t = Vector3.Dot(eyes - shoulder, panel) / Mathf.Max(panel.sqrMagnitude, .000001f);
        var distance = Vector3.Distance(eyes, shoulder + panel * Mathf.Clamp01(t));
        // One distance for both eyes. A head turn by itself must never hide
        // an arm, including when looking straight down at the controls.
        return FlightControlMath.IsFinite(distance) ? Ramp((distance - .10f) / .05f) : 0f;
    }

    internal static float FoldVisibility(float alignment, float distance)
    {
        // A tucked hand can bend the elbow past 150 degrees. Reserve the fade
        // for a nearly doubled-back sleeve, between about 155 and 165 degrees.
        return FlightControlMath.IsFinite(alignment)
            ? Ramp((alignment + .966f) / .060f) * Ramp((distance - .09f) / .05f) : 0f;
    }

    internal static (float upper, float forearm) ClothRoll(float roll)
    {
        // Limit sleeve torsion independently of the tracked glove. The sine
        // is continuous at the +/-180° wrap and cannot wind up over turns.
        if (!FlightControlMath.IsFinite(roll))
            return default;
        var swivel = (float)Math.Sin(roll * Math.PI / 180);
        return (12f * swivel, 64f * swivel);
    }

    internal static Quaternion Cuff(Quaternion forearm, Quaternion wrist)
    {
        // This is the private cuff bone. The real glove keeps all six degrees
        // of freedom, even while a bent wrist would invert the sleeve end.
        var angle = Quaternion.Angle(forearm, wrist);
        if (angle <= 70f) return wrist;
        // Ease back to the forearm axis near inversion. The shortest
        // rotation is ambiguous there, even for a slow controller turn.
        var allowed = 70f * Ramp((180f - angle) / 80f);
        return Quaternion.Slerp(forearm, wrist, allowed / angle);
    }
}
