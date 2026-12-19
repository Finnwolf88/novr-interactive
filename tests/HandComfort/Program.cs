using NOVR.MotionControls;

var passed = 0;
void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
    passed++;
}
bool Near(float a, float b, float tolerance = .00001f) => Math.Abs(a - b) <= tolerance;

Check(HandCalibrationMath.Correction(0, .15f) == 0, "Default per-hand correction preserves legacy fit");
Check(Near(HandCalibrationMath.Correction(.005f, .15f), .005f), "Position correction preserves a 5 mm adjustment");
Check(Near(HandCalibrationMath.Correction(-.1f, .15f), -.1f), "Signed correction does not mirror the independently fitted hand");
Check(Near(HandCalibrationMath.Correction(3, .15f), .15f), "Accidental large position correction is bounded");
Check(Near(HandCalibrationMath.Correction(-3, .15f), -.15f), "Negative position correction is bounded");
Check(HandCalibrationMath.Correction(300, 180) == 180, "Rotation correction is bounded");
Check(HandCalibrationMath.Correction(float.NaN, .15f) == 0, "Malformed NaN correction safely retains baseline");
Check(HandCalibrationMath.Correction(float.PositiveInfinity, .15f) == 0, "Infinite correction safely retains baseline");
Check(HandCalibrationMath.Correction(.05f, float.NaN) == 0, "Invalid correction limit is rejected");

var normal = ArmReachMath.Evaluate(.3f, .27f, .45f);
Check(normal.Valid && normal.Opacity == 1 && normal.Scale == 1 && Near(normal.Distance, .45f), "Normal reach stays opaque and does not stretch");
var oldCutoff = ArmReachMath.Evaluate(.3f, .27f, .568f);
Check(oldCutoff.Valid && oldCutoff.Opacity == 1, "Sleeve stays fully opaque at the former hard reach cutoff");
var extended = ArmReachMath.Evaluate(.3f, .27f, .6f);
Check(extended.Valid && extended.Opacity == 1 && extended.Scale > 1, "A modest extra reach keeps the cuff connected without ghosting");
Check(Near(extended.Distance, .6f), "Opaque extended sleeve follows the wrist exactly");
Check(ArmReachMath.Evaluate(.3f, .27f, .625f).Opacity == 1, "The previously invisible outer cutoff is now a fully opaque cockpit reach");
Check(ArmReachMath.Evaluate(.3f, .27f, .74f).Opacity == 1, "A 57 cm arm remains opaque through 74 cm of seated reach");
foreach (var distance in new[] { .16f, .18f, .445f, .455f, .465f, .498628f, .511738f, .568529f, .625919f, .64f, .674091f, .69f })
{
    // Measured FS-20 arm, including the saved stick, the full throttle range,
    // and full throttle with the torso five centimetres farther back.
    var reach = ArmReachMath.Evaluate(.245384f, .209613f, distance);
    Check(reach.Valid && reach.Opacity == 1 && Near(reach.Distance, distance),
        $"FS-20 cuff meets the tracked wrist without fading at {distance * 100:0.0} cm");
}
Check(ArmReachMath.Evaluate(.3f, .27f, float.NaN).Valid == false, "NaN tracking distance cannot enter the IK solver");
Check(ArmReachMath.Evaluate(.3f, .27f, float.PositiveInfinity).Valid == false, "Infinite tracking distance cannot enter the IK solver");
Check(ArmReachMath.Evaluate(.01f, .27f, .2f).Valid == false, "Missing or unusably short arm bones are rejected");
Check(ArmReachMath.Evaluate(float.MaxValue, float.MaxValue, 1).Valid == false, "Overflowing rig dimensions are rejected");
Check(ArmReachMath.Evaluate(.3f, .27f, 0).Valid == false, "Zero shoulder-to-wrist direction is rejected");
Check(ArmReachMath.Evaluate(.3f, .27f, .032f).Opacity <= .00001f, "Impossible inner reach is faded rather than snapping into an invalid triangle");
Check(ArmReachMath.Evaluate(.3f, .27f, .055f).Opacity > .9f, "Sleeve recovers smoothly outside the small inner reach band");
void CheckReach(float upper, float forearm, float maximum)
{
    var length = upper + forearm;
    var label = $"{length * 100:0.0} cm rig";
    var minimum = Math.Abs(upper - forearm) + .002f;
    var fadeStart = maximum - .04f;
    var inside = ArmReachMath.Evaluate(upper, forearm, minimum + .0125f);
    Check(Near(inside.Opacity, .5f) && Near(inside.Distance, minimum + .0125f),
        $"{label} eases out of a collapsed elbow over 25 mm");
    var fading = ArmReachMath.Evaluate(upper, forearm, maximum - .02f);
    Check(Near(fading.Opacity, .5f) && Near(fading.Distance, maximum - .02f),
        $"{label} keeps the cuff attached through the final 4 cm fade");
    var outer = ArmReachMath.Evaluate(upper, forearm, maximum);
    var tooFar = ArmReachMath.Evaluate(upper, forearm, 9f);
    Check(outer.Valid && Near(outer.Opacity, 0f) && Near(outer.Distance, maximum) &&
          tooFar.Opacity == 0 && Near(tooFar.Distance, maximum) && Near(tooFar.Scale, outer.Scale),
        $"{label} stops stretching at the hidden outer limit");

    // Sample both fades and the full transition from rigid to extended at
    // 0.05 mm intervals. Maximum fade slopes are 1.5 / width for smoothstep.
    const float step = .00005f;
    var previous = ArmReachMath.Evaluate(upper, forearm, .001f);
    bool continuous = true, monotonic = true, bounded = true, attached = true, triangle = true;
    for (var i = 1; i * step <= maximum + .02f; i++)
    {
        var distance = .001f + i * step;
        var reach = ArmReachMath.Evaluate(upper, forearm, distance);
        var inner = distance <= minimum + .025f + step;
        continuous &= Math.Abs(reach.Opacity - previous.Opacity) < (inner ? .0031f : .002f) &&
                      Math.Abs(reach.Scale - previous.Scale) * length < step + .000001f &&
                      Math.Abs(reach.Distance - previous.Distance) < step + .000001f;
        monotonic &= (inner ? reach.Opacity >= previous.Opacity : reach.Opacity <= previous.Opacity) &&
                     reach.Scale >= previous.Scale && reach.Distance >= previous.Distance;
        bounded &= reach.Valid && reach.Opacity is >= 0f and <= 1f && reach.Scale <= 1.65001f &&
                   reach.Distance >= minimum && reach.Distance <= maximum + .00001f;
        if (distance >= minimum + .025f && distance <= fadeStart)
            attached &= Near(reach.Opacity, 1f);
        if (reach.Opacity > 0)
            attached &= Near(reach.Distance, distance);
        if (distance <= length - .078f)
            attached &= Near(reach.Scale, 1f);
        triangle &= length * reach.Scale - reach.Distance >= .01799f &&
                    ArmReachMath.Triangle(upper * reach.Scale, forearm * reach.Scale, reach.Distance,
                        out var along, out var height) && float.IsFinite(along) && height > 0 && float.IsFinite(height);
        previous = reach;
    }
    Check(continuous, $"{label} has continuous opacity, scale and wrist travel");
    Check(monotonic, $"{label} never reverses an extension or reappears past its fade");
    Check(bounded, $"{label} keeps both reach and scale within finite limits");
    Check(attached, $"{label} keeps ordinary reaches opaque, compact poses unstretched and visible wrists attached");
    Check(triangle, $"{label} retains a solvable elbow and at least 18 mm of bend allowance");
}

CheckReach(.245384f, .209613f, .732745f);
CheckReach(.3f, .27f, .78f);
CheckReach(.15f, .12f, .4275f);
CheckReach(.05f, .05f, .147f);
CheckReach(.60f, .50f, 1.10f);
var large = ArmReachMath.Evaluate(.6f, .5f, 9);
Check(large.Opacity == 0 && Near(large.Distance, 1.10f) && large.Scale < 1.03f,
    "Large pilot rigs keep their native length with a slight residual bend");
var small = ArmReachMath.Evaluate(.15f, .12f, 9);
Check(small.Opacity == 0 && Near(small.Scale, 1.65f) && Near(small.Distance, .4275f),
    "Small pilot rigs use a proportional cap below the seated maximum");
Console.WriteLine($"{passed} hand comfort checks passed.");
