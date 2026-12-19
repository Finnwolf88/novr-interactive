namespace NOVR.VrTogglers;

// A dashboard, an occluded sensor and an unfocused window can all leave
// tracking idle with a perfectly good display. Only recycle a stopped
// display or an explicitly lost OpenXR session. Respect an intentional exit.
internal sealed class VrSessionRecovery
{
    internal enum Action { None, Retry, WaitForPilot }
    private float _probeAfter;
    private float _firstStopped = -1f;
    private int _failures;
    private float _startedAt;
    internal void Started(float now)
    {
        _startedAt = now;
        _firstStopped = -1f;
        _probeAfter = now + 2f;
    }
    internal bool Due(float now) => now >= _probeAfter;
    internal Action Inspect(float now, bool running, int xrSessionState)
    {
        if (!Due(now)) return Action.None;
        _probeAfter = now + .5f;
        if (xrSessionState == 8) return Action.WaitForPilot;
        if (running && xrSessionState != 7)
        {
            _firstStopped = -1f;
            if (now - _startedAt > 30f) _failures = 0;
            return Action.None;
        }
        if (_firstStopped < 0f) _firstStopped = now;
        if (now - _firstStopped < 1.5f) return Action.None;
        return ++_failures > 2 ? Action.WaitForPilot : Action.Retry;
    }
}
