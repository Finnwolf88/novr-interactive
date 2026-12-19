using UnityEngine;
using static NOVR.MotionControls.GloveBones;

namespace NOVR.MotionControls;

// A render-only response to controller pressure and capacitive contacts. Each
// hand owns its five channels. No hand state is sent back to the controller.
internal sealed class HandArticulation
{
    private struct Digit
    {
        internal float Amount;
        private float _velocity;

        internal void Move(float target, float frequency, float dt, bool reset)
        {
            if (reset)
            {
                Amount = target;
                _velocity = 0;
                return;
            }

            // Exact solution of a critically damped spring for one held input.
            // Preserve velocity across samples, including a mid-squeeze reversal.
            var displacement = Amount - target;
            var step = (_velocity + frequency * displacement) * dt;
            var decay = Mathf.Exp(-frequency * dt);
            Amount = Mathf.Clamp01(target + (displacement + step) * decay);
            _velocity = (_velocity - frequency * step) * decay;
        }
    }

    private Digit _thumb, _index, _middle, _ring, _little;

    internal static float Pressure(float value) => FlightControlMath.IsFinite(value) ? Mathf.Clamp01(value) : 0f;

    // A light analog pull approaches the actuator continuously. A capacitive
    // reading can seat the pad before travel begins, even at zero pressure.
    internal static float TriggerContact(float pressure, bool touched)
    {
        var reach = touched ? 1f : Mathf.Clamp01(pressure / .10f);
        return .85f * reach * reach * (3f - 2f * reach) + .15f * pressure;
    }

    internal void Sample(ControllerSample sample, bool thumbPressed, bool thumbTouch, float dt, bool reset)
    {
        var grip = Mathf.Max(Pressure(sample.Grip), sample.GripTouched ? .32f : 0f);
        var trigger = Mathf.Max(Pressure(sample.Trigger), sample.TriggerTouched ? .20f : 0f);
        var thumb = thumbPressed ? 1f : thumbTouch ? .65f : grip * .3f;

        // Continue observing the real hand behind a socket pose. Releasing
        // the handle can then blend directly to its current free-hand shape.
        reset |= !FlightControlMath.IsFinite(dt) || dt < 0f || dt > .1f;
        _thumb.Move(thumb, 43f, dt, reset);
        _index.Move(trigger, 64f, dt, reset);
        _middle.Move(grip, 40f, dt, reset);
        _ring.Move(grip, 48f, dt, reset);
        _little.Move(grip, 56f, dt, reset);
    }

    // A relaxed cascade from the index through the little finger. Intermediate
    // joints lead the curl, fingertips follow. Endpoints stay on the authored
    // fist, even when a controller reports digital rather than analog values.
    private static float Bend(float amount, float rest, float lead) =>
        Mathf.Lerp(rest, 1f, amount + lead * amount * (1f - amount));

    internal float Curl(int joint, bool pointing, bool held, float triggerPressure)
    {
        // A generic handle needs clearance for its shaft. Fitted grips and
        // pinches bypass this method and keep their own calibrated contacts.
        if (held)
        {
            if (IsThumbJoint(joint)) return .65f;
            if (joint >= IndexMetacarpal && joint <= IndexDistal) return Mathf.Lerp(.48f, .62f, triggerPressure);
            return joint >= MiddleMetacarpal && joint <= LittleDistal ? .5f : 0f;
        }
        if (pointing && joint >= IndexMetacarpal && joint <= IndexTip)
            return 0f; // straight through the tracked fingertip, including the palm joint
        var thumb = pointing ? .60f : _thumb.Amount;
        var middle = pointing ? .66f : _middle.Amount;
        var ring = pointing ? .72f : _ring.Amount;
        var little = pointing ? .78f : _little.Amount;
        return joint switch
        {
            ThumbMetacarpal => Bend(thumb, .13f, .24f),
            ThumbProximal => Bend(thumb, .10f, .04f),
            ThumbDistal => Bend(thumb, .07f, -.28f),
            IndexMetacarpal => _index.Amount,
            IndexProximal => Bend(_index.Amount, .04f, -.08f),
            IndexIntermediate => Bend(_index.Amount, .07f, .22f),
            IndexDistal => Bend(_index.Amount, .035f, -.32f),
            MiddleMetacarpal => middle,
            MiddleProximal => Bend(middle, .11f, -.08f),
            MiddleIntermediate => Bend(middle, .17f, .24f),
            MiddleDistal => Bend(middle, .09f, -.30f),
            RingMetacarpal => ring,
            RingProximal => Bend(ring, .16f, -.04f),
            RingIntermediate => Bend(ring, .22f, .24f),
            RingDistal => Bend(ring, .12f, -.28f),
            LittleMetacarpal => little,
            LittleProximal => Bend(little, .21f, .02f),
            LittleIntermediate => Bend(little, .28f, .25f),
            LittleDistal => Bend(little, .16f, -.26f),
            _ => 0f
        };
    }

    // The stick is a narrow vertical grip with an index trigger. A
    // throttle is broader and supports the fingers over its front edge.
    // Use the authored sockets in preference to these fallback shapes.
    internal static float HandleCurl(int joint, bool stick, bool collective, float trigger, float thumb)
    {
        var wrap = stick ? .58f : collective ? .54f : .46f;
        var press = Mathf.Clamp01(trigger);
        return joint switch
        {
            ThumbMetacarpal => .52f + .08f * thumb,
            ThumbProximal => .63f + .06f * thumb,
            ThumbDistal => .45f + .17f * thumb,
            IndexMetacarpal => .34f,
            IndexProximal => (stick ? .38f : .45f) + .12f * press,
            IndexIntermediate => .51f + .21f * press,
            IndexDistal => .36f + .18f * press,
            MiddleMetacarpal or RingMetacarpal or LittleMetacarpal => wrap - .14f,
            MiddleProximal or RingProximal or LittleProximal => wrap,
            MiddleIntermediate => wrap + .06f,
            RingIntermediate => wrap + .10f,
            LittleIntermediate => wrap + .13f,
            MiddleDistal => wrap - .14f,
            RingDistal => wrap - .09f,
            LittleDistal => wrap - .05f,
            _ => 0f
        };
    }

    // Minimum-jerk interpolation eases both velocity and acceleration to zero.
    internal static float Ease(float t) => Mathf.Clamp01(t * t * t * (10f + t * (6f * t - 15f)));

    // The palm approaches first. The last two fingers wrap the handle before
    // the index and thumb settle. Reverse that order when letting go.
    internal static float JointProgress(int joint, float progress, bool acquiring)
    {
        var delay = joint switch
        {
            >= ThumbMetacarpal and <= ThumbTip => .32f,
            >= IndexMetacarpal and <= IndexTip => .27f,
            >= MiddleMetacarpal and <= MiddleTip => .19f,
            >= RingMetacarpal and <= RingTip => .12f,
            >= LittleMetacarpal and <= LittleTip => .06f,
            _ => 0f
        };
        var t = Mathf.Clamp01((progress - (acquiring ? delay : 0f)) / (1f - delay));
        return Ease(t);
    }

    // Let a closed hand pass over the lip of the grip before wrapping.
    // Most of the clearance comes from straightening the two outer joints.
    internal static float Unwrap(int joint) => joint switch
    {
        IndexProximal or MiddleProximal or RingProximal or LittleProximal => .16f,
        IndexIntermediate or MiddleIntermediate or RingIntermediate or LittleIntermediate => .36f,
        IndexDistal or MiddleDistal or RingDistal or LittleDistal => .30f,
        _ => 0f
    };
}
