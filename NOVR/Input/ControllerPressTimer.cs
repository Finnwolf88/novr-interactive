using System;

namespace NOVR.MotionControls;

// Tap and hold for one button, answered with the thresholds the game supplies to
// the timed query. It follows a ControllerButtonGate: a press that the gate cancels
// (lost tracking, a menu, a released handle) ends without a tap.
internal sealed class ControllerPressTimer
{
    private float _pressedAt;
    private bool _heldAction;
    private float _heldFor = -1f, _previouslyHeldFor = -1f, _releasedAfter = -1f;

    // Once per frame, after the gate.
    internal void Update(ControllerButtonGate gate, float now)
    {
        if (gate.Pressed)
        {
            _pressedAt = now;
            _heldAction = false;
        }
        _previouslyHeldFor = _heldFor;
        _heldFor = gate.Held ? Elapsed(now) : -1f;
        _releasedAfter = gate.Released ? Elapsed(now) : -1f;
    }

    private float Elapsed(float now) => Math.Max(0f, now - _pressedAt);

    internal bool TapReleased => !_heldAction && _releasedAfter >= 0f;
    internal bool ReleasedAfter(float seconds) => _releasedAfter >= 0f && _releasedAfter >= seconds;

    internal bool HoldReached(float seconds)
    {
        var reached = _heldFor >= 0f && _heldFor >= seconds &&
            !(_previouslyHeldFor >= 0f && _previouslyHeldFor >= seconds);
        _heldAction |= reached;
        return reached;
    }

    internal void Reset()
    {
        _heldAction = false;
        _heldFor = _previouslyHeldFor = _releasedAfter = -1f;
    }
}
