// The native DynamicMap.MapControls hook is exercised by calling the same
// prefix, input postfixes and finalizer used while the game samples its map.
using UnityEngine;
using UnityEngine.UI;

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type target, string member, Type[]? arguments = null) { }
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
}
namespace UnityEngine
{
    public enum KeyCode { LeftShift }
    public static class Input
    {
        public static bool GetMouseButtonDown(int button) => false;
        public static bool GetKey(KeyCode key) => false;
    }
}
namespace NOVR.VrUi.SpecialBehavior
{
    internal static class CockpitMapNavigation { public static bool TrySetZoom(DynamicMap map, float zoom) => false; }
    internal static class CockpitMapWidget { public static bool Owns(Transform root) => false; }
}
namespace NOVR.MotionControls
{
    internal static class ControllerActions { internal static bool MapAccessAvailable = true; }
}
public enum FactionMode { Friendly, Enemy }
public static class GameplayUI { public static bool GameIsPaused; }
public class MapIcon : Behaviour { }
public sealed class UnitMapIcon : MapIcon
{
    public Unit unit = null!;
    public void ClickIcon() { }
}
public class Unit { public FactionMode NetworkHQ; public bool disabled; }
public interface ICommandable { object? UnitCommand { get; } }
public sealed class Vehicle : Unit, ICommandable { public object? UnitCommand { get; set; } = new(); }
public sealed class DynamicMap : Behaviour
{
    public static bool mapMaximized;
    public Image mapBackground = null!;
    public GameObject mapImage = null!;
    public Transform mapScaleCenter = null!;
    public readonly List<MapIcon> selectedIcons = new();
    public static FactionMode GetFactionMode(FactionMode mode) => mode;
    private float _zoom = 2;
    public float GetZoomLevel() => _zoom;
    public void SetZoomLevel(float zoom) => _zoom = zoom;
}
