using System;

namespace NOVR.MotionControls;

// Only the two private sleeve bones are fitted. The native skeleton, shoulder
// anchor, tracked glove, hit tests and flight input all keep their own poses.
internal static class ArmReachMath
{
    internal const float MaximumScale = 1.65f;
    private const float SeatedReach = .78f, BendAllowance = .018f;
    internal readonly struct Reach
    {
        internal readonly float Distance, Scale, Opacity;
        internal Reach(float distance, float scale, float opacity)
        {
            Distance = distance;
            Scale = scale;
            Opacity = opacity;
        }

        internal bool Valid => Scale >= 1;
    }

    internal static Reach Evaluate(float upper, float forearm, float distance)
    {
        if (!FlightControlMath.IsFinite(upper) || !FlightControlMath.IsFinite(forearm) || !FlightControlMath.IsFinite(distance) || upper < .05f || forearm < .05f || distance < .001f)
            return default;
        var length = upper + forearm;
        if (!FlightControlMath.IsFinite(length))
            return default;
        // The 0.35 bind pose is only 45.5 cm from shoulder to wrist. Fit the
        // seated reach of a tracked pilot, with a proportional cap on small
        // rigs. Taller rigs retain at least their original reach.
        var maximum = Math.Max(length, Math.Min(SeatedReach, length * MaximumScale - BendAllowance));
        var minimum = Math.Abs(upper - forearm) + .002f;
        var solvedDistance = Math.Max(minimum, Math.Min(maximum, distance));
        // Keep the native lengths for compact poses. Ease into a small
        // residual bend over 12 cm, so the elbow never locks or flips when
        // reaching through the original endpoint.
        var extra = solvedDistance + BendAllowance - length;
        var smoothExtra = extra <= -.06f ? 0 : extra >= .06f ? extra : (extra + .06f) * (extra + .06f) / .24f;
        var scale = 1 + smoothExtra / length;
        // Keep the cuff connected right through the outer 4 cm fade.
        var fadeStart = maximum - .04f;
        var t = FlightControlMath.Clamp((distance - fadeStart) / (maximum - fadeStart), 0, 1);
        var opacity = 1 - t * t * (3 - 2 * t);
        // A hand folded almost into the shoulder also approaches an invalid IK
        // triangle. Fade that narrow range rather than abruptly clipping it.
        var near = FlightControlMath.Clamp((distance - minimum) / .025f, 0, 1);
        opacity *= near * near * (3 - 2 * near);
        return new Reach(solvedDistance, scale, opacity);
    }

    internal static bool Triangle(float upper, float forearm, float distance, out float along, out float height)
    {
        along = height = 0;
        if (!FlightControlMath.IsFinite(upper) || !FlightControlMath.IsFinite(forearm) || !FlightControlMath.IsFinite(distance) || upper <= 0 || forearm <= 0 || distance <= 0 || distance >= upper + forearm || distance <= Math.Abs(upper - forearm))
            return false;
        // Double precision and Heron's factors retain a useful bend near full
        // extension instead of subtracting two almost identical float squares.
        double a = upper, b = forearm, d = distance;
        along = (float)((a * a - b * b + d * d) / (2 * d));
        height = (float)(Math.Sqrt((a + b + d) * (a + b - d) * (d + a - b) * (d - a + b)) / (2 * d));
        return FlightControlMath.IsFinite(along) && FlightControlMath.IsFinite(height);
    }
}
