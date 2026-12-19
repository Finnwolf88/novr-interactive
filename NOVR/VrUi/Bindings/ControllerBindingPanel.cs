using System;
using System.Collections.Generic;
using System.Linq;
using NOVR.MotionControls;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi;

// Both menu hosts use this exact editor, including conflict replacement and undo.
internal sealed partial class ControllerBindingPanel
{
    private GameObject? _bindingEditPage, _bindingConflictPage, _bindingResetPage;
    private readonly List<(ControllerButton value, Button button)> _bindingChoices = new();
    private ControllerActionId _editingAction;
    private ControllerActionBinding _pendingBinding;
    private ControllerBindingProfile _editingProfile;
    private int _editingVersion;
    private bool _editingStickLeft;
    private Text? _bindingSummary, _bindingConflictText, _bindingProfileInfo;
    private Text _bindingTitle = null!, _frameInfo = null!;
    private Button _classic = null!, _compact = null!, _frameReset = null!;
    private Button? _bindingSave, _bindingUndo;
    private static ControllerBindings Bindings => ModConfiguration.Instance.ControllerBindings;
    private static bool StickLeft => ModConfiguration.Instance.MotionControls.LeftHanded.Value;

    private void CreateBindingPages()
    {
        _bindingsPage = Page("CONTROLLER BINDINGS");
        GameObject? weapons = null, flight = null, system = null;
        _bindingTitle = Label(_bindingsPage.transform, "", new Vector2(0, 177), new Vector2(510, 44), 25);
        _classic = LayoutChoice(TouchLayout.Classic, "Separate guns", 0);
        _compact = LayoutChoice(TouchLayout.Compact, "Dedicated map", 1);
        _frameReset = AddButton("Restore defaults…", 0, 1, () =>
        {
            if (Bindings.EffectiveProfile != ControllerBindingProfile.Frame)
                return;
            CaptureEdit();
            ShowPage(_bindingResetPage!);
        }).transform.parent.GetComponent<Button>();
        _frameInfo = Label(_bindingsPage.transform, "Touch settings stay saved", new Vector2(132, 120), new Vector2(248, 46), 17);
        AddLiveButton(() => "Profile · " + Bindings.Profile.Value, 0, 2, () =>
        {
            Bindings.Profile.Value = (ControllerBindingProfile)(((int)Bindings.Profile.Value + 1) % 3);
            RefreshBindingEditor();
        });
        AddButton("Visual controller diagram", 1, 2, OpenDiagram);
        AddButton("Weapons & targets", 0, 3, () => ShowPage(weapons!));
        AddButton("Flight & defense", 1, 3, () => ShowPage(flight!));
        AddButton("Menu, map & view", 0, 4, () => ShowPage(system!));
        _bindingUndo = AddButton("Undo last change", 1, 4, () =>
        {
            if (Bindings.ChangeVersion == _homeVersion)
                Bindings.UndoEdit();
            RefreshBindingEditor();
        }).transform.parent.GetComponent<Button>();
        _bindingProfileInfo = Label(_bindingsPage.transform, "", new Vector2(0, -141), new Vector2(510, 116), 17);
        weapons = BindingGroup("WEAPONS & TARGETS", new[] { ControllerActionId.Guns, ControllerActionId.WeaponRelease,
            ControllerActionId.FireSelected, ControllerActionId.SelectTarget, ControllerActionId.UnlockTarget,
            ControllerActionId.NextWeapon, ControllerActionId.ClearTargets });
        flight = BindingGroup("FLIGHT & DEFENSE", new[] { ControllerActionId.Countermeasures, ControllerActionId.NextCountermeasure,
            ControllerActionId.Brake, ControllerActionId.Gear, ControllerActionId.Radar, ControllerActionId.FlightAssist,
            ControllerActionId.HoverAssist, ControllerActionId.NavLights });
        system = BindingGroup("MENU, MAP & VIEW", new[] { ControllerActionId.WristMenu, ControllerActionId.Map, ControllerActionId.MapCancel, ControllerActionId.ChangeView, ControllerActionId.ZoomView });

        _bindingEditPage = Page("EDIT BINDING");
        AddLiveButton(() => "Hand: " + RoleName(_pendingBinding.Hand), 0, 0, () =>
        {
            var hand = (ControllerHandRole)(((int)_pendingBinding.Hand + 1) % 4);
            _pendingBinding = new ControllerActionBinding(_pendingBinding.Button, hand);
            RefreshBindingEditor();
        });
        AddButton("Leave unassigned", 1, 0, () => { _pendingBinding = new ControllerActionBinding(ControllerButton.None, _pendingBinding.Hand); RefreshBindingEditor(); });
        var choices = new[] { ControllerButton.Trigger, ControllerButton.Primary, ControllerButton.Secondary,
            ControllerButton.StickClick, ControllerButton.Shoulder, ControllerButton.Menu, ControllerButton.Top, ControllerButton.Outside };
        for (var i = 0; i < choices.Length; i++)
        {
            var choice = choices[i];
            var text = AddButton("", i % 3, 1 + i / 3, () =>
            {
                _pendingBinding = new ControllerActionBinding(choice, _pendingBinding.Hand);
                RefreshBindingEditor();
            }, 3);
            text.fontSize = 17;
            _bindingChoices.Add((choice, text.transform.parent.GetComponent<Button>()));
            _liveLabels.Add((text, () =>
            {
                var left = ControllerBindings.ResolveLeft(_pendingBinding.Hand, StickLeft);
                var frame = Bindings.ButtonProfile(left) == ControllerBindingProfile.Frame;
                var selected = ControllerButtonNames.Resolve(_pendingBinding.Button, frame) == choice;
                return (selected ? "✓ " : "") + ControllerButtonNames.Describe(choice, left, frame);
            }
            ));
        }
        _bindingSummary = Label(_bindingEditPage.transform, "", new Vector2(0, -81), new Vector2(510, 110), 17);
        _bindingSave = AddButton("Save binding", 0, 6, SaveBinding).transform.parent.GetComponent<Button>();
        AddButton("Cancel", 1, 6, Back);

        _bindingConflictPage = Page("SHARED BUTTON");
        _bindingConflictText = Label(_bindingConflictPage.transform, "", new Vector2(0, 62), new Vector2(510, 266), 18);
        AddButton("Choose another", 0, 5, Back);
        AddButton("Replace assignments", 1, 5, () => ApplyBinding(true));
        _bindingResetPage = Page("RESTORE BINDINGS");
        var resetText = Label(_bindingResetPage.transform, "", new Vector2(0, 45), new Vector2(510, 230), 22);
        _liveLabels.Add((resetText, () => $"Restore the {ProfileName(_editingProfile)} default bindings?\n\nOnly this controller preset will change.\nUndo last change can restore your bindings\nduring this game session."));
        AddButton("Keep my bindings", 0, 5, Back);
        AddButton("Restore defaults", 1, 5, () =>
        {
            if (_bindingResetPage.activeSelf && EditCurrent && _editingProfile == ControllerBindingProfile.Frame)
                Bindings.ResetProfile();
            Back();
        });
        CreateLayoutReview();
        CreateDiagramPages();
    }

    private GameObject BindingGroup(string title, ControllerActionId[] actions)
    {
        var page = Page(title);
        for (var i = 0; i < actions.Length; i++)
        {
            var action = actions[i];
            var text = AddButton("", i % 2, i / 2, () =>
            {
                _editingAction = action;
                CaptureEdit();
                _pendingBinding = Bindings.Get(action);
                ShowPage(_bindingEditPage!);
                RefreshBindingEditor();
            });
            text.fontSize = 17;
            _liveLabels.Add((text, () => ControllerBindings.ActionLabel(action) + "\n" +
                (Bindings.IsSuppressed(action) ? "Blocked · " : "") + DescribeBinding(Bindings.Get(action))));
        }
        Label(page.transform, actions.Contains(ControllerActionId.MapCancel)
            ? "Tap Map target cancel to undo the latest target.\nHold to clear weapon targets on the full map.\nPoint to TGT to remove a specific target.\nView works with either grip state. F9 also opens it."
            : "Choose an action, then its hand and button.\nFlight actions need that hand's handle held.\nFree thumbstick click opens the native wheel.\nReassign a blocked action to resolve a conflict.",
            new Vector2(0, -143), new Vector2(510, 112), 17);
        return page;
    }

    private static string ProfileName(ControllerBindingProfile profile) => profile == ControllerBindingProfile.Frame ? "Steam Frame" : "Touch / Quest";
    private static string RoleName(ControllerHandRole role) => role switch
    {
        ControllerHandRole.Stick => "Stick",
        ControllerHandRole.Throttle => "Throttle",
        ControllerHandRole.Left => "Left",
        _ => "Right"
    };
    private static string DescribeBinding(ControllerActionBinding binding)
    {
        var left = ControllerBindings.ResolveLeft(binding.Hand, StickLeft);
        var profile = Bindings.ButtonProfile(left);
        var text = ControllerBindings.IsButtonAvailable(profile, left, binding.Button)
            ? ControllerDiagramModel.ShortButton(binding.Button, left, profile)
            : "Unavailable";
        return binding.Button == ControllerButton.None ? "Unassigned" : (left ? "L · " : "R · ") + text;
    }
    private void RefreshBindingEditor()
    {
        RefreshDiagram();
        if (_bindingsPage.activeSelf)
            RefreshLanding();
        var edit = _bindingEditPage?.activeSelf == true || _bindingConflictPage?.activeSelf == true;
        if (!edit && _bindingResetPage?.activeSelf != true && !_layoutPage.activeSelf)
            return;
        if (!EditCurrent)
        {
            Back();
            return;
        }
        if (!edit)
            return;
        var left = ControllerBindings.ResolveLeft(_pendingBinding.Hand, StickLeft);
        var allowed = Bindings.CanAssign(_editingAction, left, _pendingBinding.Button);
        foreach (var item in _bindingChoices)
            item.button.interactable = Bindings.CanAssign(_editingAction, left, item.value);
        var conflicts = Bindings.GetConflicts(_editingAction, _pendingBinding, StickLeft);
        if (_bindingSave != null)
            _bindingSave.interactable = allowed;
        if (_bindingSummary != null)
            _bindingSummary.text = ControllerBindings.ActionLabel(_editingAction) + " · " + DescribeBinding(_pendingBinding) + "\n" +
                BindingContext(left) + "\n" + BindingHint(left, allowed, conflicts);
        if (_bindingConflictText != null)
            _bindingConflictText.text = DescribeBinding(_pendingBinding) + " will move to " + ControllerBindings.ActionLabel(_editingAction) +
                ".\n\nThese actions will become unassigned\n" + string.Join(", ", conflicts.Select(ControllerBindings.ActionLabel)) +
                "\n\nUndo last change restores them together.";
    }
    private string BindingContext(bool left)
    {
        if (_editingAction == ControllerActionId.Map && _pendingBinding.Button != ControllerButton.None)
        {
            var profile = Bindings.ButtonProfile(left);
            var button = ControllerButtonNames.Resolve(_pendingBinding.Button, profile == ControllerBindingProfile.Frame);
            var shared = ControllerDiagramModel.Assigned(left, button, profile, StickLeft, Bindings.Get);
            return shared.Any(ControllerBindings.RequiresGrip)
                ? "Let go of this handle to open the map."
                : "Open the map with or without a grip.";
        }
        return ControllerBindings.ContextLabel(_editingAction);
    }
    private string BindingHint(bool left, bool allowed, ControllerActionId[] conflicts)
    {
        if (!allowed)
            return "Unavailable or reserved. Choose a different button.";
        if (conflicts.Length > 0)
            return "Review replacement of " + ControllerBindings.ActionLabel(conflicts[0]) +
                (conflicts.Length > 1 ? $" and {conflicts.Length - 1} more." : ".");
        if (_pendingBinding.Button == ControllerButton.None)
            return _editingAction switch
            {
                ControllerActionId.WristMenu => "Use F9 to reopen View.",
                ControllerActionId.MapCancel => "Use TGT on the full map or native Target Cancel.",
                _ => "This controller shortcut will be removed."
            };
        if (ControllerBindingDefaults.UsesMapPrimary(_editingAction, _pendingBinding.Button, Bindings.ButtonProfile(left) == ControllerBindingProfile.Frame))
            return "Map orders will use grip only on both hands.";
        return "Ready to save. Cancel keeps the current binding.";
    }
    private void SaveBinding()
    {
        if (_bindingEditPage?.activeSelf != true || !EditCurrent)
            return;
        if (Bindings.GetConflicts(_editingAction, _pendingBinding, StickLeft).Length > 0)
        {
            ShowPage(_bindingConflictPage!);
            RefreshBindingEditor();
        }
        else
            ApplyBinding(false);
    }
    private void ApplyBinding(bool replace)
    {
        if ((replace ? _bindingConflictPage : _bindingEditPage)?.activeSelf != true || !EditCurrent ||
            !Bindings.CanAssign(_editingAction, ControllerBindings.ResolveLeft(_pendingBinding.Hand, StickLeft), _pendingBinding.Button))
            return;
        if (!Bindings.TryApplyEdit(_editingAction, _pendingBinding, replace))
            return;
        // Pop the confirmation and edit pages together. A successful edit
        // changes the binding version and must never reopen a stale edit.
        if (replace)
            _history.RemoveAt(_history.Count - 1);
        Back();
    }

    private void CaptureEdit()
    {
        _editingProfile = Bindings.EffectiveProfile;
        _editingVersion = Bindings.ChangeVersion;
        _editingStickLeft = StickLeft;
    }
    private bool EditCurrent => _editingProfile == Bindings.EffectiveProfile &&
        _editingVersion == Bindings.ChangeVersion && _editingStickLeft == StickLeft;

}
