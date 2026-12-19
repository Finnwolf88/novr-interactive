using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.SpecialBehavior;

// A transient caption and a thin fill line, drawn in the same HUD plane as
// the instruments. No window, input target or extra world-space canvas.
internal sealed class HudStartupReadout
{
    private readonly TextMeshProUGUI _label;
    private readonly Image _line;
    private readonly string[] _titles;
    private readonly RawImage? _compass;
    private int _slot = -1;

    internal HudStartupReadout(Transform center, HUDAppManager instruments, List<(Type Type, string Name)> order)
    {
        _titles = new string[order.Count];
        for (var i = 0; i < order.Count; i++)
        {
            var name = order[i].Name.Replace("(Clone)", "").Replace("Physical", "").Replace('_', ' ');
            name = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
            _titles[i] = $"[{i + 1:00}/{order.Count:00}] {name.ToUpperInvariant()}";
        }

        _compass = center.Find("compass")?.GetComponent<RawImage>();
        var go = new GameObject("NOVR instrument startup", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = center.gameObject.layer;
        go.transform.SetParent(center, false);
        go.SetActive(false);
        _label = go.GetComponent<TextMeshProUGUI>();
        var source = instruments.GetComponentInChildren<TextMeshProUGUI>(true);
        if (source != null) _label.font = source.font;
        _label.rectTransform.sizeDelta = new Vector2(300f, 22f);
        _label.rectTransform.anchoredPosition = new Vector2(0f, -76f);
        _label.fontSize = 12;
        _label.textWrappingMode = TextWrappingModes.NoWrap;
        _label.alignment = TextAlignmentOptions.Center;
        _label.raycastTarget = false;
        var line = new GameObject("Progress", typeof(RectTransform), typeof(Image));
        line.layer = go.layer;
        line.transform.SetParent(go.transform, false);
        _line = line.GetComponent<Image>();
        _line.rectTransform.sizeDelta = new Vector2(160f, 2f);
        _line.rectTransform.pivot = new Vector2(0, .5f);
        _line.rectTransform.anchoredPosition = new Vector2(-80f, -11f);
        _line.raycastTarget = false;
    }

    internal void Display(float amount, float progress)
    {
        if (amount <= 0 || _label == null) return;
        var index = Math.Min((int)(progress * _titles.Length), _titles.Length - 1);
        if (index != _slot)
        {
            _slot = index;
            _label.text = _titles[index];
        }
        var tint = _compass != null ? _compass.color : Color.green;
        tint.a *= ModConfiguration.Instance.InstrumentBrightness.Value;
        _label.color = _line.color = tint;
        _label.transform.localScale = Vector3.one * (amount *
            (ModConfiguration.Instance.FocusedFlightHud.Value ? Mathf.Clamp(ModConfiguration.Instance.FlightHudScale.Value * 1.8f, .8f, 1.25f) : 1f));
        _line.transform.localScale = new Vector3(progress, 1, 1);
        if (!_label.gameObject.activeSelf) _label.gameObject.SetActive(true);
    }

    internal void Release()
    {
        if (_label == null) return;
        _label.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(_label.gameObject);
    }
}
