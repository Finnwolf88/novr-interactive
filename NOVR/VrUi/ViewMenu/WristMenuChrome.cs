using System;
using System.Collections.Generic;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.UI;
using Bounds = NOVR.VrUi.WristMenuNavigation.ButtonRect;
using Destination = NOVR.VrUi.ViewMenuDestination;

namespace NOVR.VrUi;

internal sealed partial class WristMenu
{
    private readonly Dictionary<Destination, GameObject> _routes = new();
    private readonly List<(Button button, Image mark, Text text, GameObject tabs)> _rails = new();
    private readonly List<(GameObject page, Button button, Image mark)> _tabs = new();
    private GameObject? _graphicsPage, _imagePage;
    private Text? _title;
    private static readonly Color RailColor = new(.048f, .101f, .144f);
    private static readonly Color RowColor = new(.104f, .187f, .247f);

    private Text Command(Transform parent, string title, Bounds bounds, Action action, Color normal, int font = 20)
    {
        var text = AddButton(parent, title, 0, 0, action);
        var rect = (RectTransform)text.transform.parent;
        rect.sizeDelta = new Vector2(bounds.Width, bounds.Height);
        rect.anchoredPosition = new Vector2(bounds.X, bounds.Y);
        ((RectTransform)text.transform).sizeDelta = new Vector2(bounds.Width - 12, bounds.Height - 4);
        text.fontSize = font;
        NativeButtonFeedback.Configure(rect.GetComponent<Button>(), normal);
        return text;
    }

    private static void Icon(Transform parent, ViewMenuIcon.Symbol symbol, float x, float size, Color color)
    {
        var rect = ViewMenuControls.Rect(parent, symbol.ToString(), new Vector2(x, 0), new Vector2(size, size),
            typeof(CanvasRenderer), typeof(ViewMenuIcon));
        var icon = rect.GetComponent<ViewMenuIcon>();
        icon.Kind = symbol;
        icon.color = color;
        icon.raycastTarget = false;
    }

    private void CreateNavigation(RectTransform parent)
    {
        _routes.Add(Destination.Quick, _homePage!);
        _routes.Add(Destination.FlightActions, _flightPage!);
        _routes.Add(Destination.FlightControls, _controlsPage!);
        _routes.Add(Destination.Throttle, _throttlePage!);
        _routes.Add(Destination.Bindings, _bindingsPage!);
        _routes.Add(Destination.Guide, _helpPage!);
        _routes.Add(Destination.Widgets, _hudWidgetPage!);
        _routes.Add(Destination.Seat, _seatPage!);
        _routes.Add(Destination.Profiles, _aircraftProfilesPage!);
        _routes.Add(Destination.Layout, _layoutPage!);
        _routes.Add(Destination.Hud, _displayPage!);
        _routes.Add(Destination.Symbols, _aimingPage!);
        _routes.Add(Destination.LookCue, _lookCuePage!);
        _routes.Add(Destination.Targeting, _gazeTargetingPage!);
        _routes.Add(Destination.Hands, _handsPage!);
        _routes.Add(Destination.Image, _imagePage!);
        _routes.Add(Destination.Graphics, _graphicsPage!);
        _routes.Add(Destination.Performance, _performancePage!);
        _routes.Add(Destination.Feedback, _feedbackPage!);

        for (var i = 0; i < WristMenuNavigation.Sections.Count; i++)
        {
            var section = WristMenuNavigation.Sections[i];
            var primary = section.Tabs[0].target;
            var label = Command(parent, section.Title, WristMenuNavigation.Rail(i), () => Navigate(primary), RailColor);
            var rail = (RectTransform)label.transform.parent;
            var button = rail.GetComponent<Button>();
            var mark = ViewMenuControls.Panel(rail, "Current section", new Vector2(-91, 0), new Vector2(4, 48), ViewMenuControls.Mint);
            Icon(rail, (ViewMenuIcon.Symbol)i, -64, 28, ViewMenuControls.Mint);
            label.alignment = TextAnchor.MiddleLeft;
            ((RectTransform)label.transform).anchoredPosition = new Vector2(24, 0);
            ((RectTransform)label.transform).sizeDelta = new Vector2(132, 44);
            if (WristMenuNavigation.RequiresCockpit(primary))
                _cockpitButtons.Add(button);
            var tabs = ViewMenuControls.Rect(parent, section.Title + " tabs", Vector2.zero, Vector2.zero).gameObject;
            _rails.Add((button, mark, label, tabs));
            if (section.Tabs.Length == 1)
            {
                ViewMenuControls.Text(tabs.transform, _font!, section.Tabs[0].label, new Vector2(WristMenuNavigation.ContentX, 264),
                    new Vector2(620, 48), 27).fontStyle = FontStyle.Bold;
                continue;
            }
            for (var j = 0; j < section.Tabs.Length; j++)
            {
                var (name, target) = section.Tabs[j];
                var bounds = WristMenuNavigation.Tab(j, section.Tabs.Length);
                var tab = Command(tabs.transform, name, bounds, () => Navigate(target), RowColor);
                var line = ViewMenuControls.Panel(tab.transform.parent, "Current page", new Vector2(0, -21),
                    new Vector2(bounds.Width - 4, 4), ViewMenuControls.Mint);
                var tabButton = tab.transform.parent.GetComponent<Button>();
                if (WristMenuNavigation.RequiresCockpit(target))
                    _cockpitButtons.Add(tabButton);
                _tabs.Add((_routes[target], tabButton, line));
            }
        }
        var footer = WristMenuNavigation.Footer;
        _backButton = Command(parent, "‹   Back", footer[0], Back, RowColor).transform.parent.GetComponent<Button>();
        Command(parent, "Center menu", footer[1], () => _anchored = false, RowColor);
        Command(parent, "Controller guide", footer[2], () => ShowPage(_helpPage!), RowColor);
        Command(parent, "Close", footer[3], Close, new Color(.095f, .31f, .34f), 22).fontStyle = FontStyle.Bold;
    }

    private void Navigate(Destination target)
    {
        if (!OpenInCockpit && WristMenuNavigation.RequiresCockpit(target))
            return;
        // A tab is a page switch. Only an explicit Edit layout command
        // starts a preview, takes flight controls and closes the menu.
        WristMenuNavigation.Switch(_history!, _routes[target]);
        RefreshPage();
    }

    private void RefreshNavigation(GameObject page)
    {
        if (_backButton != null)
            _backButton.gameObject.SetActive(page != _bindingsPage);
        var direct = _routes.ContainsValue(page);
        var selected = direct ? page : page == _ejectPage ? _flightPage : page == _resetPage ? _seatPage :
            page == _hudAnglePage ? _hudWidgetPage : page == _foveationPage || page == _targetCameraPage ? _performancePage :
            page == _handAnglesPage || page == _handPositionPage ? _handsPage : null;
        for (var i = 0; i < _rails.Count; i++)
        {
            var current = false;
            foreach (var (_, target) in WristMenuNavigation.Sections[i].Tabs)
                current |= _routes[target] == selected;
            var rail = _rails[i];
            rail.tabs.SetActive(current && direct);
            rail.mark.enabled = current;
            rail.text.color = current ? Color.white : ViewMenuControls.Muted;
            rail.text.fontStyle = current ? FontStyle.Bold : FontStyle.Normal;
            NativeButtonFeedback.SetNormalColor(rail.button, current ? new Color(.082f, .254f, .27f) : RailColor);
        }
        foreach (var (owner, button, indicator) in _tabs)
        {
            indicator.enabled = owner == selected;
            NativeButtonFeedback.SetNormalColor(button, owner == selected ? ViewMenuControls.Accent : RowColor);
        }
        _title!.text = direct ? "" : _pageTitles[page];
        RefreshHudLayoutEditor();
    }

    private Text Shortcut(Transform parent, string title, Bounds bounds, Action action, ViewMenuIcon.Symbol icon, bool primary)
    {
        var label = Command(parent, title, bounds, action, primary ? ViewMenuControls.Mint : new Color(.12f, .32f, .38f), 24);
        label.fontStyle = FontStyle.Bold;
        label.color = primary ? RailColor : Color.white;
        ((RectTransform)label.transform).anchoredPosition = new Vector2(20, 0);
        ((RectTransform)label.transform).sizeDelta = new Vector2(bounds.Width - 62, 56);
        Icon(label.transform.parent, icon, -bounds.Width * .5f + 38, 36, label.color);
        return label;
    }
}
