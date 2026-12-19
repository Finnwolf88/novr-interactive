using BepInEx.Configuration;
using System.Collections.Generic;
using System.Reflection;

namespace NOVR.MotionControls;

// The original config keys and stock migrations remain isolated in each bank.
// ControllerBindings resolves the active bank and explicit per-action hands.
internal sealed class ControllerBindingBank
{
    public readonly ConfigEntry<bool> PointerEnabled, CombatEnabled;
    public readonly ConfigEntry<ControllerButton> Fire, WeaponRelease, Countermeasures, NextWeapon, SelectTarget, NextCountermeasure, Map, WristMenu, ClearTargets, UnlockTarget, Brake;
    public readonly ConfigEntry<float> PointerResponse;
    public readonly ConfigEntry<bool> SelectTargetOnStick;
    // Before Bind(), loaded keys still live in BepInEx's orphaned table.
    // Look at the entire section so even a single saved custom key counts as
    // an existing layout. If that table changes, prefer keeping saves intact.
    internal static bool HasSavedValue(ConfigFile config, string section, string? name = null)
    {
        foreach (var key in config.Keys)
            if (key.Section == section && (name == null || key.Key == name))
                return true;
        var orphaned = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.NonPublic | BindingFlags.Instance);
        if (orphaned?.GetValue(config) is not IDictionary<ConfigDefinition, string> pending)
            return System.IO.File.Exists(config.ConfigFilePath);
        foreach (var key in pending.Keys)
            if (key.Section == section && (name == null || key.Key == name))
                return true;
        return false;
    }
    internal ControllerBindingBank(ConfigFile config, string section, bool touch)
    {
        PointerEnabled = config.Bind(section, "Controller Pointer", true, "Use either controller for menus and the map. The other trigger takes the pointer before it clicks. Mouse remains available when controllers are untracked.");
        CombatEnabled = config.Bind(section, "Combat Controls", true, "Enable weapon and targeting actions while flying and target cancellation on the full map.");
        PointerResponse = config.Bind(section, "Pointer Response", 24f, new ConfigDescription("Laser aim smoothing. 0 disables smoothing. Higher follows faster.", new AcceptableValueRange<float>(0f, 60f)));
        Fire = config.Bind(section, "Fire - stick hand", ControllerButton.Trigger, "GUNS ONLY. Hold while gripping the virtual stick. Guns remain available with a missile or bomb selected; native safety and readiness still apply.");
        WeaponRelease = config.Bind(section, "Weapon Release - stick hand", ControllerButton.Primary, "Release the selected non-gun weapon while gripping the stick. Unassigned in Compact. Touching the button only animates the thumb.");
        Countermeasures = config.Bind(section, "Countermeasures - throttle hand", ControllerButton.Primary, "Throttle action button: Frame D-pad down or Touch X. Hold while gripping to deploy selected countermeasures.");
        NextWeapon = config.Bind(section, "Next Weapon - stick hand", touch ? ControllerButton.Secondary : ControllerButton.TopOrSecondary, "Release while gripping the assigned handle to cycle weapons. Frame Y uses the stick; Touch Y uses the throttle by default.");
        // Keep the old key so existing custom button assignments survive the hand change.
        SelectTarget = config.Bind(section, "Select Target - throttle hand", ControllerButton.StickClick, "Target-select button. While gripping the assigned handle, tap to select under the head-directed designator; hold to select the group inside it, as in the game. Change its hand in View > Controller bindings.");
        NextCountermeasure = config.Bind(section, "Next Countermeasure - throttle hand", touch ? ControllerButton.StickClick : ControllerButton.Secondary, "Frame D-pad right or Touch throttle thumbstick click while holding its handle. Free-hand click keeps the option wheel.");
        Map = config.Bind(section, "Map - stick hand", ControllerButton.OutsideOrSecondary, "Open or close the tactical map, including recovery. Classic shares this button with flight Cancel while gripping. Compact uses the stick-hand primary with either grip state.");
        WristMenu = config.Bind(section, "Wrist Menu - throttle hand", ControllerButton.Menu, "Frame View, or the Touch left menu button. Opens the wrist panel in the cockpit, or the tactical recovery map outside it. F9 is a keyboard fallback.");
        ClearTargets = config.Bind(section, "Clear Targets - stick hand", ControllerButton.None, "Optional button of its own for clearing all targets. Holding the unselect button already does this, as does View > Flight actions. Frame Y cycles weapons.");
        UnlockTarget = config.Bind(section, "Unlock Last Target - stick hand", touch ? ControllerButton.Secondary : ControllerButton.OutsideOrNone, "While gripping the stick, tap to remove the latest target or hold to clear all. Map target cancel is configured separately.");
        var brakeDefault = ControllerButton.Trigger;
        // Do not give a new action a button already used by a custom setup.
        if (ThrottleBindingProfiles.SharesButton(brakeDefault, true, Countermeasures.Value, SelectTarget.Value, NextCountermeasure.Value, WristMenu.Value) ||
            ThrottleBindingProfiles.SharesButton(brakeDefault, false, Countermeasures.Value, SelectTarget.Value, NextCountermeasure.Value, WristMenu.Value))
            brakeDefault = ControllerButton.None;
        Brake = config.Bind(section, "Brake - throttle hand", brakeDefault,
            "Hold the assigned button while gripping its handle to use the game's wheel/air-brake input. Change bindings in View > Controller bindings.");
        // Only move the recognized stock VTOL layout automatically. Older throttle
        // presets, custom layouts and an explicitly saved hand choice are retained.
        var stockStickButtons = ((NextWeapon.Value == ControllerButton.Primary || NextWeapon.Value == ControllerButton.OutsideOrSecondary) &&
                ClearTargets.Value == ControllerButton.Top && UnlockTarget.Value == ControllerButton.SecondaryOrNone) ||
            (NextWeapon.Value == ControllerButton.TopOrSecondary && ClearTargets.Value == ControllerButton.None && UnlockTarget.Value == ControllerButton.OutsideOrNone);
        var stockVtol = Fire.Value == ControllerButton.Trigger && stockStickButtons &&
            Map.Value == ControllerButton.OutsideOrSecondary && WristMenu.Value == ControllerButton.Menu &&
            Brake.Value == ControllerButton.Trigger && Countermeasures.Value == ControllerButton.Primary &&
            SelectTarget.Value == ControllerButton.StickClick && NextCountermeasure.Value == ControllerButton.Secondary;
        SelectTargetOnStick = config.Bind(section, "Select Target On Stick Hand", touch || stockVtol,
            "VTOL-style target selection uses the stick hand (right by default), while gripping or latched. Disable to keep a custom throttle-hand selection binding.");
        var upgraded = config.Bind(section, "VTOL Style Upgrade Applied", false, "One-time upgrade of the previous stock button layout; custom layouts are preserved.");
        if (!upgraded.Value)
        {
            if (Fire.Value == ControllerButton.Trigger && ClearTargets.Value == ControllerButton.Top &&
                Map.Value == ControllerButton.OutsideOrSecondary && WristMenu.Value == ControllerButton.Menu &&
                UnlockTarget.Value == ControllerButton.SecondaryOrNone && NextWeapon.Value == ControllerButton.ShoulderOrPrimary &&
                ThrottleBindingProfiles.Identify(ThrottleButtons) == ThrottleBindingLayout.CountermeasureTrigger)
                ApplyVtolStyle();
            upgraded.Value = true;
        }
        var splitUpgrade = config.Bind(section, "Split Weapon Controls Upgrade Applied", false, "One-time move of the stock A weapon-cycle binding to B, freeing A for weapon release.");
        if (!splitUpgrade.Value)
        {
            if (stockVtol && NextWeapon.Value == ControllerButton.Primary)
                NextWeapon.Value = ControllerButton.OutsideOrSecondary;
            splitUpgrade.Value = true;
        }
        var targetUpgrade = config.Bind(section, "Frame Target Buttons Upgrade Applied", false,
            "One-time change of the stock Frame bindings: B unselects and Y cycles weapons. Custom layouts and Touch bindings are retained.");
        if (!targetUpgrade.Value)
        {
            if (stockVtol && NextWeapon.Value == ControllerButton.OutsideOrSecondary &&
                ClearTargets.Value == ControllerButton.Top && UnlockTarget.Value == ControllerButton.SecondaryOrNone)
            {
                NextWeapon.Value = ControllerButton.TopOrSecondary;
                UnlockTarget.Value = ControllerButton.OutsideOrNone;
                ClearTargets.Value = ControllerButton.None;
            }
            targetUpgrade.Value = true;
        }
    }

    internal ThrottleButtons ThrottleButtons => new(Brake.Value, Countermeasures.Value,
        SelectTargetOnStick.Value ? ControllerButton.None : SelectTarget.Value, NextCountermeasure.Value);
    internal void ApplyVtolStyle()
    {
        Fire.Value = ControllerButton.Trigger;
        WeaponRelease.Value = ControllerButton.Primary;
        NextWeapon.Value = ControllerButton.TopOrSecondary;
        UnlockTarget.Value = ControllerButton.OutsideOrNone;
        ClearTargets.Value = ControllerButton.None;
        ApplyThrottleLayout(ThrottleBindingLayout.VtolStyle);
    }

    internal float ReadFlight(ControllerSample hand, bool left, ControllerButton button) =>
        Read(hand, button);
    internal void ApplyThrottleLayout(ThrottleBindingLayout layout)
    {
        var preset = ThrottleBindingProfiles.Get(layout);
        Brake.Value = preset.Brake;
        Countermeasures.Value = preset.Countermeasures;
        SelectTargetOnStick.Value = layout == ThrottleBindingLayout.VtolStyle;
        SelectTarget.Value = SelectTargetOnStick.Value ? ControllerButton.StickClick : preset.Target;
        NextCountermeasure.Value = preset.NextCountermeasure;
        ControllerActions.Instance?.ResetButtons();
    }

    internal static float Read(ControllerSample hand, ControllerButton button)
    {
        var resolved = ControllerButtonNames.Resolve(button, hand.NativeFrame);
        if ((hand.UnavailableButtons & (1 << (int)resolved)) != 0)
            return float.NaN;
        return resolved switch
        {
            ControllerButton.Trigger => hand.Trigger,
            ControllerButton.Primary => hand.Primary ? 1 : 0,
            ControllerButton.Secondary => hand.Secondary ? 1 : 0,
            ControllerButton.Menu => hand.Menu ? 1 : 0,
            ControllerButton.Shoulder => hand.Shoulder ? 1 : 0,
            ControllerButton.Top => hand.Top ? 1 : 0,
            ControllerButton.Outside => hand.Outside ? 1 : 0,
            ControllerButton.StickClick => hand.StickClick ? 1 : 0,
            _ => 0
        };
    }
}
