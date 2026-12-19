using Rewired;

namespace NOVR.MotionControls;

// 0.35 action edges consumed by the local pilot, combat HUD and cancel handler.
// The physical device is always queried. Only those three callers see the VR
// supplement, so a target tap cannot also click a dialog or a map icon.
internal static class LocalActionInput
{
    private static ControllerActions? For(Player player)
    {
        var actions = ControllerActions.Instance;
        return player == GameManager.playerInput && actions != null && actions.HasCurrentSample ? actions : null;
    }

    internal static bool Held(Player player, string name) =>
        player.GetButton(name) || For(player)?.Held(NativeControllerActionNames.Parse(name)) == true;

    internal static bool Down(Player player, string name)
    {
        if (player.GetButtonDown(name))
            return true;
        var input = For(player);
        if (input == null)
            return false;
        var action = NativeControllerActionNames.Parse(name);
        return action switch
        {
            NativeControllerAction.NextCountermeasure => input.Released(action) || input.Queued(action),
            NativeControllerAction.FlightAssist => input.Queued(action) || input.Queued(NativeControllerAction.AutoHover),
            NativeControllerAction.Gear or NativeControllerAction.Eject or NativeControllerAction.Radar or
                NativeControllerAction.NavLights or NativeControllerAction.ToggleEngine => input.Queued(action),
            _ => false
        };
    }

    internal static bool Up(Player player, string name)
    {
        if (player.GetButtonUp(name))
            return true;
        if (name == "Cancel" && player == GameManager.playerInput && ControllerActions.Instance?.TakeMapCancel(false) == true)
            return true;
        var input = For(player);
        if (input == null)
            return false;
        var action = NativeControllerActionNames.Parse(name);
        return action switch
        {
            NativeControllerAction.Select or NativeControllerAction.Cancel => input.Released(action),
            NativeControllerAction.NextWeapon => input.Released(action) || input.Queued(action),
            // PlayerControls resets its hold flag on Down. A synthetic tap has
            // both edges in the same update. A hover request gets only timed-down.
            NativeControllerAction.FlightAssist => input.Queued(action) && !input.Queued(NativeControllerAction.AutoHover),
            _ => false
        };
    }

    internal static bool TimedDown(Player player, string name, float delay)
    {
        var physical = player.GetButtonTimedPressDown(name, delay);
        // Consume the VR hold even if a physical button crosses its threshold
        // this frame. ExtraUiInput still receives just one native event.
        if (name == "Cancel" && player == GameManager.playerInput && ControllerActions.Instance?.TakeMapCancel(true, delay) == true)
            return true;
        if (physical)
            return true;
        var input = For(player);
        if (input == null)
            return false;
        var action = NativeControllerActionNames.Parse(name);
        return action == NativeControllerAction.FlightAssist
            ? input.Queued(NativeControllerAction.AutoHover)
            : input.HoldReached(action, delay);
    }

    internal static bool TimedUp(Player player, string name, float delay) =>
        player.GetButtonTimedPressUp(name, delay) ||
        (name == "Next Weapon" && For(player)?.LongWeaponRelease(delay) == true);
}
