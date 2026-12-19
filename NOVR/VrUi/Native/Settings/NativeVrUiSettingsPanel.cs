using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NOVR.VrUi.Native;

public sealed class NativeVrUiSettingsPanel : MonoBehaviour
{
    private static readonly Color Navy = new Color32(12, 27, 39, 255);
    private static readonly Color Surface = new Color32(20, 42, 57, 255);
    private static readonly Color Control = new Color32(32, 65, 82, 255);
    private static readonly Color Track = new Color32(60, 95, 111, 255);
    private static readonly Color Mint = new Color32(80, 224, 191, 255);
    private static readonly Color Cyan = new Color32(175, 220, 233, 255);
    private static readonly Color Amber = new Color32(255, 196, 108, 255);
    private static readonly Color Warning = new Color32(76, 54, 35, 255);

    private RectTransform? _container;
    private Font _font = null!;
    private Button _mode = null!;
    private Text _modeLabel = null!, _status = null!, _restartHint = null!;
    private RectTransform _switchThumb = null!;
    private Button _restart = null!, _confirm = null!, _cancel = null!;
    private Action? _close, _recenter, _refreshPlacement;

    public void Initialize(RectTransform root, Action close, Action recenter)
    {
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _close = close;
        _recenter = recenter;
        _container = Rect("Native VR UI Settings", root, Vector2.zero, root.sizeDelta);
        // Catch clicks on the background during panel transitions. Decorative
        // graphics and labels inside the page never intercept a pointer.
        Panel("Background", _container, Vector2.zero, root.sizeDelta, Navy, true);
        Button("Main menu", _container, "‹   Main menu", new(-583, 397), new(214, 66), Control, Cyan, Close, 23);
        Label("Title", _container, "VR menu settings", new(-123, 397), new(620, 72), 42, Color.white, bold: true);
        Label("Save behavior", _container, "Changes save automatically", new(459, 397), new(462, 44), 22, Cyan, TextAnchor.MiddleRight);

        var placement = Panel("Placement", _container, new(-249, 0), new(882, 654), Surface);
        Label("Placement heading", placement, "Menu placement", new(-198, 268), new(400, 48), 30, Color.white, bold: true);
        Button("Reset", placement, "Reset placement", new(287, 268), new(222, 54), Control, Cyan, ResetDefaults, 21);
        Panel("Divider", placement, new(0, 220), new(796, 2), Control);
        var config = ModConfiguration.Instance;
        AddRange(placement, "Menu size", 154, config.NativeMenuScale, .75f, 2f, .05f, value => $"{value:0.00}×");
        AddRange(placement, "Distance from headset", 28, config.NativeMenuDistance, 1.5f, 6f, .1f, value => $"{value:0.0} m");
        AddRange(placement, "Height from eye level", -98, config.NativeMenuHeightOffset, -.25f, 1f, .05f,
            value => $"{value:+0.00;-0.00;0.00} m");
        Panel("Divider", placement, new(0, -191), new(796, 2), Control);
        Button("Recenter", placement, "Recenter menu", new(-239, -258), new(318, 78), Mint, Navy, Recenter, 26, true);
        Label("Recenter hint", placement, "Look where you want the menu.\nIt will move there in two seconds.",
            new(180, -258), new(436, 82), 22, Cyan);

        var mode = Panel("Menu style", _container, new(456, 175), new(468, 304), Surface);
        Label("Menu heading", mode, "Menu style", new(0, 96), new(394, 48), 30, Color.white, bold: true);
        Label("Menu choice", mode, "NOVR menus", new(-76, 20), new(242, 54), 24, Color.white);
        _mode = Button("Menu switch", mode, "On", new(131, 20), new(132, 62), Mint, Navy, ToggleNativeUi, 22, true);
        _modeLabel = _mode.GetComponentInChildren<Text>();
        _modeLabel.rectTransform.sizeDelta = new Vector2(70, 54);
        _switchThumb = Panel("Switch thumb", _mode.transform, new(35, 0), new(40, 40), Navy);
        Label("Menu hint", mode, "Turn off for the game’s menus.\nChoose VR UI ON there to return.",
            new(0, -77), new(394, 86), 21, Cyan);

        var desktop = Panel("Desktop mode", _container, new(456, -175), new(468, 304), Surface);
        Label("Desktop heading", desktop, "Play on desktop", new(0, 96), new(394, 48), 30, Color.white, bold: true);
        _restartHint = Label("Restart hint", desktop, "", new(0, 20), new(394, 86), 21, Cyan);
        _restart = Button("Desktop restart", desktop, "Restart without VR", new(0, -78), new(394, 68), Warning, Amber,
            () => SetConfirmation(true), 23, true);
        // The centre of the first button falls in the gap between the two
        // choices, so a second click there cannot confirm a restart.
        _cancel = Button("Cancel restart", desktop, "Cancel", new(-104, -78), new(186, 68), Control, Cyan,
            () => SetConfirmation(false), 22);
        _confirm = Button("Confirm restart", desktop, "Confirm restart", new(104, -78), new(186, 68), Amber, Navy,
            RestartWithoutVr, 21, true);
        _status = Label("Status", _container, "", new(0, -398), new(1380, 92), 23, Cyan, TextAnchor.MiddleCenter);
        LayerHelper.SetLayerRecursive(_container, LayerHelper.GetVrUiLayer());
        Refresh();
        NativePanelTransition.SetVisible(_container, false, instant: true);
    }

    public void SetVisible(bool visible)
    {
        if (_container == null)
            return;
        if (visible)
            Refresh();
        else
            SetConfirmation(false);
        NativePanelTransition.SetVisible(_container, visible);
    }

    // Whole steps keep dragging and the fine controls on the same scale.
    // Refreshing the visual position must never rewrite the saved preference.
    private void AddRange(RectTransform parent, string name, float y, ConfigEntry<float> setting,
        float min, float max, float step, Func<float, string> format)
    {
        var row = Rect(name, parent, new(0, y), new(796, 112));
        Label(name + " label", row, name, new(-148, 29), new(500, 42), 24, Color.white);
        var value = Label(name + " value", row, "", new(290, 29), new(216, 42), 26, Mint, TextAnchor.MiddleRight, true);
        var bar = Panel(name + " slider", row, new(0, -26), new(632, 58), Surface, true);
        var track = Panel("Track", bar, Vector2.zero, new(600, 10), Track);
        var fill = Panel("Fill", track, Vector2.zero, Vector2.zero, Mint);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        var travel = Rect("Travel", bar, Vector2.zero, new(600, 38));
        var thumb = Panel("Handle", travel, Vector2.zero, new(24, 0), Color.white);
        var slider = bar.gameObject.AddComponent<Slider>();
        slider.wholeNumbers = true;
        slider.minValue = 0;
        slider.maxValue = Mathf.Round((max - min) / step);
        slider.handleRect = thumb;
        slider.fillRect = fill;
        slider.targetGraphic = thumb.GetComponent<Image>();

        void Change(float position)
        {
            if (float.IsNaN(position) || float.IsInfinity(position))
                return;
            var next = Mathf.Clamp(min + Mathf.Round(position) * step, min, max);
            if (Math.Abs(setting.Value - next) < .00001f)
                return;
            setting.Value = next;
            SaveAndRefresh();
        }
        var less = Button(name + " less", row, "−", new(-367, -26), new(62, 58), Control, Cyan,
            () => Change(slider.value - 1), 32);
        var more = Button(name + " more", row, "+", new(367, -26), new(62, 58), Control, Cyan,
            () => Change(slider.value + 1), 32);
        slider.onValueChanged.AddListener(Change);
        _refreshPlacement += () =>
        {
            slider.SetValueWithoutNotify((setting.Value - min) / step);
            value.text = format(setting.Value);
            less.interactable = slider.value > slider.minValue;
            more.interactable = slider.value < slider.maxValue;
        };
    }

    private void Refresh(string status = "")
    {
        SetConfirmation(false);
        _refreshPlacement?.Invoke();
        var enabled = ModConfiguration.Instance.EnableNativeMenuUi.Value;
        NativeButtonFeedback.SetNormalColor(_mode, enabled ? Mint : Control);
        _modeLabel.text = enabled ? "On" : "Off";
        _modeLabel.color = enabled ? Navy : Color.white;
        _modeLabel.rectTransform.anchoredPosition = new Vector2(enabled ? -23 : 23, 0);
        _switchThumb.anchoredPosition = new Vector2(enabled ? 35 : -35, 0);
        _switchThumb.GetComponent<Image>()!.color = enabled ? Navy : Cyan;
        _status.text = status;
        _status.color = Mint;
    }

    private void SaveAndRefresh(string status = "")
    {
        ModConfiguration.Instance.Config.Save();
        Refresh(status);
    }

    private void ResetDefaults()
    {
        var config = ModConfiguration.Instance;
        config.NativeMenuScale.Value = 1.25f;
        config.NativeMenuDistance.Value = 3f;
        config.NativeMenuHeightOffset.Value = 0;
        SaveAndRefresh("Menu placement reset.");
    }

    private void ToggleNativeUi()
    {
        var setting = ModConfiguration.Instance.EnableNativeMenuUi;
        setting.Value = !setting.Value;
        SaveAndRefresh();
    }

    private void Recenter()
    {
        SetConfirmation(false);
        _recenter?.Invoke();
    }

    private void SetConfirmation(bool armed)
    {
        _restart.gameObject.SetActive(!armed);
        _confirm.gameObject.SetActive(armed);
        _cancel.gameObject.SetActive(armed);
        _restartHint.text = armed ? "Close the game now and restart without VR?" :
            "This closes the game and starts it again on your monitor.";
        _restartHint.color = armed ? Amber : Cyan;
        _status.text = "";
    }

    private void RestartWithoutVr()
    {
        if (!_confirm.gameObject.activeInHierarchy)
            return;
        SetConfirmation(false);
        var error = Compatibility.VrModeRestart.Restart(flat: true);
        _status.text = error ?? "Restarting without VR…";
        _status.color = error == null ? Mint : Amber;
    }

    private void Close()
    {
        SetConfirmation(false);
        _close?.Invoke();
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 point, Vector2 size)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = point;
        return rect;
    }

    private static RectTransform Panel(string name, Transform parent, Vector2 point, Vector2 size, Color color, bool target = false)
    {
        var rect = Rect(name, parent, point, size);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = target;
        return rect;
    }

    private Text Label(string name, Transform parent, string content, Vector2 point, Vector2 size, int fontSize,
        Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
    {
        var label = Rect(name, parent, point, size).gameObject.AddComponent<Text>();
        label.font = _font;
        label.text = content;
        label.fontSize = fontSize;
        label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        label.alignment = align;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }

    private Button Button(string name, Transform parent, string caption, Vector2 point, Vector2 size,
        Color color, Color text, UnityAction action, int fontSize, bool bold = false)
    {
        var rect = Panel(name, parent, point, size, color, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(action);
        NativeButtonFeedback.Configure(button, color);
        Label(name + " text", rect, caption, Vector2.zero, size, fontSize, text, TextAnchor.MiddleCenter, bold);
        return button;
    }
}
