using NOVR.MotionControls;
using UnityEngine;

internal static class StickPoseChecks
{
    internal static void Run(Action<bool, string> check)
    {
        static bool Near(float a, float b) => MathF.Abs(a - b) < .0001f;
        static bool Matches(Vector3 a, Vector3 b) => (a - b).magnitude < .00005f;

        foreach (var axis in new[] { Vector3.right, Vector3.forward, Vector3.up })
        {
            var guard = new StickRotationGuard();
            var neutral = Quaternion.Euler(23, -41, 19);
            var applied = Quaternion.AngleAxis(18.5f, axis) * neutral;
            var flipped = new Quaternion(-applied.x, -applied.y, -applied.z, -applied.w);
            var jump = Quaternion.AngleAxis(149, axis) * applied;
            bool Sample(Quaternion raw, float time, int frame, Quaternion expected, bool held = true) =>
                guard.TrySample(raw, held, time, frame, out var accepted) && accepted.Equals(expected);
            check(Sample(neutral, 1, 0, neutral, false), "Grip captures current neutral");
            check(Sample(applied, 1.01f, 1, applied), "Normal tilt receives no filtering or delay");
            check(Sample(flipped, 1.02f, 2, flipped), "Sign-equivalent quaternion is not a jump");
            check(Sample(jump, 1.03f, 3, flipped), "One impossible rotation holds the last good pose");
            check(Sample(jump, 1.04f, 3, flipped), "Duplicate physics and render calls count once");
            check(Sample(neutral, 1.05f, 4, neutral), "Recovery reaches the command and visual together");
            var stop = Quaternion.AngleAxis(60, axis) * neutral;
            check(Sample(stop, 1.06f, 5, stop), "Maximum custom throw passes even in a short frame");
            var opposite = Quaternion.AngleAxis(-60, axis) * neutral;
            check(Sample(opposite, 1.15f, 6, opposite), "A slow frame permits a full stop-to-stop move");
            check(Sample(stop, 1.16f, 7, opposite), "A new spike is bridged after recovery");
            check(!guard.TrySample(stop, true, 1.17f, 8, out _), "Persistent jump invalidates grip");
            check(Sample(jump, 1.18f, 9, jump, false), "Regrab captures a new baseline without filtering");
        }

        // Move the wrist in cockpit axes, then measure the rendered shaft.
        // Comparing the shaft against the actual wrist catches visual gain,
        // sign errors, and accidentally driving the model from shaped commands.
        foreach (var limit in new[] { 15f, 5f, 60f })
        foreach (var axis in new[] { Vector3.right, Vector3.forward * -1 })
        foreach (var fraction in new[] { -1.2f, -1f, -.5f, -.1f, 0f, .1f, .5f, 1f, 1.2f })
        {
            var wrist = Quaternion.AngleAxis(limit * fraction, axis) * Vector3.up;
            var input = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, limit, 0, 1, rollCenterSensitivity: 1f);
            var travel = Math.Clamp(fraction, -1f, 1f);
            var pitch = axis.x == 1f ? travel : 0f;
            var roll = axis.x == 1f ? 0f : travel;
            var message = $"Limit {limit}°, requested pitch {pitch}, roll {roll}, wrist fraction {fraction}";
            check(Near(input.pitch, pitch) && Near(input.roll, roll), message + " produced a wrong linear command");
            check(Near(input.pitchDegrees, limit * pitch) && Near(input.rollDegrees, limit * roll),
                message + " changed angular travel");
            var shaft = StickPose.Rotation(input.pitchDegrees, input.rollDegrees, 0) * Vector3.up;
            var expected = MathF.Abs(fraction) <= 1 ? wrist : Quaternion.AngleAxis(limit * travel, axis) * Vector3.up;
            check(Matches(shaft, expected), message + " moved the visual grip away from the physical stop or wrist");
        }

        // Compare the same calibrated input, including hand movement, with
        // and without the softer roll. Check the shaft separately from the
        // aircraft command and preserve the configured pitch curve exactly.
        foreach (var direction in new[] { -1, 1 })
        foreach (var translation in new[] { false, true })
        {
            var previous = 0f;
            for (var i = 0; i <= 100; i++)
            {
                var fraction = direction * i / 100f;
                var wrist = StickPose.Rotation(-7f, translation ? 0f : 18.5f * fraction, 14f) * Vector3.up;
                var lateral = translation ? .06f * fraction : 0f;
                var before = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, 18.5f, .1f, 1.5f, lateral, -.025f, 1f);
                var after = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, 18.5f, .1f, 1.5f, lateral, -.025f);
                check(BitConverter.SingleToInt32Bits(before.pitch) == BitConverter.SingleToInt32Bits(after.pitch) &&
                      before.pitchDegrees == after.pitchDegrees && before.rollDegrees == after.rollDegrees,
                    "Softening roll changed pitch or the physical handle angle.");
                var raw = FlightControlMath.Axis(before.rollDegrees / 18.5f, .1f, 1.5f);
                check(raw == before.roll && Near(after.roll, raw * (.82f + .18f * MathF.Abs(raw))),
                    "Roll sensitivity must follow the saved response curve and allow exact opt-out.");
                check(after.roll * direction >= previous && MathF.Abs(after.roll) <= MathF.Abs(raw),
                    "Roll gained sensitivity or reversed before the stop.");
                previous = after.roll * direction;
            }
            check(Near(previous, 1f), "Full left or right roll was lost.");
        }
        foreach (var bad in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            check(FlightControlMath.SampleStick(.1f, 1, -.1f, 15, .06f, 1.5f, rollCenterSensitivity: bad) ==
                  FlightControlMath.SampleStick(.1f, 1, -.1f, 15, .06f, 1.5f),
                "A malformed roll setting must restore the safe finite default.");

        foreach (var sx in new[] { -1, 1 })
        foreach (var sz in new[] { -1, 1 })
        {
            var wrist = new Vector3(.2f * sx, 1, .1f * sz).normalized;
            var tilt = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, 15, .06f, 1.5f);
            var basePose = StickPose.Rotation(tilt.pitchDegrees, tilt.rollDegrees, 0);
            foreach (var yaw in new[] { -35f, 0f, 35f })
            {
                var pose = StickPose.Rotation(tilt.pitchDegrees, tilt.rollDegrees, yaw);
                check(Matches(pose * Vector3.up, wrist), "Diagonal tilt must follow the wrist through rudder twist");
                var twist = Quaternion.Inverse(basePose) * pose;
                check(Matches(twist * Vector3.forward, Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward),
                    "Rudder twist must rotate the grip around its own shaft");
            }
            var corner = FlightControlMath.SampleStick(sx, 1, sz, 15, .06f, 1.5f);
            check(corner.pitch == sz && corner.roll == sx && corner.pitchDegrees == 15 * sz && corner.rollDegrees == 15 * sx,
                "Both axes can reach the corner without radial compression");
        }

        // With the old 31.5° / 20% / 1.5 profile, 5° disappeared visually
        // and 15° barely moved the grip. The response curve belongs to the aircraft.
        foreach (var angle in new[] { -15f, -5f, 5f, 15f })
        {
            var wrist = Quaternion.AngleAxis(angle, Vector3.right) * Vector3.up;
            var legacy = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, 31.5f, .2f, 1.5f);
            var current = FlightControlMath.SampleStick(wrist.x, wrist.y, wrist.z, 15, .06f, 1.5f);
            var expected = MathF.Sign(angle) * MathF.Pow(MathF.Max(0, MathF.Abs(angle) / 31.5f - .2f) / .8f, 1.5f);
            check(Near(legacy.pitch, expected) && MathF.Abs(current.pitch) > MathF.Abs(legacy.pitch),
                "The old and new response profiles must produce distinct aircraft commands");
            check(MathF.Abs(angle) < 15 || Near(current.pitch, MathF.Sign(angle)), "15° must reach full pitch");
            foreach (var sample in new[] { legacy, current })
                check(Matches(StickPose.Rotation(sample.pitchDegrees, sample.rollDegrees, 0) * Vector3.up, wrist),
                    "Neither deadzone nor response exponent may reduce visual movement");
        }

        foreach (var bad in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            foreach (var v in new[] { new Vector3(bad, 1, .1f), new Vector3(.1f, bad, 0), new Vector3(.1f, 1, bad) })
                check(FlightControlMath.SampleStick(v.x, v.y, v.z, 15, .06f, 1.5f) == default,
                    "Invalid tracking must neutralize both the commands and the grip");
            var fallback = FlightControlMath.SampleStick(.1f, 1, -.1f, 15, bad, bad);
            check(fallback == FlightControlMath.SampleStick(.1f, 1, -.1f, 15, .06f, 1.5f),
                "Invalid response settings must use finite defaults");
        }
        foreach (var limit in new[] { -1f, 0f, 90f, 180f, float.NaN, float.PositiveInfinity })
            check(FlightControlMath.SampleStick(.1f, 1, -.1f, limit, 0, 1) == default,
                "Invalid travel cannot feed a singular tangent to the stick rotation");

        foreach (var bad in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            check(FlightControlMath.SampleStick(0, 1, 0, 15, 0, 1, bad, 0) == default &&
                  FlightControlMath.SampleStick(0, 1, 0, 15, 0, 1, 0, bad) == default,
                "Nonfinite translation must not move the rendered or commanded stick.");

        foreach (var limit in new[] { 5f, 15f, 18.5f, 60f })
        foreach (var direction in new[] { -1, 1 })
        {
            var zone = limit == 18.5f ? .10f : .06f;
            var jitter = FlightControlMath.SampleStick(0, 1, 0, limit, 0, 1, .0039f, -.004f);
            check(jitter == default, "Tracking noise moved a neutral stick.");
            var prior = 0f;
            for (var i = 0; i <= 100; i++)
            {
                var degrees = limit * i / 100 * direction;
                var v = StickPose.Rotation(degrees, -degrees, 28) * Vector3.up;
                var wrist = FlightControlMath.SampleStick(v.x, v.y, v.z, limit, zone, 1.5f);
                var arc = FlightControlMath.SampleStick(v.x, v.y, v.z, limit, zone, 1.5f, v.x * .148f, v.z * .148f);
                check(wrist == arc, "Moving the hand along the visual shaft arc doubled its tilt.");
                var combined = FlightControlMath.SampleStick(v.x, v.y, v.z, limit, zone, 1.5f, 0, direction * .035f);
                check(combined.pitch * direction >= prior - .00001f && Near(combined.roll, wrist.roll),
                    "Tilting farther with the arm extended reduced pitch or changed roll.");
                prior = combined.pitch * direction;
            }
            if (limit > 18.5f)
                continue;
            var stop = FlightControlMath.SampleStick(0, 1, 0, limit, zone, 1.5f, .06f * direction, -.06f * direction);
            check(Near(stop.roll, direction) && Near(stop.pitch, -direction), "A 6 cm reach failed to steer into the corner.");
            var half = FlightControlMath.SampleStick(0, 1, 0, limit, zone, 1.5f, 0, .032f * direction);
            check(Near(half.pitchDegrees, direction * limit / 2f) && Near(half.pitch, FlightControlMath.Axis(direction * .5f, zone, 1.5f)),
                "Translation bypassed the configured throw, deadzone or response curve.");
            var tilted = StickPose.Rotation(limit * .25f * direction, 0, 20) * Vector3.up;
            var mixed = FlightControlMath.SampleStick(tilted.x, tilted.y, tilted.z, limit, zone, 1.5f, 0, .032f * direction);
            check(mixed.pitch * direction > half.pitch * direction && Near(mixed.roll, 0),
                "An extra reach should assist a small wrist rotation.");
            var visual = StickPose.Rotation(mixed.pitchDegrees, mixed.rollDegrees, 20);
            check(Matches(visual * Vector3.up, Quaternion.AngleAxis(mixed.pitchDegrees, Vector3.right) * Vector3.up) &&
                  Near(FlightControlMath.StickTwist(visual.y, visual.w, 30, 0, 1), 20f / 30),
                "Translation changed the rudder or the handle disagreed with the sampled pitch.");
        }

        foreach (var toggle in new[] { true, false })
        {
            var grip = new FlightGrip();
            var travel = new StickTranslation();
            var (x, z) = (-.24f, .41f);
            (float lateral, float forward) Sample(float squeeze, bool assist = true)
            {
                var valid = travel.TrySample(x, z, grip.Held && assist, out var lateral, out var forward);
                return grip.Update(valid, squeeze, true, toggle, 1) ? (lateral, forward) : default;
            }
            Sample(0);
            check(Sample(1) == default && grip.Held, "Off-center grab did not establish neutral.");
            x += .018f;
            z -= .036f;
            var first = Sample(1);
            check(Near(first.lateral, .018f) && Near(first.forward, -.036f), "Grip movement used the wrong axes.");
            check(Enumerable.Range(0, 3000).All(_ => Sample(1) == first), "Repeated physics samples accumulated drift.");
            x += .17f;
            check(Sample(1) == default && !grip.Held && Sample(1) == default && !grip.Held,
                "A tracking jump steered the aircraft or rearmed the grip.");
            Sample(0);
            check(Sample(1) == default && grip.Held, "Regrab retained the old neutral.");
            grip.Reset(); // recenter, seat adjustment, menu or tracking loss
            z += .05f;
            check(Sample(1) == default && !grip.Held, "Reset grip inherited the squeeze or a seat offset.");
            Sample(0);
            Sample(1, false);
            z -= .07f;
            check(Sample(1, false) == default && grip.Held, "Wrist-only mode still translated the stick.");
        }
    }
}
