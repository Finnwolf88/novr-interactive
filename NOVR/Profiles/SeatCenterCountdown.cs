namespace NOVR.MotionControls;

// Keep Home and the native button on the same timer. A pause, a lost pose
// or a vertical gaze must never consume the time for looking straight ahead.
internal struct SeatCenterCountdown
{
    internal const float Duration = 2f;
    private float _finish;
    internal float Remaining { get; private set; }
    internal bool Waiting { get; private set; }

    internal void Start(float now)
    {
        _finish = now + Duration;
        Remaining = Duration;
        Waiting = false;
    }

    internal bool Tick(float now, bool ready)
    {
        if (!ready || Waiting) Start(now);
        Waiting = !ready;
        Remaining = _finish - now;
        return ready && Remaining <= 0f;
    }
}
