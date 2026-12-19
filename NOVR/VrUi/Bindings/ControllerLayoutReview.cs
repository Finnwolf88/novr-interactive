using System;
using System.Collections.Generic;
using NOVR.MotionControls;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi;

internal sealed partial class ControllerBindingPanel
{
    private static readonly Color Accent = new(.15f, .48f, .47f);
    private static readonly Color Warning = new(1f, .8f, .46f);
    private int _homeVersion = -1;
    private const int RowsPerReview = 7;
    private readonly List<(string action, string before, string after)> _changes = new();
    private readonly List<(Text action, Text before, Text after)> _rows = new();
    private GameObject _layoutPage = null!;
    private Text _reviewTitle = null!, _tradeoff = null!, _reviewPage = null!, _applyLabel = null!;
    private Button _previous = null!, _next = null!, _apply = null!;
    private TouchLayout _requested;
    private int _reviewIndex;

    private Button LayoutChoice(TouchLayout layout, string purpose, int column)
    {
        var label = AddButton(layout + "\n" + purpose, column, 1, () => PreviewLayout(layout));
        label.fontSize = 17;
        return label.transform.parent.GetComponent<Button>();
    }

    private void RefreshLanding()
    {
        if (_homeVersion == Bindings.ChangeVersion)
            return;
        _homeVersion = Bindings.ChangeVersion;
        var touch = Bindings.EffectiveProfile == ControllerBindingProfile.Touch;
        var layout = Bindings.TouchPreset;
        _bindingTitle.text = ProfileName(Bindings.EffectiveProfile) + (touch ? " · " + layout : "");
        _frameInfo.gameObject.SetActive(!touch);
        _frameReset.gameObject.SetActive(!touch);
        _classic.gameObject.SetActive(touch);
        _compact.gameObject.SetActive(touch);
        if (touch)
        {
            Highlight(_classic, layout == TouchLayout.Classic);
            Highlight(_compact, layout == TouchLayout.Compact);
        }
        var undo = Bindings.CanUndoEdit;
        _bindingUndo!.interactable = undo;
        var conflicts = Bindings.ConflictSummary;
        _bindingProfileInfo!.color = conflicts.Length == 0 ? Color.white : Warning;
        if (conflicts.Length > 0)
        {
            var lines = conflicts.Split('\n');
            _bindingProfileInfo.text = "Blocked bindings · Edit the marked actions\n" + lines[0] +
                (lines.Length > 1 ? "\nAdditional conflicts remaining · " + (lines.Length - 1) : "");
            return;
        }
        _bindingProfileInfo.text = (touch ? "Preview a layout above before applying it.\n" : "") +
            "Auto follows the controllers. Each profile saves separately.\n" +
            (undo ? "Undo restores the bindings before " + Bindings.UndoEditLabel + "." : "Undo covers one change during this session.") +
            "\nF9 opens View in the cockpit.";

        static void Highlight(Button button, bool active)
        {
            button.interactable = !active;
            NativeButtonFeedback.SetNormalColor(button, new Color(.1f, .24f, .29f), active ? Accent : null);
        }
    }

    private void CreateLayoutReview()
    {
        _layoutPage = Page("TOUCH LAYOUT");
        var parent = _layoutPage.transform;
        _reviewTitle = Label(parent, "", new Vector2(0, 188), new Vector2(510, 32), 22);
        _tradeoff = Label(parent, "", new Vector2(0, 144), new Vector2(510, 50), 17);
        for (var i = -1; i < RowsPerReview; i++)
        {
            var y = 76 - i * 25;
            var action = Label(parent, i < 0 ? "Action" : "", new Vector2(-163, y), new Vector2(186, 24), 17);
            var before = Label(parent, i < 0 ? "Now" : "", new Vector2(10, y), new Vector2(150, 24), 16);
            var after = Label(parent, i < 0 ? "After" : "", new Vector2(177, y), new Vector2(158, 24), 16);
            if (i < 0)
                action.color = before.color = after.color = new Color(.57f, .92f, .87f);
            else
                _rows.Add((action, before, after));
        }
        _previous = Button(parent, "Previous", new Vector2(-176, -118), new Vector2(160, 42),
            () => ReviewPage(_reviewIndex - 1), 17).transform.parent.GetComponent<Button>();
        _next = Button(parent, "Next", new Vector2(176, -118), new Vector2(160, 42),
            () => ReviewPage(_reviewIndex + 1), 17).transform.parent.GetComponent<Button>();
        _reviewPage = Label(parent, "", new Vector2(0, -118), new Vector2(180, 42), 16);
        AddButton("Keep my bindings", 0, 6, Back);
        _applyLabel = AddButton("", 1, 6, ConfirmLayout);
        _apply = _applyLabel.transform.parent.GetComponent<Button>();
        NativeButtonFeedback.SetNormalColor(_apply, Accent);
    }

    private void PreviewLayout(TouchLayout layout)
    {
        if (!_bindingsPage.activeSelf || _homeVersion != Bindings.ChangeVersion ||
            Bindings.EffectiveProfile != ControllerBindingProfile.Touch || layout == Bindings.TouchPreset)
            return;
        CaptureEdit();
        _requested = layout;
        _reviewTitle.text = "Touch · " + Bindings.TouchPreset + " → " + layout;
        _tradeoff.text = layout == TouchLayout.Compact
            ? "Trigger fires the selected weapon. Select guns to strafe.\nOpen the map with or without holding the stick."
            : "Guns and weapon release have separate buttons.\nLet go of the stick to open the map.";
        _changes.Clear();
        foreach (var action in ControllerBindingDefaults.Actions)
        {
            var before = Bindings.Get(action);
            var after = ControllerBindingDefaults.Get(ControllerBindingProfile.Touch, action, layout);
            var available = Bindings.CanAssign(action, ControllerBindings.ResolveLeft(after.Hand, StickLeft), after.Button);
            if (available && before.Button == after.Button && before.Hand == after.Hand)
                continue;
            var label = action switch
            {
                ControllerActionId.WeaponRelease => "Weapon release",
                ControllerActionId.UnlockTarget => "Unselect latest",
                ControllerActionId.FireSelected => "Fire selected",
                _ => ControllerBindings.ActionLabel(action)
            };
            _changes.Add((label, ReviewButton(action, before), ReviewButton(action, after)));
        }
        _changes.Add(("Map orders", OrderButtons(Bindings.AllowPrimaryOrder), OrderButtons(layout == TouchLayout.Classic)));
        _applyLabel.text = "Apply " + layout;
        ReviewPage(0);
        ShowPage(_layoutPage);
    }

    private static string OrderButtons(bool primary) => primary ? "Grip or primary" : "Grip only";

    // Include hand role as well as the current physical side. A fixed Left
    // assignment and a left-handed Stick can show the same glyph today.
    private static string ReviewButton(ControllerActionId action, ControllerActionBinding binding)
    {
        if (binding.Button == ControllerButton.None)
            return "Unassigned";
        var left = ControllerBindings.ResolveLeft(binding.Hand, StickLeft);
        var profile = Bindings.ButtonProfile(left);
        var role = binding.Hand switch
        {
            ControllerHandRole.Stick => "Stick ",
            ControllerHandRole.Throttle => "Throttle ",
            _ => ""
        };
        var physical = ControllerButtonNames.Resolve(binding.Button, profile == ControllerBindingProfile.Frame);
        var button = physical == ControllerButton.StickClick ? "Click" :
            ControllerBindings.IsButtonAvailable(profile, left, binding.Button)
                ? ControllerDiagramModel.ShortButton(physical, left, profile)
                : physical == ControllerButton.None ? "Button" : physical.ToString();
        if (!Bindings.CanAssign(action, left, binding.Button))
            return (left ? "L" : "R") + " · " + button + " missing";
        return role + (left ? "L" : "R") + " · " + button;
    }

    private void ReviewPage(int index)
    {
        var pages = (_changes.Count + RowsPerReview - 1) / RowsPerReview;
        _reviewIndex = Mathf.Clamp(index, 0, pages - 1);
        for (var i = 0; i < _rows.Count; i++)
        {
            var j = _reviewIndex * RowsPerReview + i;
            var row = _rows[i];
            row.action.text = j < _changes.Count ? _changes[j].action : "";
            row.before.text = j < _changes.Count ? _changes[j].before : "";
            row.after.text = j < _changes.Count ? _changes[j].after : "";
            row.after.color = row.after.text == "Unassigned" || row.after.text.EndsWith(" missing", StringComparison.Ordinal)
                ? Warning : Color.white;
        }
        _previous.gameObject.SetActive(pages > 1);
        _next.gameObject.SetActive(pages > 1);
        _previous.interactable = _reviewIndex > 0;
        _next.interactable = _reviewIndex + 1 < pages;
        _reviewPage.text = pages > 1 ? $"Changes {_reviewIndex + 1} / {pages}" : "Undo in Bindings";
        _apply.interactable = !_next.interactable;
    }

    private void ConfirmLayout()
    {
        if (!_layoutPage.activeSelf || !_apply.interactable || !EditCurrent)
            return;
        if (Bindings.ApplyTouchPreset(_requested))
            Back();
    }
}
