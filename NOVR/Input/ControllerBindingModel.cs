using System;

namespace NOVR.MotionControls;

internal enum ControllerBindingProfile
{
    Auto, Frame, Touch
}
internal enum TouchLayout
{
    Classic, Compact, Custom
}
internal enum ControllerHandRole
{
    Stick, Throttle, Left, Right
}
internal enum ControllerActionId
{
    Guns, WeaponRelease, SelectTarget, UnlockTarget, ClearTargets, NextWeapon,
    Countermeasures, NextCountermeasure, Brake, Map, WristMenu,
    Gear, Radar, FlightAssist, HoverAssist,
    // Appended so saved config keys of the actions above never move.
    ChangeView, NavLights, FireSelected, ZoomView, MapCancel
}

internal readonly struct ControllerActionBinding
{
    internal readonly ControllerButton Button;
    internal readonly ControllerHandRole Hand;
    internal ControllerActionBinding(ControllerButton button, ControllerHandRole hand)
    {
        Button = button;
        Hand = hand;
    }
}

// Hardware-independent preset and collision rules, shared by the editor and
// runtime. These never change a saved profile just because a headset connects.
internal static class ControllerBindingDefaults
{
    internal static readonly ControllerActionId[] Actions = (ControllerActionId[])Enum.GetValues(typeof(ControllerActionId));
    private static readonly ControllerButton[] FrameButtons = { ControllerButton.None, ControllerButton.Trigger, ControllerButton.Primary,
        ControllerButton.Secondary, ControllerButton.Top, ControllerButton.Outside, ControllerButton.StickClick, ControllerButton.Shoulder, ControllerButton.Menu };
    private static readonly ControllerButton[] TouchLeftButtons = { ControllerButton.None, ControllerButton.Trigger, ControllerButton.Primary,
        ControllerButton.Secondary, ControllerButton.StickClick, ControllerButton.Menu };
    private static readonly ControllerButton[] TouchRightButtons = { ControllerButton.None, ControllerButton.Trigger, ControllerButton.Primary,
        ControllerButton.Secondary, ControllerButton.StickClick };

    internal static ControllerActionBinding Get(ControllerBindingProfile profile, ControllerActionId action) =>
        Get(profile, action, TouchLayout.Classic);
    internal static ControllerActionBinding Get(ControllerBindingProfile profile, ControllerActionId action, TouchLayout layout)
    {
        var touch = profile == ControllerBindingProfile.Touch;
        var compact = touch && layout == TouchLayout.Compact;
        return action switch
        {
            ControllerActionId.Guns => new(compact ? ControllerButton.None : ControllerButton.Trigger, ControllerHandRole.Stick),
            ControllerActionId.WeaponRelease => new(compact ? ControllerButton.None : ControllerButton.Primary, ControllerHandRole.Stick),
            ControllerActionId.SelectTarget => new(ControllerButton.StickClick, ControllerHandRole.Stick),
            ControllerActionId.UnlockTarget => new(touch ? ControllerButton.Secondary : ControllerButton.OutsideOrNone, ControllerHandRole.Stick),
            ControllerActionId.ClearTargets => new(ControllerButton.None, ControllerHandRole.Stick),
            ControllerActionId.NextWeapon => new(touch ? ControllerButton.Secondary : ControllerButton.TopOrSecondary,
                touch ? ControllerHandRole.Throttle : ControllerHandRole.Stick),
            ControllerActionId.Countermeasures => new(ControllerButton.Primary, ControllerHandRole.Throttle),
            ControllerActionId.NextCountermeasure => new(touch ? ControllerButton.StickClick : ControllerButton.Secondary, ControllerHandRole.Throttle),
            ControllerActionId.Brake => new(ControllerButton.Trigger, ControllerHandRole.Throttle),
            ControllerActionId.Map => new(compact ? ControllerButton.Primary : ControllerButton.OutsideOrSecondary, ControllerHandRole.Stick),
            ControllerActionId.MapCancel => new(touch ? ControllerButton.Secondary : ControllerButton.None,
                compact ? ControllerHandRole.Stick : ControllerHandRole.Throttle),
            ControllerActionId.WristMenu => new(ControllerButton.Menu, ControllerHandRole.Left),
            ControllerActionId.FireSelected => new(compact ? ControllerButton.Trigger : ControllerButton.None, ControllerHandRole.Stick),
            ControllerActionId.ZoomView => new(ControllerButton.None, ControllerHandRole.Stick),
            _ => new(ControllerButton.None, ControllerHandRole.Throttle)
        };
    }

    internal static bool ResolveLeft(ControllerHandRole role, bool leftHanded) => role switch
    {
        ControllerHandRole.Left => true,
        ControllerHandRole.Right => false,
        ControllerHandRole.Stick => leftHanded,
        _ => !leftHanded
    };
    // A map opener can also work with a held handle if that button has no
    // flight assignment. A flight assignment always owns it while gripped.
    [Flags]
    private enum Context { Held = 1, Free = 2, Map = 4 }
    private static Context Contexts(ControllerActionId action) => action switch
    {
        ControllerActionId.Map => Context.Free | Context.Map,
        ControllerActionId.MapCancel => Context.Map,
        ControllerActionId.WristMenu => Context.Held | Context.Free | Context.Map,
        ControllerActionId.ChangeView => Context.Held | Context.Free,
        _ => Context.Held
    };
    internal static bool RequiresGrip(ControllerActionId action) => Contexts(action) == Context.Held;
    internal static bool ShareContext(ControllerActionId first, ControllerActionId second) =>
        (Contexts(first) & Contexts(second)) != 0;
    internal static bool Conflict(ControllerActionId first, ControllerActionBinding a, ControllerActionId second,
        ControllerActionBinding b, bool leftHanded, bool frame)
    {
        var left = ResolveLeft(a.Hand, leftHanded);
        if (first == second || !ShareContext(first, second) || left != ResolveLeft(b.Hand, leftHanded) ||
            !ControllerButtonNames.SamePhysicalButton(a.Button, b.Button, frame))
            return false;
        // An invalid imported shortcut cannot take the valid owner's button
        // or get cleared as a side effect of editing that owner.
        var profile = frame ? ControllerBindingProfile.Frame : ControllerBindingProfile.Touch;
        return IsBindingAvailable(profile, left, first, a.Button) && IsBindingAvailable(profile, left, second, b.Button);
    }

    internal static ControllerButton[] AvailableButtons(ControllerBindingProfile profile, bool left) =>
        (ControllerButton[])(profile == ControllerBindingProfile.Frame ? FrameButtons : left ? TouchLeftButtons : TouchRightButtons).Clone();
    internal static bool IsButtonAvailable(ControllerBindingProfile profile, bool left, ControllerButton button)
    {
        var resolved = ControllerButtonNames.Resolve(button, profile == ControllerBindingProfile.Frame);
        var buttons = profile == ControllerBindingProfile.Frame ? FrameButtons : left ? TouchLeftButtons : TouchRightButtons;
        return (button == ControllerButton.None || resolved != ControllerButton.None) && Array.IndexOf(buttons, resolved) >= 0;
    }
    internal static bool IsBindingAvailable(ControllerBindingProfile profile, bool left, ControllerActionId action, ControllerButton button) =>
        IsButtonAvailable(profile, left, button) && (RequiresGrip(action) ||
            ControllerButtonNames.Resolve(button, profile == ControllerBindingProfile.Frame) is not (ControllerButton.Trigger or ControllerButton.StickClick));
    internal static bool UsesMapPrimary(ControllerActionId action, ControllerButton button, bool frame) =>
        (Contexts(action) & Context.Map) != 0 && ControllerButtonNames.Resolve(button, frame) == ControllerButton.Primary;
    internal static string ActionLabel(ControllerActionId action) => action switch
    {
        ControllerActionId.Guns => "Guns",
        ControllerActionId.WeaponRelease => "Missile / weapon release",
        ControllerActionId.SelectTarget => "Select target",
        ControllerActionId.UnlockTarget => "Unselect latest target",
        ControllerActionId.ClearTargets => "Clear all targets",
        ControllerActionId.NextWeapon => "Next weapon",
        ControllerActionId.Countermeasures => "Countermeasures",
        ControllerActionId.NextCountermeasure => "Next CM type",
        ControllerActionId.Brake => "Wheel / air brake",
        ControllerActionId.Map => "Map / respawn",
        ControllerActionId.MapCancel => "Map target cancel",
        ControllerActionId.WristMenu => "View menu",
        ControllerActionId.Gear => "Landing gear",
        ControllerActionId.Radar => "Radar",
        ControllerActionId.FlightAssist => "Flight assist",
        ControllerActionId.HoverAssist => "Hover assist",
        ControllerActionId.ChangeView => "Change view",
        ControllerActionId.NavLights => "Nav lights",
        ControllerActionId.FireSelected => "Fire selected weapon",
        ControllerActionId.ZoomView => "Zoom view",
        _ => action.ToString()
    };
    internal static string ContextLabel(ControllerActionId action) => action switch
    {
        ControllerActionId.Map => "Free hand, map or spectator view",
        ControllerActionId.MapCancel => "Full map only. Tap for the latest target or hold to clear all targets",
        ControllerActionId.WristMenu => "Either grip state",
        ControllerActionId.ChangeView => "Cockpit or outside view, either grip state",
        ControllerActionId.Guns or ControllerActionId.WeaponRelease or ControllerActionId.FireSelected or
            ControllerActionId.Countermeasures or ControllerActionId.Brake or ControllerActionId.ZoomView => "Hold while gripping the assigned handle",
        // The game's own tap and hold, with its click and press delay settings.
        ControllerActionId.SelectTarget => "Tap, or hold for the group in the cue, while gripping",
        ControllerActionId.UnlockTarget => "Tap, or hold to clear all targets, while gripping",
        _ => "Release while gripping the assigned handle"
    };
}
