using System;
using System.Collections.Generic;
using NOVR.VrUi.Native;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi;

internal sealed partial class WristMenu
{
    private GameObject? _layoutPage, _hudWidgetPage, _aircraftProfilesPage, _hudAnglePage;
    private Text? _layoutInfo, _hudWidgetInfo, _hudMode, _aircraftProfilesInfo, _hudAngleInfo;
    private Slider? _hudBackplateSlider;
    private ViewMenuControls.Check? _hudVisibility, _hudSnap;
    private readonly List<(ViewMenuControls.Scalar control, bool editing)> _hudSliders = new();
    private Text? _hudBackplateLabel;
    private ViewMenuControls.Scalar? _hudTextSize;
    private RectTransform? _hudLayoutAction, _hudAngleAction;
    private readonly List<(string id, Button button, Image indicator)> _panelTabs = new();
    private string? _activePanelTab;
    private readonly List<Button> _profileLoadButtons = new();
    private readonly List<Button> _profileSaveButtons = new();
    private readonly List<Button> _hudAvailableButtons = new(), _hudEditingButtons = new();
    private static CockpitHudWidgets? HudWidgets => CockpitHudWidgets.Instance;
    private string SelectedHudId => HudWidgets?.SelectedId ?? "map";

    private void CreateHudLayoutPages()
    {
        BuildLayoutPage();
        BuildWidgetAppearancePage();
        BuildWidgetAnglePage();
        BuildAircraftProfilesPage();
    }

    private void BuildLayoutPage()
    {
        _layoutPage = Page("LAYOUT");
        var parent = _layoutPage.transform;
        Section(parent, "Aircraft layout", 214);
        var save = AddHudButton(parent, "", 0, 0, () => { if (HudWidgets?.SaveToSlot(HudWidgets.ProfileSlot) == true) Close(); }, true);
        _profileSaveButtons.Add(save.transform.parent.GetComponent<Button>());
        _liveLabels.Add((save, () => $"Save {HudWidgets?.ProfileAircraftName ?? "aircraft"}\nSlot {HudWidgets?.ProfileSlot ?? 1}"));
        AddHudButton(parent, "Cancel", 1, 0, () => { HudWidgets?.Finish(false); Close(); }, true);
        var edit = AddHudButton(parent, "Edit layout", 0, 1, StartOrResumeLayout);
        _liveLabels.Add((edit, () => CockpitHudWidgets.Editing ? "Continue moving" : "Edit layout"));
        NativeButtonFeedback.Configure(edit.transform.parent.GetComponent<Button>(), ViewMenuControls.Accent);
        AddHudButton(parent, "Bring within reach", 1, 1, () => { HudWidgets?.BringWithinReach(); Close(); }, true);
        AddHudButton(parent, "Cockpit panels", 0, 2, OpenWidgetAppearance);
        AddHudButton(parent, "Reset preview", 1, 2, () => HudWidgets?.ResetPreview(), true);
        AddHudButton(parent, "Aircraft profiles", 0, 3, OpenAircraftProfiles);
        _hudSnap = ViewMenuControls.Checkbox(_layoutPage.transform, _font!, "Edge snap", new Vector2(160, -3), 300,
            () => HudWidgets?.SnapEnabled == true, value => { if (HudWidgets?.Available == true) HudWidgets.SnapEnabled = value; });
        AddHudButton(parent, "Apply panel preset", 0, 4, () =>
        {
            if (HudWidgets?.Available != true || !CockpitHudWidgets.Editing)
                return;
            HudWidgets.ResetPanels();
            RefreshHudLayoutEditor();
        }, true);
        Label(parent, "Panel preset keeps your\nseat and handles in place.", new Vector2(160, -60), new Vector2(300, 48), 18);
        _layoutInfo = Label(parent, "", new Vector2(0, -168), new Vector2(610, 144), 18);
    }

    private void BuildWidgetAppearancePage()
    {
        _hudWidgetPage = Page("Cockpit panels");
        var parent = _hudWidgetPage.transform;
        for (var i = 0; i < HudWidgetProfiles.Ids.Length; i++)
        {
            var id = HudWidgetProfiles.Ids[i];
            var tab = AddButton(parent, HudWidgetProfiles.Label(id), i, 0, () =>
            {
                if (HudWidgets?.Available != true)
                    return;
                HudWidgets.Select(id);
                RefreshHudLayoutEditor();
            }, 3);
            var rect = (RectTransform)tab.transform.parent;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 208);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 42);
            ((RectTransform)tab.transform).sizeDelta = new Vector2(rect.sizeDelta.x - 8, 38);
            var indicator = ViewMenuControls.Panel(rect, "Selected panel", new Vector2(0, -18), new Vector2(rect.sizeDelta.x - 22, 3), Color.white);
            indicator.gameObject.SetActive(false);
            var button = rect.GetComponent<Button>();
            _hudAvailableButtons.Add(button);
            _panelTabs.Add((id, button, indicator));
        }
        _hudVisibility = ViewMenuControls.Checkbox(parent, _font!, "Visible", new Vector2(-160, 158), 300,
            () => HudWidgets?.GetPose(SelectedHudId).Visible == true,
            value => ChangeHudPose(p => { p.Visible = value; return p; }));
        _hudMode = Label(parent, "", new Vector2(160, 158), new Vector2(300, 42), 18);
        _hudMode.color = ViewMenuControls.Muted;
        HudScalar(parent, "Size", 99, HudWidgetProfiles.MinScale, HudWidgetProfiles.MaxScale,
            () => HudWidgets?.GetPose(SelectedHudId).Scale ?? 1, value => ChangeHudPose(p => { p.Scale = value; return p; }), Percent, .01f);
        HudScalar(parent, "Readout opacity", 29, HudWidgetProfiles.MinOpacity, 1,
            () => HudWidgets?.GetPose(SelectedHudId).Opacity ?? 1, value => ChangeHudPose(p => { p.Opacity = value; return p; }), Percent, .01f);
        CreateHudBackplateSlider(_hudWidgetPage.transform);
        _hudTextSize = HudScalar(parent, "Text size", -111, HudWidgetProfiles.MinTextScale, HudWidgetProfiles.MaxTextScale,
            () => HudWidgets?.GetPose(SelectedHudId).TextScale ?? 1, value =>
            {
                if (HudWidgetProfiles.SupportsTextSize(SelectedHudId))
                    ChangeHudPose(p => { p.TextScale = value; return p; });
            }, Percent, .01f);
        var layout = AddHudButton(parent, "Edit layout", 0, 5, () =>
        {
            if (HudWidgets?.Available != true)
                return;
            if (CockpitHudWidgets.Editing)
                ShowLayoutControls();
            else
                StartOrResumeLayout();
        });
        _liveLabels.Add((layout, () => CockpitHudWidgets.Editing ? "Layout controls" : "Edit layout"));
        _hudLayoutAction = (RectTransform)layout.transform.parent;
        _hudAngleAction = (RectTransform)AddHudButton(parent, "Angle", 1, 5, () =>
        {
            if (HudWidgets?.Available != true || !CockpitHudWidgets.Editing)
                return;
            ShowPage(_hudAnglePage!);
            RefreshHudLayoutEditor();
        }, true).transform.parent;
        _hudWidgetInfo = Label(_hudWidgetPage.transform, "", new Vector2(0, -194), new Vector2(620, 92), 18);
    }

    private void BuildWidgetAnglePage()
    {
        _hudAnglePage = Page("WIDGET ANGLE");
        var parent = _hudAnglePage.transform;
        Section(parent, "Layout preview only", 214);
        HudScalar(parent, "Pitch", 159, -80, 80, () => HudWidgets?.GetPose(SelectedHudId).Euler.x ?? 0,
            value => SetHudAngle(value, true), Degrees, 1, true);
        HudScalar(parent, "Yaw", 89, -180, 180, () => HudWidgets?.GetPose(SelectedHudId).Euler.y ?? 0,
            value => SetHudAngle(value, false), Degrees, 1, true);
        AddHudButton(parent, "Face forward", 0, 3, () =>
        {
            if (HudWidgets?.Available == true && CockpitHudWidgets.Editing)
                HudWidgets.SetAngles(SelectedHudId, Vector2.zero);
            RefreshHudLayoutEditor();
        }, true);
        AddHudButton(parent, "Continue moving", 1, 3, StartOrResumeLayout, true);
        _hudAngleInfo = Label(_hudAnglePage.transform, "", new Vector2(0, -142), new Vector2(620, 200), 19);
    }

    private void BuildAircraftProfilesPage()
    {
        _aircraftProfilesPage = Page("AIRCRAFT PROFILES");
        var parent = _aircraftProfilesPage.transform;
        Section(parent, "Load a saved layout", 214, 300, -160);
        Section(parent, "Save this preview", 214, 300, 160);
        for (var slot = 1; slot <= 3; slot++)
        {
            var selectedSlot = slot;
            var load = AddHudButton(parent, "", 0, slot - 1, () => { HudWidgets?.LoadSlot(selectedSlot); RefreshHudLayoutEditor(); });
            _liveLabels.Add((load, () => $"Load Slot {selectedSlot}" + (HudWidgets?.ProfileSlot == selectedSlot ? " · active" : "")));
            _profileLoadButtons.Add(load.transform.parent.GetComponent<Button>());
            var store = AddHudButton(parent, "", 1, slot - 1, () => { if (HudWidgets?.SaveToSlot(selectedSlot) == true) Close(); }, true);
            _profileSaveButtons.Add(store.transform.parent.GetComponent<Button>());
            _liveLabels.Add((store, () => $"Save {HudWidgets?.ProfileAircraftName ?? "aircraft"}\nSlot {selectedSlot}"));
        }
        var edit = AddHudButton(parent, "Edit current slot", 0, 3, StartOrResumeLayout);
        _liveLabels.Add((edit, () => CockpitHudWidgets.Editing ? "Continue moving" : "Edit current slot"));
        _aircraftProfilesInfo = Label(_aircraftProfilesPage.transform, "", new Vector2(0, -125), new Vector2(510, 200), 19);
    }

    private Text AddHudButton(Transform parent, string text, int column, int row, Action action, bool editing = false)
    {
        var label = AddButton(parent, text, column, row, action);
        var button = label.transform.parent.GetComponent<Button>();
        ((RectTransform)button.transform).anchoredPosition = new Vector2(column == 0 ? -160 : 160, 168 - row * 57);
        _hudAvailableButtons.Add(button);
        if (editing)
            _hudEditingButtons.Add(button);
        return label;
    }
    // The only placement entry point. Selecting an appearance page never opens
    // a placement preview or interrupts normal flight control.
    private static void StartOrResumeLayout()
    {
        if (HudWidgets?.Available != true)
            return;
        if (!CockpitHudWidgets.Editing)
            HudWidgets.Begin();
        if (CockpitHudWidgets.Editing)
            Close();
    }
    private void ChangeHudPose(Func<HudWidgetPose, HudWidgetPose> change)
    {
        if (HudWidgets?.Available == true)
            HudWidgets.SetAppearance(SelectedHudId, HudWidgetProfiles.Sanitize(SelectedHudId, change(HudWidgets.GetPose(SelectedHudId))));
    }
    private void ChangeHudAngles(float pitch, float yaw)
    {
        var manager = HudWidgets;
        if (manager?.Available != true || !CockpitHudWidgets.Editing)
            return;
        var angles = manager.GetPose(SelectedHudId).Euler;
        manager.SetAngles(SelectedHudId, new Vector2(angles.x + pitch, angles.y + yaw));
        RefreshHudLayoutEditor();
    }
    private ViewMenuControls.Scalar HudScalar(Transform parent, string title, float y, float min, float max, Func<float> read, Action<float> write, Func<float, string> format, float step, bool editing = false)
    {
        var control = ViewMenuControls.Slider(parent, _font!, title, y, min, max, read, value =>
        {
            if (HudWidgets?.Available != true || editing && !CockpitHudWidgets.Editing)
                return;
            write(value);
            RefreshHudLayoutEditor();
        }, format, step);
        _hudSliders.Add((control, editing));
        return control;
    }
    private void SetHudAngle(float value, bool pitch)
    {
        var manager = HudWidgets;
        if (manager?.Available != true || !CockpitHudWidgets.Editing)
            return;
        var angles = manager.GetPose(SelectedHudId).Euler;
        manager.SetAngles(SelectedHudId, new Vector2(pitch ? value : angles.x, pitch ? angles.y : value));
    }
    private void CreateHudBackplateSlider(Transform parent)
    {
        var control = HudScalar(parent, "Backplate opacity", -41, 0, 100, () => (HudWidgets?.GetPose(SelectedHudId).Background ?? 0) * 100,
            value => ChangeHudPose(p => { p.Background = value * .01f; return p; }), value => $"{value:0}%", 1);
        _hudBackplateSlider = control.Slider;
        _hudBackplateLabel = control.Value;
    }
    private void ShowLayoutControls()
    {
        ShowPage(_layoutPage!);
        RefreshHudLayoutEditor();
    }
    private void OpenAircraftProfiles()
    {
        ShowPage(_aircraftProfilesPage!);
        RefreshHudLayoutEditor();
    }
    private void OpenWidgetAppearance()
    {
        ShowPage(_hudWidgetPage!);
        RefreshHudLayoutEditor();
    }
    private void RefreshHudLayoutEditor()
    {
        var manager = HudWidgets;
        var available = manager?.Available == true;
        var selected = available && _hudWidgetPage?.activeSelf == true ? SelectedHudId : null;
        manager?.FocusAppearance(selected);
        if (selected != _activePanelTab)
        {
            _activePanelTab = selected;
            foreach (var tab in _panelTabs)
            {
                var active = tab.id == selected;
                NativeButtonFeedback.Configure(tab.button, active ? ViewMenuControls.Accent : ViewMenuControls.Surface);
                tab.indicator.gameObject.SetActive(active);
            }
        }
        foreach (var button in _hudAvailableButtons)
            if (button != null)
                button.interactable = available;
        foreach (var button in _hudEditingButtons)
            if (button != null)
                button.interactable = available && CockpitHudWidgets.Editing;
        foreach (var button in _profileLoadButtons)
            if (button != null)
                button.interactable = available && manager?.CanSaveProfile == true && !CockpitHudWidgets.Editing;
        foreach (var button in _profileSaveButtons)
            if (button != null)
                button.interactable = available && manager?.CanSaveProfile == true && CockpitHudWidgets.Editing;
        foreach (var item in _hudSliders)
        {
            item.control.Slider.interactable = available && (!item.editing || CockpitHudWidgets.Editing);
            item.control.Refresh();
        }
        var textOnly = HudWidgetProfiles.SupportsTextSize(SelectedHudId);
        if (_hudTextSize != null)
        {
            _hudTextSize.Slider.gameObject.SetActive(textOnly);
            _hudTextSize.Slider.interactable = available && textOnly;
        }
        if (_hudLayoutAction != null)
            _hudLayoutAction.anchoredPosition = new Vector2(-160, textOnly ? -174 : -117);
        if (_hudAngleAction != null)
            _hudAngleAction.anchoredPosition = new Vector2(160, textOnly ? -174 : -117);
        if (_hudVisibility != null)
        {
            _hudVisibility.Toggle.interactable = available;
            _hudVisibility.Refresh();
        }
        if (_hudSnap != null)
        {
            _hudSnap.Toggle.interactable = available;
            _hudSnap.Refresh();
        }
        if (_layoutInfo != null && _layoutPage?.activeSelf == true)
            _layoutInfo.text = !available ? "Enter a cockpit to arrange its layout." : manager?.CanSaveProfile != true ?
                "Aircraft loading. You can preview the layout.\nSaving becomes available when the profile is ready." :
                !CockpitHudWidgets.Editing ?
                "Choose Edit layout to move panels and handles.\nClick either thumbstick to return here.\n\nUse Cockpit panels to adjust size and visibility\nwithout moving anything." :
                "Grip panels or handles to move them.\nTilt a panel to turn it. Grab opposite corners to resize.\nClick either thumbstick to reopen this menu.\n\nSave or cancel the whole preview together.";
        if (_hudMode != null && _hudWidgetPage?.activeSelf == true)
            _hudMode.text = !available ? "Cockpit unavailable" : CockpitHudWidgets.Editing ? "Layout preview" :
                manager?.CanSaveProfile == true ? "Saves automatically" : "Preview only";
        if (_hudWidgetInfo != null && _hudWidgetPage?.activeSelf == true)
        {
            var infoRect = (RectTransform)_hudWidgetInfo.transform;
            infoRect.anchoredPosition = new Vector2(0, textOnly ? -225 : -194);
            infoRect.sizeDelta = new Vector2(620, textOnly ? 48 : 92);
            _hudWidgetInfo.text = !available ? "Enter a cockpit to adjust its panels." :
                PanelHint(SelectedHudId) +
                (CockpitHudWidgets.Editing ? "\nSave or cancel in Layout controls." : "\nChoose Edit layout to move, dock or angle a panel.");
        }
        if (_hudAngleInfo != null && _hudAnglePage?.activeSelf == true)
        {
            var angles = manager?.GetPose(SelectedHudId).Euler ?? Vector3.zero;
            _hudAngleInfo.text = !available ? "Enter a cockpit to adjust a widget." :
                HudWidgetProfiles.Label(SelectedHudId) + $"\nPitch {angles.x:0.#}° · Yaw {angles.y:0.#}°\nRoll stays level.\n\n" +
                (CockpitHudWidgets.Editing ? "Drag a slider or grip the widget and tilt it.\n\nSave or cancel in Layout controls." :
                    "Choose Edit layout first.\nAngles are saved with the layout.");
        }
        if (_aircraftProfilesInfo != null && _aircraftProfilesPage?.activeSelf == true)
            _aircraftProfilesInfo.text = !available ? "Enter a cockpit to use its profiles." : manager?.CanSaveProfile != true ?
                "Aircraft loading. Saving and loading will become\navailable when its profile is ready." :
                $"{manager!.ProfileAircraftName} · Slot {manager.ProfileSlot}\nThree separate layouts for this aircraft only.\nSeat, handles and HUD widgets save together.\n\n" +
                (CockpitHudWidgets.Editing ? "Saving replaces the selected slot.\nLoading is disabled while editing.\nChoose Layout to cancel." :
                    "Load a slot, then choose Edit current slot.\nClick either thumbstick to return and save.");
    }

    // Visibility in a layout and the source's own settings are independent.
    // Explain why an enabled panel may be empty without changing either one.
    private static string PanelHint(string id) => id switch
    {
        "feed" when !ModConfiguration.Instance.CockpitAlerts.Feed.Value =>
            "Kill feed is off under HUD & aim → HUD.",
        "feed" => "The feed appears when the game reports a kill.",
        "weapons" when PlayerSettings.hudWeapons != 1 =>
            "Choose Top right for weapons under Settings → HUD.",
        "weapons" => "Weapons include countermeasures and power when fitted.",
        _ => "Backplate opacity changes the background only."
    };
}
