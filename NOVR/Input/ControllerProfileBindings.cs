using System.Collections.Generic;
using BepInEx.Configuration;

namespace NOVR.MotionControls;

public sealed class ControllerBindings
{
    internal readonly ConfigEntry<ControllerBindingProfile> Profile;
    private readonly Bank _frame, _touch;
    private ControllerBindingProfile _lastEffective;
    private ControllerHardwareProfile _leftDevice, _rightDevice;
    private int _leftMissing, _rightMissing;
    private bool _stickLeft;
    private int _changeVersion;
    private int _checkedVersion = -1;
    private readonly bool[] _suppressed = new bool[ControllerBindingDefaults.Actions.Length];
    private string _conflictSummary = "";
    private bool _allowPrimaryOrder;
    private TouchLayout _touchPreset;
    private Bank Active => EffectiveProfile == ControllerBindingProfile.Touch ? _touch : _frame;
    private ControllerBindingBank Values => Active.Values;
    public ConfigEntry<bool> PointerEnabled => Values.PointerEnabled;
    public ConfigEntry<bool> CombatEnabled => Values.CombatEnabled;
    public ConfigEntry<float> PointerResponse => Values.PointerResponse;
    public ConfigEntry<bool> SelectTargetOnStick => Values.SelectTargetOnStick;
    public ConfigEntry<ControllerButton> Fire => Values.Fire;
    public ConfigEntry<ControllerButton> WeaponRelease => Values.WeaponRelease;
    public ConfigEntry<ControllerButton> Countermeasures => Values.Countermeasures;
    public ConfigEntry<ControllerButton> NextWeapon => Values.NextWeapon;
    public ConfigEntry<ControllerButton> SelectTarget => Values.SelectTarget;
    public ConfigEntry<ControllerButton> NextCountermeasure => Values.NextCountermeasure;
    public ConfigEntry<ControllerButton> Map => Values.Map;
    public ConfigEntry<ControllerButton> WristMenu => Values.WristMenu;
    public ConfigEntry<ControllerButton> ClearTargets => Values.ClearTargets;
    public ConfigEntry<ControllerButton> UnlockTarget => Values.UnlockTarget;
    public ConfigEntry<ControllerButton> Brake => Values.Brake;

    public ControllerBindings(ConfigFile config)
    {
        Profile = config.Bind("VR Controller Bindings", "Controller Profile", ControllerBindingProfile.Auto,
            "Auto uses the detected controller family. Frame and Touch keep independent saved bindings; switching profiles never overwrites either layout.");
        Profile.SettingChanged += (_, _) => Changed();
        _frame = new Bank(config, ControllerBindingProfile.Frame, Changed);
        _touch = new Bank(config, ControllerBindingProfile.Touch, Changed);
    }
    private void Changed()
    {
        unchecked
        {
            _changeVersion++;
        }
    }
    internal ControllerBindingProfile EffectiveProfile
    {
        get
        {
            var effective = Profile.Value;
            var left = TrackedControllers.Profile(true);
            var right = TrackedControllers.Profile(false);
            if (effective == ControllerBindingProfile.Auto)
            {
                effective = left == ControllerHardwareProfile.SteamFrame || right == ControllerHardwareProfile.SteamFrame ? ControllerBindingProfile.Frame :
                    left == ControllerHardwareProfile.Touch || right == ControllerHardwareProfile.Touch || left == ControllerHardwareProfile.Other || right == ControllerHardwareProfile.Other
                        ? ControllerBindingProfile.Touch : _lastEffective == ControllerBindingProfile.Touch ? ControllerBindingProfile.Touch : ControllerBindingProfile.Frame;
            }
            if (_lastEffective != effective || _leftDevice != left || _rightDevice != right)
            {
                _lastEffective = effective;
                _leftDevice = left;
                _rightDevice = right;
                Changed();
            }
            return effective;
        }
    }
    internal int ChangeVersion
    {
        get
        {
            _ = EffectiveProfile;
            var leftHanded = ModConfiguration.Instance.MotionControls.LeftHanded.Value;
            var leftMissing = TrackedControllers.UnavailableButtons(true);
            var rightMissing = TrackedControllers.UnavailableButtons(false);
            if (_stickLeft != leftHanded || _leftMissing != leftMissing || _rightMissing != rightMissing)
            {
                _stickLeft = leftHanded;
                _leftMissing = leftMissing;
                _rightMissing = rightMissing;
                Changed();
            }
            return _changeVersion;
        }
    }
    internal TouchLayout TouchPreset { get { CheckBindings(); return _touchPreset; } }
    internal string ConflictSummary { get { CheckBindings(); return _conflictSummary; } }
    internal bool AllowPrimaryOrder { get { CheckBindings(); return _allowPrimaryOrder; } }
    internal bool IsSuppressed(ControllerActionId action)
    {
        CheckBindings();
        return _suppressed[(int)action];
    }
    // Keep the saved assignments visible to the editor even when the live
    // hardware or handedness makes them collide. Only dispatch is suppressed.
    private void CheckBindings()
    {
        var revision = ChangeVersion;
        if (revision == _checkedVersion)
            return;
        var bank = _lastEffective == ControllerBindingProfile.Touch ? _touch : _frame;
        _touchPreset = _touch.TouchPreset;
        _allowPrimaryOrder = bank != _touch || _touchPreset != TouchLayout.Compact;
        _conflictSummary = "";
        System.Array.Clear(_suppressed, 0, _suppressed.Length);
        var actions = ControllerBindingDefaults.Actions;
        for (var i = 0; i < actions.Length; i++)
        {
            var action = actions[i];
            var binding = bank.Get(action);
            if (binding.Button == ControllerButton.None)
                continue;
            var left = ResolveLeft(binding.Hand, _stickLeft);
            var profile = PhysicalProfile(left);
            var frame = profile == ControllerBindingProfile.Frame;
            if (ControllerBindingDefaults.UsesMapPrimary(action, binding.Button, frame))
                _allowPrimaryOrder = false;
            if (!IsBindingAvailable(profile, left, action, binding.Button) ||
                Missing(left ? _leftMissing : _rightMissing, binding.Button, profile))
            {
                _suppressed[i] = true;
                Report(ActionLabel(action) + " unavailable on " + (left ? "left" : "right"));
                continue;
            }
            for (var j = 0; j < i; j++)
            {
                var other = actions[j];
                var previous = bank.Get(other);
                if (!ControllerBindingDefaults.Conflict(action, binding, other, previous, _stickLeft, frame))
                    continue;
                _suppressed[i] = _suppressed[j] = true;
                Report((left ? "L " : "R ") + ControllerButtonNames.Describe(binding.Button, left, frame) +
                    " · " + ActionLabel(other) + " / " + ActionLabel(action));
            }
        }
        _checkedVersion = revision;
    }
    private void Report(string conflict) => _conflictSummary += (_conflictSummary.Length > 0 ? "\n" : "") + conflict;
    internal ControllerActionBinding Get(ControllerActionId action) => Active.Get(action);
    internal void Set(ControllerActionId action, ControllerActionBinding binding)
    {
        var left = ResolveLeft(binding.Hand, ModConfiguration.Instance.MotionControls.LeftHanded.Value);
        if (!CanAssign(action, left, binding.Button))
            return;
        Active.Set(action, binding);
        if (action == ControllerActionId.SelectTarget && (binding.Hand == ControllerHandRole.Stick || binding.Hand == ControllerHandRole.Throttle))
            Values.SelectTargetOnStick.Value = binding.Hand == ControllerHandRole.Stick;
    }
    internal bool CanUndoEdit => Active.CanUndo;
    internal string UndoEditLabel => Active.CanUndo ? Active.EditLabel : "";

    // A replacement is one user edit, including every assignment it displaces.
    // Validate first so a rejected input cannot leave unrelated actions cleared.
    internal bool TryApplyEdit(ControllerActionId action, ControllerActionBinding binding, bool replaceConflicts)
    {
        var leftHanded = ModConfiguration.Instance.MotionControls.LeftHanded.Value;
        var left = ResolveLeft(binding.Hand, leftHanded);
        if (!CanAssign(action, left, binding.Button))
            return false;
        var conflicts = GetConflicts(action, binding, leftHanded);
        if (conflicts.Length > 0 && !replaceConflicts)
            return false;
        var bank = Active;
        var next = bank.Capture();
        foreach (var other in conflicts)
            next.Unassign(other);
        next.Set(action, binding);
        bank.Commit(next, ActionLabel(action));
        return true;
    }

    internal bool UndoEdit() => Active.Undo();
    internal void ResetProfile() => Active.Reset(TouchLayout.Classic, "Restore defaults");
    internal bool ApplyTouchPreset(TouchLayout layout)
    {
        if (EffectiveProfile != ControllerBindingProfile.Touch || layout is not (TouchLayout.Classic or TouchLayout.Compact))
            return false;
        _touch.Reset(layout, "Touch " + layout);
        return true;
    }
    internal static bool ResolveLeft(ControllerHandRole role, bool leftHanded) => ControllerBindingDefaults.ResolveLeft(role, leftHanded);
    internal static string ActionLabel(ControllerActionId action) => ControllerBindingDefaults.ActionLabel(action);
    internal static string ContextLabel(ControllerActionId action) => ControllerBindingDefaults.ContextLabel(action);
    internal static bool RequiresGrip(ControllerActionId action) => ControllerBindingDefaults.RequiresGrip(action);
    internal static ControllerButton[] AvailableButtons(ControllerBindingProfile profile, bool left) => ControllerBindingDefaults.AvailableButtons(profile, left);
    internal static bool IsButtonAvailable(ControllerBindingProfile profile, bool left, ControllerButton button) => ControllerBindingDefaults.IsButtonAvailable(profile, left, button);
    internal static bool IsBindingAvailable(ControllerBindingProfile profile, bool left, ControllerActionId action, ControllerButton button) =>
        ControllerBindingDefaults.IsBindingAvailable(profile, left, action, button);
    // A forced bank controls storage, not which buttons exist on each device.
    // Disconnected hands can still be edited using the chosen bank's layout.
    internal ControllerBindingProfile ButtonProfile(bool left)
    {
        _ = EffectiveProfile;
        return PhysicalProfile(left);
    }
    private ControllerBindingProfile PhysicalProfile(bool left) => (left ? _leftDevice : _rightDevice) switch
    {
        ControllerHardwareProfile.SteamFrame => ControllerBindingProfile.Frame,
        ControllerHardwareProfile.Touch or ControllerHardwareProfile.Other => ControllerBindingProfile.Touch,
        _ => _lastEffective
    };
    internal bool IsButtonAvailable(ControllerActionBinding binding, bool leftHanded)
    {
        var left = ResolveLeft(binding.Hand, leftHanded);
        var profile = ButtonProfile(left);
        return IsButtonAvailable(profile, left, binding.Button) &&
            !Missing(TrackedControllers.UnavailableButtons(left), binding.Button, profile);
    }
    internal bool CanAssign(ControllerActionId action, bool left, ControllerButton button)
    {
        var profile = ButtonProfile(left);
        return IsBindingAvailable(profile, left, action, button) &&
            !Missing(TrackedControllers.UnavailableButtons(left), button, profile);
    }
    private static bool Missing(int mask, ControllerButton button, ControllerBindingProfile profile) =>
        button != ControllerButton.None && (mask & (1 << (int)ControllerButtonNames.Resolve(button, profile == ControllerBindingProfile.Frame))) != 0;
    internal ControllerActionId[] GetConflicts(ControllerActionId action, ControllerActionBinding proposed, bool leftHanded)
    {
        var result = new List<ControllerActionId>();
        var frame = ButtonProfile(ResolveLeft(proposed.Hand, leftHanded)) == ControllerBindingProfile.Frame;
        foreach (var other in ControllerBindingDefaults.Actions)
            if (ControllerBindingDefaults.Conflict(action, proposed, other, Get(other), leftHanded, frame))
                result.Add(other);
        return result.ToArray();
    }
    internal ThrottleButtons ThrottleButtons => new(Brake.Value, Countermeasures.Value,
        Get(ControllerActionId.SelectTarget).Hand == ControllerHandRole.Stick ? ControllerButton.None : SelectTarget.Value, NextCountermeasure.Value);
    internal void ApplyVtolStyle() => ResetProfile();
    internal bool ApplyThrottleLayout(ThrottleBindingLayout layout, bool replaceConflicts = false)
    {
        if (layout == ThrottleBindingLayout.Custom)
            return false;
        var preset = ThrottleBindingProfiles.Get(layout);
        var leftHanded = ModConfiguration.Instance.MotionControls.LeftHanded.Value;
        var updates = new (ControllerActionId action, ControllerActionBinding binding)[]
        {
            (ControllerActionId.Brake, new(preset.Brake, ControllerHandRole.Throttle)),
            (ControllerActionId.Countermeasures, new(preset.Countermeasures, ControllerHandRole.Throttle)),
            (ControllerActionId.SelectTarget, new(layout == ThrottleBindingLayout.VtolStyle ? ControllerButton.StickClick : preset.Target,
                layout == ThrottleBindingLayout.VtolStyle ? ControllerHandRole.Stick : ControllerHandRole.Throttle)),
            (ControllerActionId.NextCountermeasure, new(preset.NextCountermeasure, ControllerHandRole.Throttle))
        };
        var bank = Active;
        var next = bank.Capture();
        foreach (var (action, binding) in updates)
            next.Set(action, binding);
        // Compare the final layout, not a partially applied preset. A swap
        // between two updated controls must not displace either assignment.
        foreach (var (action, binding) in updates)
        {
            var left = ResolveLeft(binding.Hand, leftHanded);
            var profile = ButtonProfile(left);
            if (!CanAssign(action, left, binding.Button))
                return false;
            foreach (var other in ControllerBindingDefaults.Actions)
            {
                if (!ControllerBindingDefaults.Conflict(action, binding, other, next.Bindings[other], leftHanded, profile == ControllerBindingProfile.Frame))
                    continue;
                if (!replaceConflicts || other is ControllerActionId.Brake or ControllerActionId.Countermeasures or
                    ControllerActionId.SelectTarget or ControllerActionId.NextCountermeasure)
                    return false;
                next.Unassign(other);
            }
        }
        bank.Commit(next, "Throttle layout");
        ControllerActions.Instance?.ResetButtons();
        return true;
    }
    internal float ReadFlight(ControllerSample hand, bool left, ControllerButton button) => Read(hand, button);
    internal static float Read(ControllerSample hand, ControllerButton button) => ControllerBindingBank.Read(hand, button);

    private sealed class Slot
    {
        internal readonly ConfigEntry<ControllerButton> Button;
        internal readonly ConfigEntry<ControllerHandRole> Hand;
        internal Slot(ConfigEntry<ControllerButton> button, ConfigEntry<ControllerHandRole> hand)
        {
            Button = button;
            Hand = hand;
        }
    }
    private sealed class Bank
    {
        internal readonly ControllerBindingBank Values;
        private readonly ConfigFile _config;
        private readonly ControllerBindingProfile _profile;
        private readonly Dictionary<ControllerActionId, Slot> _slots = new();
        private Snapshot? _beforeEdit, _afterEdit;
        internal string EditLabel { get; private set; } = "";
        internal sealed class Snapshot
        {
            internal readonly Dictionary<ControllerActionId, ControllerActionBinding> Bindings = new();
            internal bool SelectOnStick;
            internal void Set(ControllerActionId action, ControllerActionBinding binding)
            {
                Bindings[action] = binding;
                if (action == ControllerActionId.SelectTarget && binding.Hand is ControllerHandRole.Stick or ControllerHandRole.Throttle)
                    SelectOnStick = binding.Hand == ControllerHandRole.Stick;
            }
            internal void Unassign(ControllerActionId action) => Bindings[action] = new(ControllerButton.None, Bindings[action].Hand);
        }
        internal Bank(ConfigFile config, ControllerBindingProfile profile, System.Action changed)
        {
            _config = config;
            _profile = profile;
            var section = profile == ControllerBindingProfile.Touch ? "VR Controller Bindings - Touch" : "VR Controller Bindings";
            var existingTouch = profile == ControllerBindingProfile.Touch && ControllerBindingBank.HasSavedValue(config, section);
            Values = new ControllerBindingBank(config, section, profile == ControllerBindingProfile.Touch);
            void Watch<T>(ConfigEntry<T> entry) => entry.SettingChanged += (_, _) => changed();
            Watch(Values.PointerEnabled);
            Watch(Values.CombatEnabled);
            Watch(Values.PointerResponse);
            Watch(Values.SelectTargetOnStick);
            foreach (var action in ControllerBindingDefaults.Actions)
            {
                var preset = ControllerBindingDefaults.Get(profile, action);
                // The new shortcut is opt-in for anyone who already has a
                // Touch bank. Bind still restores any explicit saved value.
                if (existingTouch && action == ControllerActionId.MapCancel)
                    preset = new(ControllerButton.None, preset.Hand);
                var button = action switch
                {
                    ControllerActionId.Guns => Values.Fire,
                    ControllerActionId.WeaponRelease => Values.WeaponRelease,
                    ControllerActionId.SelectTarget => Values.SelectTarget,
                    ControllerActionId.UnlockTarget => Values.UnlockTarget,
                    ControllerActionId.ClearTargets => Values.ClearTargets,
                    ControllerActionId.NextWeapon => Values.NextWeapon,
                    ControllerActionId.Countermeasures => Values.Countermeasures,
                    ControllerActionId.NextCountermeasure => Values.NextCountermeasure,
                    ControllerActionId.Brake => Values.Brake,
                    ControllerActionId.Map => Values.Map,
                    ControllerActionId.WristMenu => Values.WristMenu,
                    _ => config.Bind(section, action + " Button", preset.Button, ActionLabel(action) + ". " + ContextLabel(action) + ".")
                };
                var role = preset.Hand;
                if (action == ControllerActionId.SelectTarget)
                    role = Values.SelectTargetOnStick.Value ? ControllerHandRole.Stick : ControllerHandRole.Throttle;
                // Custom old wrist bindings followed the throttle. Stock View
                // stays on physical left when the flight handles are mirrored.
                if (profile == ControllerBindingProfile.Frame && action == ControllerActionId.WristMenu && button.Value != ControllerButton.Menu)
                    role = ControllerHandRole.Throttle;
                // Only the old single-key layout needs the wheel migration.
                // Keep explicit modern hand/button pairs available for repair.
                var legacyClick = (action == ControllerActionId.Map || action == ControllerActionId.WristMenu) &&
                    button.Value == ControllerButton.StickClick && !ControllerBindingBank.HasSavedValue(config, section, action + " Hand");
                var hand = config.Bind(section, action + " Hand", role,
                    "Hand for " + ActionLabel(action) + ". Stick/throttle follow cockpit handedness; Left/Right remain physical.");
                if (legacyClick)
                {
                    button.Value = preset.Button;
                    hand.Value = preset.Hand;
                }
                _slots.Add(action, new Slot(button, hand));
                Watch(button);
                Watch(hand);
            }
            if (profile == ControllerBindingProfile.Touch)
            {
                var upgrade = config.Bind(section, "Touch Countermeasure Cycle Upgrade Applied", false,
                    "One-time update of the unchanged Touch preset to held-throttle thumbstick countermeasure cycling. Custom layouts are retained.");
                if (!upgrade.Value)
                {
                    var oldDefault = Values.SelectTargetOnStick.Value;
                    foreach (var action in ControllerBindingDefaults.Actions)
                    {
                        var expected = ControllerBindingDefaults.Get(profile, action);
                        if (action == ControllerActionId.NextCountermeasure || action == ControllerActionId.MapCancel)
                            expected = new(ControllerButton.None, ControllerHandRole.Throttle);
                        var actual = Get(action);
                        oldDefault &= actual.Button == expected.Button && actual.Hand == expected.Hand;
                    }
                    // A pre-revision explicit None in an otherwise untouched
                    // preset is indistinguishable from its old default. Once
                    // revised, later unassigned/custom choices stay untouched.
                    if (oldDefault)
                        Set(ControllerActionId.NextCountermeasure, ControllerBindingDefaults.Get(profile, ControllerActionId.NextCountermeasure));
                    upgrade.Value = true;
                }
            }
        }
        internal ControllerActionBinding Get(ControllerActionId action) => new(_slots[action].Button.Value, _slots[action].Hand.Value);
        internal TouchLayout TouchPreset => MatchesTouch(TouchLayout.Classic) ? TouchLayout.Classic :
            MatchesTouch(TouchLayout.Compact) ? TouchLayout.Compact : TouchLayout.Custom;
        private bool MatchesTouch(TouchLayout layout)
        {
            foreach (var action in ControllerBindingDefaults.Actions)
            {
                var current = Get(action);
                var preset = ControllerBindingDefaults.Get(_profile, action, layout);
                if (current.Button != preset.Button || current.Hand != preset.Hand)
                    return false;
            }
            return true;
        }
        internal void Set(ControllerActionId action, ControllerActionBinding binding)
        {
            _slots[action].Button.Value = binding.Button;
            _slots[action].Hand.Value = binding.Hand;
        }
        internal Snapshot Capture()
        {
            var snapshot = new Snapshot { SelectOnStick = Values.SelectTargetOnStick.Value };
            foreach (var action in ControllerBindingDefaults.Actions)
                snapshot.Bindings.Add(action, Get(action));
            return snapshot;
        }
        private bool Matches(Snapshot snapshot)
        {
            if (snapshot.SelectOnStick != Values.SelectTargetOnStick.Value)
                return false;
            foreach (var action in ControllerBindingDefaults.Actions)
            {
                var current = Get(action);
                var expected = snapshot.Bindings[action];
                if (current.Button != expected.Button || current.Hand != expected.Hand)
                    return false;
            }
            return true;
        }
        internal bool CanUndo => _beforeEdit != null && _afterEdit != null && Matches(_afterEdit);
        internal void Commit(Snapshot next, string label)
        {
            if (Matches(next))
                return; // Saving an unchanged row does not consume Undo.
            var before = Capture();
            Write(next, before);
            _beforeEdit = before;
            _afterEdit = next;
            EditLabel = label;
        }
        // BepInEx otherwise rewrites the entire file after each changed
        // button and hand. Publish one complete layout per edit or undo.
        private void Write(Snapshot next, Snapshot before)
        {
            var autoSave = _config.SaveOnConfigSet;
            _config.SaveOnConfigSet = false;
            try
            {
                Apply(next);
                if (autoSave)
                    _config.Save();
            }
            catch
            {
                Apply(before);
                throw;
            }
            finally { _config.SaveOnConfigSet = autoSave; }
        }
        private void Apply(Snapshot snapshot)
        {
            foreach (var action in ControllerBindingDefaults.Actions)
                Set(action, snapshot.Bindings[action]);
            Values.SelectTargetOnStick.Value = snapshot.SelectOnStick;
        }
        internal bool Undo()
        {
            // A config reload or another writer may have changed bindings since
            // the edit. Never replace that newer state with a stale snapshot.
            if (!CanUndo)
                return false;
            Write(_beforeEdit!, _afterEdit!);
            _beforeEdit = _afterEdit = null;
            EditLabel = "";
            return true;
        }
        internal void Reset(TouchLayout layout, string label)
        {
            var defaults = new Snapshot();
            foreach (var action in ControllerBindingDefaults.Actions)
                defaults.Set(action, ControllerBindingDefaults.Get(_profile, action, layout));
            Commit(defaults, label);
        }
    }
}
