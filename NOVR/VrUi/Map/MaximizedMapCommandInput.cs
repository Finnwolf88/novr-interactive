namespace NOVR.MotionControls;

// The map only polls its controls while maximized. A gap in polling or a
// change of laser hand starts a new gesture, even if a button is still down.
internal sealed class MaximizedMapCommandInput
{
    private readonly ControllerButtonGate _order = new(), _appendGrip = new();
    private bool _pointerLeft;
    private int _frame = -1, _version;

    public bool CommandPressed => _order.Pressed;
    public bool AppendHeld => _appendGrip.Held;
    internal bool ZoomReady { get; private set; }
    internal bool PanReady { get; private set; }

    // A map icon can be clicked before MapControls runs on the same frame.
    internal bool BeginFrame(int frame, bool pointerLeft, int version)
    {
        if (_frame == frame)
            return false;
        if (_frame != frame - 1 || _pointerLeft != pointerLeft || _version != version)
            Reset();
        _frame = frame;
        _version = version;
        _pointerLeft = pointerLeft;
        return true;
    }

    public void Update(bool overMap, bool overSelectableUi, bool pointerValid, float pointerGrip,
        bool pointerPrimary, bool otherValid, float otherGrip, bool allowPrimaryOrder = true, bool selecting = false)
    {
        var surface = overMap && !overSelectableUi && pointerValid;
        // Shift still works with a trigger click on an icon. An active click
        // or drag owns its release and must never also issue a move.
        _appendGrip.Update(surface && otherValid, otherGrip);
        // One gate for both aliases prevents a second command if the presses
        // overlap by a frame or arrive together.
        var command = allowPrimaryOrder && pointerPrimary ? 1f : pointerGrip;
        _order.Update(surface && !selecting, command);
    }

    internal void UpdateSticks(bool zoomAvailable, float zoomX, float zoomY, bool panAvailable, float panX, float panY)
    {
        ZoomReady = Ready(ZoomReady, zoomAvailable, zoomX, zoomY);
        PanReady = Ready(PanReady, panAvailable, panX, panY);
    }

    private static bool Ready(bool armed, bool available, float x, float y) =>
        available && FlightControlMath.IsFinite(x) && FlightControlMath.IsFinite(y) &&
        (armed || x * x + y * y <= .2f * .2f);

    public void Reset()
    {
        _order.Reset();
        _appendGrip.Reset();
        ZoomReady = PanReady = false;
        _frame = -1;
    }
}
