using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOVR.VrUi.Native;

public sealed class NativeButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    private static readonly Color DefaultDisabledColor = new(0.16f, 0.18f, 0.19f, 0.55f);

    private Selectable? _control;
    private Outline? _outline;
    private bool _hovered;
    private bool _pressed;

    public static void Configure(Button button, Color normalColor, Color? disabledColor = null)
    {
        button.transition = Selectable.Transition.ColorTint;
        var colors = button.colors;
        colors.normalColor = normalColor;
        colors.highlightedColor = Brighten(normalColor, 0.22f);
        colors.pressedColor = Darken(normalColor, 0.24f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = disabledColor ?? DefaultDisabledColor;
        colors.colorMultiplier = 1.08f;
        colors.fadeDuration = 0.06f;
        button.colors = colors;

        if (button.targetGraphic != null)
        {
            // ColorTint already multiplies the CanvasRenderer color. Tinting
            // the Image too squares dark theme colors and hides button edges.
            button.targetGraphic.color = Color.white;
        }

        Highlight(button);
    }

    // The entire row receives a trigger hit. Outline the same bounds for
    // sliders and switches without retinting their thumb or changing layout.
    internal static void Highlight(Selectable control)
    {
        var feedback = control.GetComponent<NativeButtonFeedback>() ??
                       control.gameObject.AddComponent<NativeButtonFeedback>();
        feedback.Bind(control);
    }

    public static void SetNormalColor(Button button, Color normalColor, Color? disabledColor = null)
    {
        Configure(button, normalColor, disabledColor);
    }

    private static Color Brighten(Color color, float amount)
    {
        return Color.Lerp(color, Color.white, amount);
    }

    private static Color Darken(Color color, float amount)
    {
        return Color.Lerp(color, Color.black, amount);
    }

    private void Awake()
    {
        Bind(GetComponent<Selectable>());
    }

    private void OnDisable()
    {
        _hovered = _pressed = false;
        if (_outline != null)
            _outline.enabled = false;
    }

    private void Bind(Selectable? control)
    {
        _control = control;
        if (_outline == null)
        {
            _outline = gameObject.GetComponent<Outline>() ?? gameObject.AddComponent<Outline>();
            _outline.effectDistance = new Vector2(2f, -2f);
        }
        Refresh();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        Refresh();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        Refresh();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _pressed = true;
        Refresh();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _pressed = false;
        Refresh();
    }

    private void Update()
    {
        if (_hovered)
            Refresh();
    }

    private void Refresh()
    {
        if (_outline == null)
            return;
        // The pointer intersects the button's RectTransform directly. A
        // scale animation there can turn a stationary edge press into a miss.
        var active = _hovered && _control != null && _control.isActiveAndEnabled && _control.IsInteractable();
        if (_outline.enabled != active)
            _outline.enabled = active;
        if (active)
        {
            var alpha = _pressed ? .85f : .34f;
            if (_outline.effectColor.a != alpha)
                _outline.effectColor = new Color(1f, 1f, 1f, alpha);
        }
    }
}
