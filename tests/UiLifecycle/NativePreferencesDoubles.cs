// Only the panel's Unity controls and persistent configuration are doubled.
// Restart requests are counted here and can never open a game process.
namespace UnityEngine
{
    public readonly record struct Color(float r, float g, float b, float a)
    {
        public static Color white => new(1, 1, 1, 1);
    }
    public readonly record struct Color32(byte r, byte g, byte b, byte a)
    {
        public static implicit operator Color(Color32 c) => new(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
    }
    public enum TextAnchor { MiddleCenter, MiddleRight, MiddleLeft }
    public enum FontStyle { Normal, Bold }
    public sealed class Font { }
    public static class Resources
    {
        public static T GetBuiltinResource<T>(string name) where T : new() =>
            name == "LegacyRuntime.ttf" ? new T() : throw new ArgumentException(name);
    }
}
namespace UnityEngine.Events
{
    public delegate void UnityAction();
}
namespace UnityEngine.UI
{
    public class Graphic : Component
    {
        public Color color;
        public bool raycastTarget = true;
        public RectTransform rectTransform => transform;
    }
    public sealed class Image : Graphic { }
    public sealed class Text : Graphic
    {
        public Font font = null!;
        public string text = "";
        public int fontSize;
        public FontStyle fontStyle;
        public TextAnchor alignment;
    }
    public sealed class Button : Component
    {
        public bool interactable = true;
        public Graphic? targetGraphic;
        public readonly Click onClick = new();
        public sealed class Click
        {
            private event Events.UnityAction? Action;
            public void AddListener(Events.UnityAction action) => Action += action;
            public void Invoke() => Action?.Invoke();
        }
    }
    public sealed class Slider : Component
    {
        public float minValue, maxValue;
        public bool wholeNumbers;
        public Graphic? targetGraphic;
        public RectTransform handleRect = null!, fillRect = null!;
        public float value { get; private set; }
        public readonly Changed onValueChanged = new();
        public sealed class Changed
        {
            private event Action<float>? Action;
            public void AddListener(Action<float> action) => Action += action;
            public void Invoke(float position) => Action?.Invoke(position);
        }
        public void SetValueWithoutNotify(float position) =>
            value = Math.Clamp(wholeNumbers ? MathF.Round(position) : position, minValue, maxValue);
        public void Drag(float position)
        {
            SetValueWithoutNotify(position);
            onValueChanged.Invoke(value);
        }
    }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T>(T value) { public T Value = value; }
}
namespace NOVR
{
    using BepInEx.Configuration;
    public sealed class ModConfiguration
    {
        public static readonly ModConfiguration Instance = new();
        public readonly ConfigEntry<bool> EnableNativeMenuUi = new(true);
        public readonly ConfigEntry<float> NativeMenuScale = new(1.25f), NativeMenuDistance = new(3f), NativeMenuHeightOffset = new(0);
        public readonly File Config = new();
        public sealed class File
        {
            public int Saves;
            public void Save() => Saves++;
        }
    }
    public static class LayerHelper
    {
        public static int GetVrUiLayer() => 30;
        public static void SetLayerRecursive(UnityEngine.Transform root, int layer) { }
    }
}
namespace NOVR.Compatibility
{
    public static class VrModeRestart
    {
        public static int Requests;
        public static string? Restart(bool flat)
        {
            if (!flat) throw new InvalidOperationException("Expected a desktop restart");
            Requests++;
            return "Restart unavailable";
        }
    }
}
namespace NOVR.VrUi.Native
{
    public static class NativeButtonFeedback
    {
        public static void Configure(UnityEngine.UI.Button button, UnityEngine.Color color) => button.targetGraphic!.color = color;
        public static void SetNormalColor(UnityEngine.UI.Button button, UnityEngine.Color color) => Configure(button, color);
    }
}
