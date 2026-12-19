namespace NOVR.VrUi;

internal enum UiPointerOwner
{
    None,
    Mouse,
    Controller
}

// The desktop mouse is often available before the XR hands. A passive mouse
// fallback yields immediately when tracking starts. After movement alone,
// give the desktop user a short pause to aim, then show the hand ray again.
internal sealed class UiPointerOwnership
{
    private const float MouseAimSeconds = .6f;
    private float _mouseUntil;
    private bool _clicked;
    internal UiPointerOwner Owner { get; private set; }

    internal UiPointerOwner Update(bool mouseAvailable, bool mouseInput, bool mouseCapture,
        bool controllerAvailable, bool controllerInput, bool controllerCapture, float now)
    {
        if (Owner == UiPointerOwner.Controller && controllerAvailable && controllerCapture)
            return Owner;
        // Preserve deliberate desktop use across release. A rejected click
        // during controller capture cannot arm this latch.
        if (mouseAvailable && mouseCapture && (Owner == UiPointerOwner.Mouse || mouseInput))
        {
            _clicked = true;
            return Owner = UiPointerOwner.Mouse;
        }
        if (!mouseAvailable || controllerAvailable && controllerInput)
            Reset();
        else if (mouseInput)
            _mouseUntil = now + MouseAimSeconds;
        if (mouseAvailable && (!controllerAvailable || _clicked || now < _mouseUntil))
            return Owner = UiPointerOwner.Mouse;
        return Owner = controllerAvailable ? UiPointerOwner.Controller : UiPointerOwner.None;
    }

    internal void Reset()
    {
        _clicked = false;
        _mouseUntil = 0;
        Owner = UiPointerOwner.None;
    }
}
