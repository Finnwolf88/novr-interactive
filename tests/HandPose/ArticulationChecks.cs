using NOVR.MotionControls;
using UnityEngine;
using static NOVR.MotionControls.GloveBones;

internal static class ArticulationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        float Hold(int joint, bool stick, float pressure = 0) => HandArticulation.HandleCurl(joint, stick, false, pressure, 0);
        check(Hold(MiddleIntermediate, true) > Hold(MiddleIntermediate, false), "Broad throttle needs less curl than stick");
        check(Hold(LittleIntermediate, true) > Hold(MiddleIntermediate, true), "Outer fingers wrap progressively");
        check(Hold(IndexIntermediate, true, 1) > Hold(IndexIntermediate, true) &&
            Hold(RingIntermediate, true, 1) == Hold(RingIntermediate, true), "Only the index moves with the trigger");
        var hand = new HandArticulation();
        float Curl(int joint) => hand.Curl(joint, false, false, 0);
        var rest = new ControllerSample { Valid = true, Rotation = Quaternion.identity };
        hand.Sample(rest, false, false, 0f, true);
        var relaxed = Enumerable.Range(0, GloveBones.Count).Select(Curl).ToArray();
        check(Curl(IndexIntermediate) < Curl(MiddleIntermediate) &&
              Curl(MiddleIntermediate) < Curl(RingIntermediate) && Curl(RingIntermediate) < Curl(LittleIntermediate),
              "Relaxed fingers should fall progressively toward the palm.");
        var grip = rest;
        grip.Grip = 1;
        hand.Sample(grip, false, false, 1f / 90, false);
        check(Curl(IndexIntermediate) == relaxed[IndexIntermediate], "Grip curled the trigger finger.");
        check(Curl(LittleIntermediate) - relaxed[LittleIntermediate] > Curl(MiddleIntermediate) - relaxed[MiddleIntermediate],
            "Grip closed all fingers at once.");
        check(Curl(MiddleIntermediate) > Curl(MiddleDistal), "Fingertip led the middle joint.");
        hand.Sample(grip, false, false, 0f, true);
        check(Curl(MiddleDistal) == 1f && Curl(RingProximal) == 1f && Curl(LittleIntermediate) == 1f, "Lost the full grip.");
        var trigger = rest;
        trigger.Trigger = 1;
        hand.Sample(trigger, false, false, 0f, true);
        check(Curl(IndexDistal) == 1f && Curl(MiddleIntermediate) == relaxed[MiddleIntermediate], "Trigger crossed into grip.");
        for (var joint = IndexMetacarpal; joint <= IndexTip; joint++)
            check(hand.Curl(joint, true, false, 1f) == 0, "Pointing did not fully straighten the index.");
        var touched = rest;
        touched.TriggerTouched = touched.GripTouched = true;
        hand.Sample(touched, false, true, 0f, true);
        foreach (var joint in new[] { ThumbProximal, IndexIntermediate, MiddleIntermediate })
            check(Curl(joint) > relaxed[joint] && Curl(joint) < 1, "Touch should cue partial contact.");
        var invalid = rest;
        invalid.Trigger = float.NaN;
        invalid.Grip = float.PositiveInfinity;
        hand.Sample(invalid, false, false, float.NaN, false);
        check(relaxed.SequenceEqual(Enumerable.Range(0, GloveBones.Count).Select(Curl)), "Bad sample poisoned the next pose.");

        // Compare equal wall time during a rapid reversal, including the short
        // last integration step at refresh rates that do not divide the interval.
        float[]? reference = null;
        foreach (var hz in new[] { 45, 72, 90, 120, 144 })
        {
            hand.Sample(rest, false, false, 0, true);
            foreach (var closing in new[] { true, false })
            {
                var left = closing ? .052f : .023f;
                while (left > 0)
                {
                    var dt = MathF.Min(left, 1f / hz);
                    hand.Sample(closing ? grip : trigger, closing, false, dt, false);
                    left -= dt;
                }
            }
            reference ??= Enumerable.Range(0, GloveBones.Count).Select(Curl).ToArray();
            for (var joint = 0; joint < GloveBones.Count; joint++)
            {
                check(MathF.Abs(Curl(joint) - reference[joint]) < .00001f, "Refresh rate changed finger timing.");
                check(Curl(joint) is >= 0 and <= 1, "Pressure reversal overshot the rig.");
            }
        }
        foreach (var acquiring in new[] { false, true })
        {
            for (var joint = 0; joint < GloveBones.Count; joint++)
            {
                check(HandArticulation.JointProgress(joint, 0, acquiring) == 0 &&
                      HandArticulation.JointProgress(joint, 1, acquiring) == 1,
                      "Hand transition lost a calibrated endpoint.");
            }
            var thumb = HandArticulation.JointProgress(ThumbDistal, .5f, acquiring);
            var pinky = HandArticulation.JointProgress(LittleDistal, .5f, acquiring);
            check(acquiring ? thumb < pinky && pinky < .5f : thumb > pinky && pinky > .5f,
                "Wrists must lead acquisition and follow release.");
        }
        foreach (var left in new[] { false, true })
        {
            Time.unscaledDeltaTime = 1f / 90;
            using var glove = new RiggedGlove(left, new GameObject("tracking").transform, new Material(), default);
            glove.Pose(rest, null, false, false);
            var baseline = glove.Renderer.bones.Select(b => b.localRotation).ToArray();
            var tip = glove.FreeTouchPoint(rest, true);
            for (var i = 0; i < 10; i++) glove.Pose(grip, null, false, false);
            check(Quaternion.Angle(baseline[RingIntermediate], glove.Renderer.bones[RingIntermediate].localRotation) > 20f,
                "Grip did not reach the rig.");
            check((tip - glove.FreeTouchPoint(grip, true)).magnitude < .00001f, "Grip changed the raw contact point.");
            glove.Pose(default, null, false, false);
            glove.Pose(rest, null, false, false);
            for (var joint = 0; joint < GloveBones.Count; joint++)
                check(Quaternion.Angle(baseline[joint], glove.Renderer.bones[joint].localRotation) < .08f,
                    "Tracking recovery replayed a stale grip.");
        }
    }
}
