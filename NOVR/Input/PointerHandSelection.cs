namespace NOVR.MotionControls;

// Both triggers are sampled even while a drag or map order owns the pointer.
// An ignored press must never become a delayed click or handoff.
internal sealed class PointerHandSelection
{
    private readonly ControllerButtonGate _left = new(), _right = new();
    internal bool Left { get; private set; } // Retain the last chosen hand across menus.
    internal ControllerButtonGate Trigger => Left ? _left : _right;
    internal bool InputPressed { get; private set; }

    internal void Update(bool leftAvailable, float leftTrigger, bool rightAvailable, float rightTrigger,
        bool blockHandoff = false)
    {
        _left.Update(leftAvailable, leftTrigger);
        _right.Update(rightAvailable, rightTrigger);
        InputPressed = Trigger.Pressed;
        if (blockHandoff || Trigger.Held || Trigger.Released || !(Left ? _right : _left).Pressed)
            return;

        Left = !Left;
        InputPressed = true;
        // The first pull only aims the new laser. Require a release and a
        // fresh pull before dispatching any press, drag or click.
        Trigger.Reset();
    }

    internal void Reset()
    {
        _left.Reset();
        _right.Reset();
        InputPressed = false;
    }
}
