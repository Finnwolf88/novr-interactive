using System.Text;

namespace TMPro
{
    public enum TextAlignmentOptions { TopLeft }
    public enum TextWrappingModes { NoWrap, Normal }
    public enum TextOverflowModes { Ellipsis }
    public class TMP_Text : UnityEngine.UI.Graphic
    {
        private string _text = "", _backing = "";
        private bool _dirty;
        public int Reads;
        public string text
        {
            get
            {
                Reads++;
                // Installed TMP getter consumes dirty backing text without
                // assigning its serialized string. This reproduces the bug.
                if (_dirty) { _dirty = false; return _backing; }
                return _text;
            }
            set { _dirty = false; _text = value; }
        }
        public void SetText(StringBuilder value) { _backing = value.ToString(); _dirty = true; }
        public object? font, fontSharedMaterial;
        public float fontSize;
        public int maxVisibleLines;
        public bool richText; public TextWrappingModes textWrappingMode;
        public TextAlignmentOptions alignment;
        public TextOverflowModes overflowMode;
    }
    public sealed class TextMeshProUGUI : TMP_Text { }
}
namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string method) { }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPostfix : Attribute { }
}
public sealed class MessageFeed { public bool NoText { get; set; } }
namespace NOVR.VrUi.SpecialBehavior
{
    internal static class HudWidgetProfiles
    {
        internal static readonly Dictionary<string, HudWidgetPose> FactoryDefaults = new() { ["feed"] = new(true, 1, .12f, 1) };
        internal static float SanitizeTextScale(float value) => float.IsFinite(value) ? Math.Clamp(value, .65f, 1.5f) : 1;
    }
}

// The alert component gets MessageUI directly from this scene. The boundary
// deliberately provides no missile or radar replacement API.
public static class SceneSingleton<T> where T : class { public static T? i; }
public sealed class MessageUI
{
    public TMPro.TextMeshProUGUI killFeedText = null!, messageText = null!;
    public ChatBox chat = null!;
    public MessageFeed messageFeed = new();
    public UnityEngine.UI.Image backgroundImage = null!;
}
public sealed class ChatBox : UnityEngine.MonoBehaviour { }
public enum GameState { SinglePlayer, Multiplayer, Menu }
public enum CameraMode { cockpit, orbit, free, chase, tv }
public sealed class CameraStateManager
{
    public static CameraMode cameraMode;
    public Aircraft? followingUnit;
}
public sealed class Aircraft
{
    public bool disabled, Ejected;
    public Pilot[] pilots = { new() };
    public Cockpit cockpit = new();
    public bool HasEjected() => Ejected;
}
public sealed class Cockpit { public bool IsDetached() => false; }
public sealed class Pilot { public bool dead, ejected; }
public sealed class ControlMapper { public bool isOpen; }
public static class GameManager
{
    public static GameState gameState;
    public static bool flightControlsEnabled = true;
    public static Aircraft? Local;
    public static ControlMapper? controlMapper;
    public static bool GetLocalAircraft(out Aircraft? aircraft) => (aircraft = Local) != null;
}
public enum CursorFlags { GameMenu }
public static class CursorManager { public static bool GetFlag(CursorFlags flag) => false; }
public static class PlayerSettings { public static bool cinematicMode; }
namespace UnityEngine
{
    public static class Application
    {
        public static event Action? onBeforeRender;
        public static void Render() => onBeforeRender?.Invoke();
    }
}
namespace NOVR
{
    public static class LayerHelper
    {
        public static int GetVrUiLayer() => 5;
        public static void SetLayerRecursive(UnityEngine.Transform root, int layer) => root.gameObject.layer = layer;
    }
}
namespace NOVR.MotionControls
{
    public static class NativeRadialMenuState { public static bool IsBlockingInput; }
}
namespace NOVR.VrUi
{
    public sealed class NOUIManager { public static NOUIManager? I = new(); }
}
namespace NOVR.VrUi.SpecialBehavior
{
    internal sealed class CockpitAlertSettings
    {
        internal Setting<bool> Feed = new(true);
        internal Setting<float> Scale = new(1);
    }
    internal readonly record struct HudWidgetPose(bool Visible, float TextScale, float Background, float Opacity);
}

namespace NOVR.VrUi { public static class WristMenu { public static bool IsOpen; } }
