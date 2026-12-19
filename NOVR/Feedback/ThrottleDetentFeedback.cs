using System;

namespace NOVR.MotionControls;

internal enum ThrottleCue { None, EndStop, Military }

// Observe the command without modifying it. Crossing the MIL shelf is one
// event, even if the lever rests on it before continuing into afterburner.
internal sealed class ThrottleDetentFeedback
{
    private const float Rearm = .03f, MinInterval = .12f;
    private bool _active, _idleArmed, _fullArmed;
    private float _mil, _lastTime, _next;
    private int _approach;

    internal ThrottleCue Update(bool held, float value, float mil, float now)
    {
        if (!held || !FlightControlMath.IsFinite(value) || !FlightControlMath.IsFinite(now))
        {
            Reset();
            return ThrottleCue.None;
        }
        if (!(mil > 0 && mil < 1))
            mil = 1;
        if (!_active || _mil != mil || now < _lastTime)
        {
            Reset();
            _active = true;
            _mil = mil;
            _next = now;
        }
        _lastTime = now;
        var stop = value <= 0 && _idleArmed || value >= 1 && _fullArmed;
        _idleArmed = value > Rearm || _idleArmed && value > 0;
        _fullArmed = value < 1 - Rearm || _fullArmed && value < 1;

        var crossed = _approach < 0 && value >= mil || _approach > 0 && value <= mil;
        if (crossed)
            _approach = 0;
        if (mil < 1 && Math.Abs(value - mil) >= Math.Min(Rearm, Math.Min(mil, 1 - mil) * .5f))
            _approach = value < mil ? -1 : 1;

        // Consume a suppressed crossing now. Never queue it behind a later
        // sample, and prefer the physical end stop on a full-travel jump.
        if ((!stop && !crossed) || now < _next)
            return ThrottleCue.None;
        _next = now + MinInterval;
        return stop ? ThrottleCue.EndStop : ThrottleCue.Military;
    }

    internal void Reset()
    {
        _active = _idleArmed = _fullArmed = false;
        _approach = 0;
    }
}
