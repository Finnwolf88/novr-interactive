using NOVR.MotionControls;
using UnityEngine;
using static NOVR.MotionControls.GloveBones;

internal static class ContactChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // No binary jump around the old 2% trigger threshold. The fitted pad
        // must also be able to rest on the trigger at zero analog pressure.
        foreach (var touched in new[] { false, true })
        {
            var prior = HandArticulation.TriggerContact(0, touched);
            check(prior == (touched ? .85f : 0f), "Trigger rest contact changed.");
            for (var i = 1; i <= 1000; i++)
            {
                var next = HandArticulation.TriggerContact(i / 1000f, touched);
                check(next >= prior && next - prior < .014f, "Low pressure made the index jump.");
                prior = next;
            }
            check(prior == 1f, "Full trigger stopped short of the fitted contact.");
        }
        foreach (var left in new[] { false, true })
        {
            var parent = new GameObject("tracking").transform;
            using var still = new RiggedGlove(left, parent, new Material(), default);
            using var moving = new RiggedGlove(left, parent, new Material(), default);
            var far = new GameObject("distant tracking").transform;
            far.SetPositionAndRotation(new Vector3(80000, 1024, -90000), Quaternion.Euler(7, 22, 4));
            using var distant = new RiggedGlove(left, far, new Material(), default);
            var mount = new GameObject("control base").transform;
            var handle = new GameObject("moving grip").transform;
            mount.SetParent(far, false);
            handle.SetParent(mount, false);
            var probe = new ControllerSample { Valid = true, Position = new Vector3(.01f, -.22f, .2f), Rotation = Quaternion.Euler(-22, 11, 7) };
            foreach (var fingertip in new[] { false, true })
            {
                var expected = still.FreeTouchPoint(probe, fingertip);
                var contact = distant.TrackingTouchPoint(probe, fingertip);
                check(Vector3.Distance(contact, expected) < .000001f, "Spawn position changed the calibrated contact point.");
                var nudged = probe;
                nudged.Position += Vector3.right * .0005f;
                var delta = distant.TrackingTouchPoint(nudged, fingertip) - contact;
                check(Vector3.Distance(delta, Vector3.right * .0005f) < .000001f, "Lost a half-millimetre reach at map scale.");
            }
            for (var i = 0; i < GloveBones.Count; i++)
            {
                var local = still.Renderer.sharedMesh.bindposes[i].MultiplyPoint3x4(Vector3.zero);
                var remote = distant.Renderer.sharedMesh.bindposes[i].MultiplyPoint3x4(Vector3.zero);
                check(Vector3.Distance(local, remote) < .000001f, "Distance from the origin distorted the bind pose.");
            }
            foreach (var (stick, collective) in new[] { (true, false), (false, false), (false, true) })
            {
                var socket = new Pose(Vector3.zero, Quaternion.identity);
                var wrist = collective ? CollectiveHandPoses.Wrist(left) : Fs20HandPoses.Wrist(stick, left);
                var turn = collective ? CollectiveHandPoses.Rotation(left) :
                    stick ? Fs20HandPoses.StickRotation(left) : Quaternion.identity;
                var settings = ModConfiguration.Instance.MotionControls;
                var sample = new ControllerSample
                {
                    Valid = true, Rotation = Quaternion.identity, HasAimPose = true,
                    AimRotation = turn * Quaternion.Inverse(Quaternion.Euler(settings.FreeHandAngles(left))),
                    Position = wrist + turn * (Vector3.back * .06f) - settings.FreeHandOffset(left),
                    Grip = 1f, Trigger = 1f
                };
                var raw = still.FreeTouchPoint(sample, true);
                mount.localPosition = new Vector3(left ? -.2f : .2f, -.22f, .31f);
                handle.localRotation = stick ? StickPose.Rotation(-15f, 15f, 9f) :
                    collective ? Quaternion.Euler(-14, 0, 0) : Quaternion.identity;
                handle.localPosition = stick ? handle.localRotation * (Vector3.up * .04f) - Vector3.up * .04f :
                    collective ? new Vector3(0, .04f, -.008f) : new Vector3(0, 0, .06f);
                var grip = GripSocket.TrackingPose(mount, handle, stick);
                distant.ResetAttachmentTransition();
                distant.Pose(sample, grip, stick, collective);
                var expectedSocket = mount.localPosition + (stick ?
                    handle.localRotation * (Vector3.up * .148f) - Vector3.up * .04f : handle.localPosition);
                var expectedWrist = expectedSocket + handle.localRotation * wrist;
                check(Vector3.Distance(distant.Root.localPosition, expectedWrist) < .000001f,
                    "Large world coordinates moved a glove off its socket.");
                far.position += new Vector3(156, 0, 137);
                handle.localPosition += Vector3.forward * .0005f;
                distant.Pose(sample, GripSocket.TrackingPose(mount, handle, stick), stick, collective);
                check(Vector3.Distance(distant.Root.localPosition, expectedWrist + Vector3.forward * .0005f) < .000001f,
                    "Aircraft motion masked a submillimetre movement of the handle.");
                Vector3? midTip = null;
                foreach (var hz in new[] { 45, 72, 90, 120, 144 })
                {
                    // Simulate a session long enough that absolute float times
                    // lose sub-frame precision. Use equal wall-time checkpoints.
                    Time.unscaledTime = 1_000_000f;
                    Time.unscaledDeltaTime = 1f / hz;
                    still.ResetAttachmentTransition();
                    moving.ResetAttachmentTransition();
                    still.Pose(sample, null, false, false);
                    moving.Pose(sample, null, false, false);
                    var closed = still.Renderer.bones[MiddleIntermediate].localRotation;
                    still.Pose(sample, socket, stick, collective);
                    moving.Pose(sample, socket, stick, collective);
                    var elapsed = 0f;
                    foreach (var until in new[] { .06f, .121f })
                    {
                        while (elapsed < until)
                        {
                            var dt = Math.Min(1f / hz, until - elapsed);
                            elapsed += dt;
                            Time.unscaledDeltaTime = dt;
                            Time.unscaledTime += dt;
                            var t = elapsed / .121f;
                            var trajectory = new Pose(new Vector3(.02f, .03f, .04f) * t,
                                Quaternion.Euler(-15f * t, 12f * t, 15f * t));
                            still.Pose(sample, socket, stick, collective);
                            moving.Pose(sample, trajectory, stick, collective);
                            foreach (var bone in new[] { Wrist, ThumbTip, IndexTip, MiddleTip, LittleTip })
                            {
                                var expected = trajectory.position + trajectory.rotation * still.Renderer.bones[bone].position;
                                check(Vector3.Distance(moving.Renderer.bones[bone].position, expected) < .00002f,
                                    "Acquisition dragged behind a translating or turning socket.");
                            }
                        }
                        if (until == .06f)
                        {
                            var lift = Vector3.Dot(still.Root.position - wrist, turn * Vector3.up);
                            check(lift > .0119f && lift < .0121f, "Crosswise grab lost the 12 mm palm clearance arc.");
                            var tip = still.Renderer.bones[MiddleTip].position;
                            midTip ??= tip;
                            check(Vector3.Distance(midTip.Value, tip) < .00002f, "Refresh rate changed the finger trajectory.");
                            var joint = still.Renderer.bones[MiddleIntermediate].localRotation;
                            var open = Quaternion.identity; // the bundled rig's straight pose
                            var seated = collective ? CollectiveHandPoses.Joint(MiddleIntermediate, left, open, closed) :
                                Fs20HandPoses.Joint(MiddleIntermediate, stick, left, open, closed);
                            var direct = Quaternion.Slerp(closed, seated, HandArticulation.JointProgress(MiddleIntermediate, .5f, true));
                            check(Quaternion.Angle(open, joint) < Quaternion.Angle(open, direct) - 10f,
                                "A closed finger passed through the grip without opening.");
                        }
                    }
                    check(!still.IsTransitioning && !moving.IsTransitioning &&
                        Vector3.Distance(still.Root.position, wrist) < .00001f, "Moving acquisition failed to seat.");
                    check(Vector3.Distance(still.FreeTouchPoint(sample, true), raw) < .00001f, "Arc affected hit testing.");

                    // Release two identical gloves, then move just one tracked
                    // controller. Its visible hand should travel the full delta.
                    still.Pose(sample, socket, stick, collective);
                    moving.Pose(sample, socket, stick, collective);
                    still.Pose(sample, null, false, false);
                    moving.Pose(sample, null, false, false);
                    var shifted = sample;
                    var delta = new Vector3(.01f, .015f, -.02f);
                    shifted.Position += delta;
                    Time.unscaledDeltaTime = 1f / hz;
                    still.Pose(sample, null, false, false);
                    moving.Pose(shifted, null, false, false);
                    check(Vector3.Distance(moving.Root.position, still.Root.position + delta) < .00002f,
                        "Releasing a grip pinned the hand to its old location.");
                    var last = moving.Renderer.bones[MiddleTip].position;
                    moving.Pose(shifted, socket, stick, collective);
                    check(Vector3.Distance(last, moving.Renderer.bones[MiddleTip].position) < .00002f,
                        "An interrupted release snapped the fingertips.");
                    moving.Pose(default, null, false, false);
                    moving.Pose(sample, socket, stick, collective);
                    check(!moving.IsTransitioning && Vector3.Distance(moving.Root.position, wrist) < .00001f,
                        "Tracking recovery replayed the interrupted arc.");
                    // Renderer availability can switch between generic and
                    // fitted sockets without an actual release.
                    MotionControlVisuals.FittedStick = MotionControlVisuals.FittedThrottle = MotionControlVisuals.HasFittedCollective = false;
                    moving.Pose(sample, socket, stick, collective);
                    check(moving.IsTransitioning && Vector3.Distance(moving.Root.position, wrist) < .00001f,
                        "Changing the socket model snapped the wrist.");
                    MotionControlVisuals.FittedStick = MotionControlVisuals.FittedThrottle = MotionControlVisuals.HasFittedCollective = true;
                    Time.unscaledDeltaTime = float.NaN;
                    moving.Pose(sample, null, false, false);
                    check(!moving.IsTransitioning && Vector3.Distance(moving.Root.position, sample.Position + settings.FreeHandOffset(left)) < .00001f,
                        "Invalid frame duration retained the old socket.");
                }
            }
        }
        Time.unscaledTime = 0;
        Time.unscaledDeltaTime = 1f / 90;
    }
}
