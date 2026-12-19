using NOVR.VrUi;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

internal static class PanelTabChecks
{
    private const string Panels = "Cockpit panels";
    private const string Preset = "Apply panel preset";

    internal static void Run(Action<bool, string> check)
    {
        var widgets = new CockpitHudWidgets();
        CockpitHudWidgets.Instance = widgets;
        var menu = new WristMenu();
        menu.Build();
        widgets.Select("map");
        menu.Appearance();
        check(menu.ActivePage == Panels && menu.PageVisits == 1 && widgets.AppearanceFocus == "map",
            "A single page opens directly on the selected panel");
        check(!menu.Buttons.Keys.Any(k => k.page == "WIDGET APPEARANCE" || k.text.StartsWith("All widgets")),
            "There is no intermediate picker or extra return button");
        var tabLabels = new[] { "Map", "Weapons", "Kill feed" };
        var lastRight = -320f;
        for (var i = 0; i < tabLabels.Length; i++)
        {
            var id = HudWidgetProfiles.Ids[i];
            var rect = (RectTransform)menu.Tab(id).transform;
            var left = rect.anchoredPosition.x - rect.sizeDelta.x * .5f;
            var right = rect.anchoredPosition.x + rect.sizeDelta.x * .5f;
            var visibility = (RectTransform)menu.Visibility.transform;
            check(left >= lastRight + 8 && right <= 310 && rect.sizeDelta.y >= 42 &&
                rect.anchoredPosition.y + rect.sizeDelta.y * .5f < 234 &&
                rect.anchoredPosition.y - rect.sizeDelta.y * .5f > visibility.anchoredPosition.y + visibility.sizeDelta.y * .5f,
                "Tabs stay separate, below the header and above the visibility toggle");
            lastRight = right;
            menu.Click(Panels, tabLabels[i]);
            check(menu.ActivePage == Panels && menu.PageVisits == 1 && widgets.SelectedId == id && widgets.AppearanceFocus == id,
                "Switching tabs does not push a new page");
            check(menu.Visibility.isOn == (id != "weapons"), "Tab shows this panel's saved visibility");
            foreach (var other in HudWidgetProfiles.Ids)
                check(menu.Tab(other).normalColor == (other == id ? ViewMenuControls.Accent : ViewMenuControls.Surface) &&
                    menu.Indicator(other).gameObject.activeSelf == (other == id) && !menu.Indicator(other).raycastTarget,
                    "Only the current tab has accent and a non-interactive underline");
        }
        check(widgets.Begins == 0 && widgets.AppearanceSaves == 0, "Tab changes never edit, save or start a layout");
        menu.Click(Panels, "Weapons");
        menu.Visibility.isOn = true;
        foreach (var mode in new[] { 0, 2, 1 })
        {
            PlayerSettings.hudWeapons = mode;
            menu.Refresh();
            check(menu.WidgetInfo.text.Contains("Top right") == (mode != 1) &&
                widgets.GetPose("weapons").Visible && PlayerSettings.hudWeapons == mode,
                "The weapon panel explains native HUD restrictions without changing either preference");
        }
        menu.Click(Panels, "Kill feed");
        var feed = NOVR.ModConfiguration.Instance.CockpitAlerts.Feed;
        feed.Value = false;
        menu.Refresh();
        check(menu.WidgetInfo.text.Contains("Kill feed is off") && menu.Visibility.isOn && !feed.Value,
            "A visible feed panel explains the independent global opt-out");
        feed.Value = true;
        menu.Refresh();
        check(!menu.WidgetInfo.text.Contains("Kill feed is off"), "The feed hint updates when re-enabled");
        check(widgets.AppearanceSaves == 1 && widgets.GetPose("weapons").Visible && widgets.GetPose("map").Visible &&
            widgets.GetPose("feed").Visible, "Enabling the hidden weapons panel saves only the selected panel");
        menu.ForceCallback(Panels, "Angle");
        check(menu.ActivePage == Panels && widgets.Begins == 0, "A late Angle click cannot enter preview-only controls");
        widgets.Available = false;
        menu.Refresh();
        menu.ForceCallback(Panels, "Map");
        check(widgets.SelectedId == "feed" && widgets.AppearanceFocus == null &&
            HudWidgetProfiles.Ids.All(id => !menu.Tab(id).interactable && !menu.Indicator(id).gameObject.activeSelf),
            "Losing the aircraft clears active tab cues and rejects stale clicks");
        widgets.Available = true;
        menu.Refresh();
        check(menu.Indicator("feed").gameObject.activeSelf, "Aircraft recovery restores the current highlight");

        menu.Layout();
        check(menu.Enabled("LAYOUT", "Edit layout") && menu.LayoutInfo.text.Contains("Choose Edit layout") &&
            !widgets.Preview && widgets.Begins == 0, "Opening Layout offers an explicit edit command without grabbing flight controls");
        check(!menu.Enabled("LAYOUT", Preset), "Aircraft preset requires an active layout preview");
        menu.ForceCallback("LAYOUT", Preset);
        check(widgets.PanelResets == 0, "A stale preset click cannot change a saved layout");
        menu.Click("LAYOUT", Panels);
        check(menu.ActivePage == Panels, "Layout opens the same tabbed page directly");
        menu.Click(Panels, "Edit layout");
        menu.Refresh();
        check(widgets.Preview && widgets.Begins == 1, "Only an explicit edit action begins a preview");
        menu.Click(Panels, "Layout controls");
        check(menu.Enabled("LAYOUT", "Continue moving") && menu.LayoutInfo.text.Contains("Click either thumbstick"),
            "The preview identifies how to resume placement and reopen the menu");
        check(menu.ActivePage == "LAYOUT" && widgets.AppearanceFocus == null && menu.Enabled("LAYOUT", Preset),
            "Layout controls returns to preview actions, clearing panel focus");
        var closes = WristMenu.Closes;
        menu.Click("LAYOUT", Preset);
        check(widgets.PanelResets == 1 && widgets.PreviewResets == 0 && widgets.SaveRequests.Count == 0 &&
            widgets.Preview && WristMenu.Closes == closes, "Preset dispatches only the panel reset and leaves the preview open");
        widgets.Available = false;
        menu.Refresh();
        menu.ForceCallback("LAYOUT", Preset);
        check(!menu.Enabled("LAYOUT", Preset) && widgets.PanelResets == 1, "Unavailable aircraft reject pending preset actions");
        widgets.Available = true;
        menu.Refresh();
        menu.Click("LAYOUT", "Reset preview");
        check(widgets.PreviewResets == 1 && widgets.PanelResets == 1, "The original reset command stays separate");
        menu.Click("LAYOUT", "Cancel");
        check(!widgets.Preview && widgets.SuccessfulSaves.Count == 0, "Panel preset preview can be cancelled without saving");
        menu.Refresh();
        menu.Click("LAYOUT", "Edit layout");
        check(widgets.Preview && widgets.Begins == 2, "The explicit layout action opens exactly one preview");
        widgets.Finish(false);
    }
}
