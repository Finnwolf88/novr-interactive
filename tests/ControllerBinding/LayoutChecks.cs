using BepInEx.Configuration;
using NOVR.MotionControls;

internal static class LayoutChecks
{
    private const string Section = "VR Controller Bindings - Touch";
    internal static void Run(Action<bool, string> check, Func<string, ConfigFile> config)
    {
        var handedness = ModConfiguration.Instance.MotionControls.LeftHanded;
        TrackedControllers.Left = TrackedControllers.Right = ControllerHardwareProfile.Touch;
        check((int)ControllerActionId.MapCancel == 19, "New map shortcut leaves every previous action ID in place");
        foreach (var left in new[] { false, true })
        {
            handedness.Value = left;
            var file = config("touch-layout-" + left);
            var b = new ControllerBindings(file);
            check(b.TouchPreset == TouchLayout.Classic, "Fresh Touch uses Classic");
            b.PointerResponse.Value = 19f;
            b.CombatEnabled.Value = b.PointerEnabled.Value = false;
            foreach (var layout in new[] { TouchLayout.Classic, TouchLayout.Compact })
            {
                var compact = layout == TouchLayout.Compact;
                check(b.ApplyTouchPreset(layout) && b.TouchPreset == layout, "Confirmed Touch layout recognized");
                check(b.AllowPrimaryOrder == !compact && b.ConflictSummary.Length == 0, "Primary orders follow the preset");
                foreach (var action in ControllerBindingDefaults.Actions)
                {
                    var binding = b.Get(action);
                    check(!b.IsSuppressed(action) && b.GetConflicts(action, binding, left).Length == 0, "Preset is usable for " + action);
                }
                bool Matches(ControllerActionId id, ControllerButton button, bool physicalLeft)
                {
                    var assignment = b.Get(id);
                    return ControllerButtonNames.Resolve(assignment.Button, false) == button &&
                        ControllerBindings.ResolveLeft(assignment.Hand, left) == physicalLeft;
                }
                check(Matches(ControllerActionId.Map, compact ? ControllerButton.Primary : ControllerButton.Secondary, left) &&
                    Matches(ControllerActionId.MapCancel, ControllerButton.Secondary, compact ? left : !left) &&
                    Matches(ControllerActionId.WristMenu, ControllerButton.Menu, true),
                    "Opening, cancelling and View have independently mirrored controls");
                check(Matches(ControllerActionId.Guns, compact ? ControllerButton.None : ControllerButton.Trigger, left) &&
                    Matches(ControllerActionId.WeaponRelease, compact ? ControllerButton.None : ControllerButton.Primary, left) &&
                    Matches(ControllerActionId.FireSelected, compact ? ControllerButton.Trigger : ControllerButton.None, left),
                    "Classic split and Compact selected fire are mutually exclusive");
                check(Matches(ControllerActionId.Brake, ControllerButton.Trigger, !left) &&
                    Matches(ControllerActionId.Countermeasures, ControllerButton.Primary, !left) &&
                    Matches(ControllerActionId.NextCountermeasure, ControllerButton.StickClick, !left) &&
                    Matches(ControllerActionId.NextWeapon, ControllerButton.Secondary, !left) &&
                    Matches(ControllerActionId.SelectTarget, ControllerButton.StickClick, left) &&
                    Matches(ControllerActionId.UnlockTarget, ControllerButton.Secondary, left), "Both layouts keep flight and targeting roles");
                check(!b.CombatEnabled.Value && !b.PointerEnabled.Value && b.PointerResponse.Value == 19f, "Preset preserves non-binding settings");
            }
            file.Save();
            var reloaded = new ControllerBindings(new ConfigFile(file.ConfigFilePath, false) { SaveOnConfigSet = false });
            check(reloaded.TouchPreset == TouchLayout.Compact && !reloaded.AllowPrimaryOrder, "Compact survives reload");
            check(!b.ApplyTouchPreset(TouchLayout.Custom) && b.UndoEdit() && b.TouchPreset == TouchLayout.Classic &&
                !b.CanUndoEdit, "Invalid layout preserves the previous one-step undo");
            check(b.TryApplyEdit(ControllerActionId.MapCancel, new(ControllerButton.None, ControllerHandRole.Left), false) &&
                b.TouchPreset == TouchLayout.Custom && b.AllowPrimaryOrder, "Unassigning a shortcut makes the layout Custom");
            check(b.ApplyTouchPreset(TouchLayout.Compact) && b.UndoEdit() && b.TouchPreset == TouchLayout.Custom &&
                b.Get(ControllerActionId.MapCancel).Hand == ControllerHandRole.Left &&
                b.Get(ControllerActionId.MapCancel).Button == ControllerButton.None, "Preset undo restores explicit None and hand");
            b.Profile.Value = ControllerBindingProfile.Frame;
            check(!b.ApplyTouchPreset(TouchLayout.Compact) && b.Get(ControllerActionId.MapCancel).Button == ControllerButton.None &&
                b.Get(ControllerActionId.Guns).Button == ControllerButton.Trigger, "Applying a Touch preset never changes Frame");
        }

        handedness.Value = false;
        var old = config("touch-pre-map-cancel");
        old.Bind(Section, "Fire - stick hand", ControllerButton.Trigger);
        old.Bind(Section, "Touch Countermeasure Cycle Upgrade Applied", true);
        old.Save();
        var migratedFile = new ConfigFile(old.ConfigFilePath, false);
        var saved = new ControllerBindings(migratedFile);
        check(saved.Get(ControllerActionId.MapCancel).Button == ControllerButton.None && saved.TouchPreset == TouchLayout.Custom,
            "An existing untouched bank loaded from disk keeps the new shortcut unassigned");
        check(saved.ApplyTouchPreset(TouchLayout.Classic) && saved.TouchPreset == TouchLayout.Classic &&
            saved.Get(ControllerActionId.MapCancel).Button == ControllerButton.Secondary, "Existing users opt in by applying Classic");
        check(saved.UndoEdit() && migratedFile.SaveOnConfigSet, "Undoing adoption restores auto-save");
        var reopened = new ControllerBindings(new ConfigFile(old.ConfigFilePath, false) { SaveOnConfigSet = false });
        check(reopened.Get(ControllerActionId.MapCancel).Button == ControllerButton.None, "Unassigned shortcut stays unassigned after restart");
        var partial = config("touch-saved-custom");
        partial.Bind(Section, "Map - stick hand", ControllerButton.Primary);
        partial.Bind(Section, "Weapon Release - stick hand", ControllerButton.None);
        var custom = new ControllerBindings(partial);
        check(custom.Get(ControllerActionId.MapCancel).Button == ControllerButton.None && !custom.AllowPrimaryOrder &&
            custom.Get(ControllerActionId.WeaponRelease).Button == ControllerButton.None, "Partial custom bank, including explicit None, stays untouched");

        foreach (var id in new[] { ControllerActionId.MapCancel, ControllerActionId.Map, ControllerActionId.WristMenu })
        {
            var b = new ControllerBindings(config("map-primary-" + id));
            var role = ControllerHandRole.Throttle;
            check(b.TryApplyEdit(id, new(ControllerButton.Primary, role), true) && !b.AllowPrimaryOrder,
                "Primary shortcut disables orders with either pointer for " + id);
            check(b.UndoEdit() && b.AllowPrimaryOrder, "Undo restores primary orders");
            foreach (var button in new[] { ControllerButton.Trigger, ControllerButton.StickClick, ControllerButton.SecondaryOrStickClick })
                check(!b.TryApplyEdit(id, new(button, role), true), "Pointer and wheel retain reserved controls for " + id);
        }
        var unsafeFile = config("imported-trigger");
        unsafeFile.Bind(Section, "MapCancel Button", ControllerButton.Trigger);
        var imported = new ControllerBindings(unsafeFile);
        check(imported.IsSuppressed(ControllerActionId.MapCancel) && !imported.IsSuppressed(ControllerActionId.Brake) &&
            imported.Get(ControllerActionId.MapCancel).Button == ControllerButton.Trigger && imported.ConflictSummary.Length > 0,
            "Imported unsafe map gesture stays visible for repair without claiming the flight trigger");
        var explicitWheel = config("imported-wheel");
        explicitWheel.Bind(Section, "Map - stick hand", ControllerButton.StickClick);
        explicitWheel.Bind(Section, "Map Hand", ControllerHandRole.Left);
        explicitWheel.Save();
        var wheel = new ControllerBindings(new ConfigFile(explicitWheel.ConfigFilePath, false) { SaveOnConfigSet = false });
        check(wheel.IsSuppressed(ControllerActionId.Map) && wheel.Get(ControllerActionId.Map).Button == ControllerButton.StickClick &&
            wheel.Get(ControllerActionId.Map).Hand == ControllerHandRole.Left && !wheel.IsSuppressed(ControllerActionId.NextCountermeasure),
            "An explicit modern pair is retained for repair and cannot steal a wheel click");

        var mirrored = new ControllerBindings(config("switch-stick"));
        var map = mirrored.Get(ControllerActionId.Map);
        check(!mirrored.TryApplyEdit(ControllerActionId.MapCancel, map, false) &&
            !mirrored.TryApplyEdit(ControllerActionId.MapCancel, mirrored.Get(ControllerActionId.WristMenu), false),
            "Cancel cannot silently replace either map close or View");
        var capabilityVersion = mirrored.ChangeVersion;
        TrackedControllers.Samples[1] = new ControllerSample { Valid = true, UnavailableButtons = 1 << (int)ControllerButton.Secondary };
        check(mirrored.ChangeVersion != capabilityVersion && !mirrored.IsButtonAvailable(map, false) &&
            !mirrored.CanAssign(ControllerActionId.Map, false, ControllerButton.OutsideOrSecondary) &&
            mirrored.CanAssign(ControllerActionId.Map, true, ControllerButton.OutsideOrSecondary) &&
            !mirrored.TryApplyEdit(ControllerActionId.Gear, map, true) &&
            mirrored.IsSuppressed(ControllerActionId.Map) && mirrored.IsSuppressed(ControllerActionId.UnlockTarget) &&
            !mirrored.IsSuppressed(ControllerActionId.MapCancel) && mirrored.ConflictSummary.Contains("unavailable"),
            "A missing right-hand B path disables both resolved uses without changing left-hand Y or the save");
        TrackedControllers.Samples[1] = default;
        check(mirrored.IsButtonAvailable(map, false) && mirrored.ConflictSummary == "", "Restoring a path clears its warnings");
        check(mirrored.TryApplyEdit(ControllerActionId.Gear, new(ControllerButton.Primary, ControllerHandRole.Left), true) &&
            mirrored.ConflictSummary == "", "Physical left X can replace countermeasures while the stick is right");
        var before = mirrored.ChangeVersion;
        handedness.Value = true;
        check(mirrored.ChangeVersion != before && mirrored.IsSuppressed(ControllerActionId.Gear) &&
            mirrored.IsSuppressed(ControllerActionId.WeaponRelease) && !mirrored.IsSuppressed(ControllerActionId.Guns) &&
            mirrored.ConflictSummary.Contains("X") && mirrored.ConflictSummary.Contains("Landing gear") &&
            mirrored.ConflictSummary.Contains("weapon release"), "Mirroring suppresses exactly the newly overlapping actions");
        check(mirrored.Get(ControllerActionId.Gear).Button == ControllerButton.Primary, "Conflict suppression never rewrites the user's mapping");
        handedness.Value = false;
        check(!mirrored.IsSuppressed(ControllerActionId.Gear) && !mirrored.IsSuppressed(ControllerActionId.WeaponRelease) &&
            mirrored.ConflictSummary == "", "Restoring handedness removes the suppression");

        TrackedControllers.Left = TrackedControllers.Right = ControllerHardwareProfile.SteamFrame;
        var mixed = new ControllerBindings(config("physical-alias"));
        mixed.Profile.Value = ControllerBindingProfile.Frame;
        check(mixed.TryApplyEdit(ControllerActionId.Gear, new(ControllerButton.Secondary, ControllerHandRole.Stick), false) &&
            mixed.ConflictSummary == "", "Secondary and TopOrSecondary differ on Frame");
        before = mixed.ChangeVersion;
        TrackedControllers.Right = ControllerHardwareProfile.Touch;
        check(mixed.ChangeVersion != before && mixed.ButtonProfile(true) == ControllerBindingProfile.Frame &&
            mixed.ButtonProfile(false) == ControllerBindingProfile.Touch && mixed.IsSuppressed(ControllerActionId.NextWeapon) &&
            mixed.IsSuppressed(ControllerActionId.Gear) && !mixed.IsSuppressed(ControllerActionId.Map) &&
            mixed.GetConflicts(ControllerActionId.Gear, mixed.Get(ControllerActionId.Gear), false).SequenceEqual(new[] { ControllerActionId.NextWeapon }),
            "An alias collision on a mixed pair suppresses both live actions and leaves disjoint Map intact");
        TrackedControllers.Right = ControllerHardwareProfile.SteamFrame;
        check(mixed.ConflictSummary == "" && !mixed.IsSuppressed(ControllerActionId.Gear), "Reconnecting the original controller restores its mapping");
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++)
            foreach (var action in ControllerBindingDefaults.Actions)
                _ = mixed.IsSuppressed(action) || !mixed.AllowPrimaryOrder || mixed.ConflictSummary.Length != 0;
        check(GC.GetAllocatedBytesForCurrentThread() == allocated, "Steady-state suppression and order gates allocate nothing");
    }
}
