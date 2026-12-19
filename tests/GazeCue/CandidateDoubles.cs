using System.Reflection;
using System.Reflection.Emit;
using UnityEngine.UI;
using UnityEngine;

namespace HarmonyLib
{
    // Exact field-ref lookup and attribute shapes only; no Harmony dispatcher.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class HarmonyPatch(Type type, string method) : Attribute
    {
        public Type Type => type; public string Method => method;
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPrefix : Attribute
    {
    }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public sealed class HarmonyPriority(int value) : Attribute { public int Value => value; }
    public static class Priority { public const int High = 600, Last = 0; }
    public static class AccessTools
    {
        public delegate ref TField FieldRef<T, TField>(T instance);
        public static FieldRef<T, TField> FieldRefAccess<T, TField>(string name)
        {
            var field = typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var method = new DynamicMethod("FixtureFieldRef", typeof(TField).MakeByRefType(), new[] { typeof(T) }, typeof(T), true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldflda, field);
            il.Emit(OpCodes.Ret);
            return (FieldRef<T, TField>)method.CreateDelegate(typeof(FieldRef<T, TField>));
        }
    }
}

public class Unit
{
    public bool disabled;
    public FactionHQ? NetworkHQ;
    public Vector3 Position;
    public int PositionReads;
    public GlobalPosition GlobalPosition() { PositionReads++; return new(Position); }
    public Radar? radar;
    public bool HasRadarEmission() => radar != null;
}
public sealed class Radar { public bool IsJammed() => false; }
public readonly record struct GlobalPosition(Vector3 Value)
{
    public Vector3 ToLocalPosition() => Value;
}
public sealed class GameAssets
{
    public static readonly GameAssets i = new();
    public readonly Sprite targetUnitSpriteJammed = new(), targetUnitSpriteFriendly = new();
}
public sealed class Aircraft : Unit
{
    public WeaponManager? weaponManager = new();
    public Cockpit? cockpit = new();
}
public sealed class Missile : Unit
{
}
public sealed class FactionHQ
{
    public Vector3? Known;
    public bool TryGetKnownPosition(Unit unit, out GlobalPosition value)
    {
        value = new(Known.GetValueOrDefault());
        return Known.HasValue;
    }
}
public enum FactionMode
{
    NoFaction = 0, Spectator = 1, Friendly = 2, Enemy = 4
}
public sealed class Cockpit
{
    public readonly Transform transform = new GameObject("Cockpit").transform;
    public Rigidbody? rb = new();
    public bool Detached;
    public bool IsDetached() => Detached;
}
public sealed class Rigidbody { public Vector3 linearVelocity; }
public sealed class FlightHud
{
    public bool LegacyHUDVisible = true;
    public Image velocityVector = new GameObject("Vector").AddComponent<Image>();
    public Aircraft? CurrentAircraft = new();
}
public sealed class WeaponStation
{
}
public sealed class WeaponManager
{
    public readonly List<Unit> Targets = new();
    public List<Unit> GetTargetList() => Targets;
    public WeaponStation? currentWeaponStation = new();
}
public sealed class HUDUnitMarker
{
    public Unit? unit;
    public bool selected;
    public Image? image;
    public Transform _transform = null!;
    public Sprite icon = new();
    public float timeCreated;
    public Color color;
    public bool hidden, flashing, outdated, fresh;
    public void UpdatePosition(FactionHQ hq, GlobalPosition position, Vector3 forward) => throw new NotSupportedException();
    // Native scoring boundary: the game's threat, range and designator-distance
    // formula is its own; here a marker reports a set score and what it was asked with.
    public float Priority = 1;
    public readonly List<(Aircraft? aircraft, Vector3 designator, WeaponStation? station)> Assessed = new();
    public float AssessPriority(Aircraft? aircraft, GameObject targetDesignator, WeaponStation? weaponStation)
    {
        Assessed.Add((aircraft, targetDesignator.transform.position, weaponStation));
        return Priority;
    }
}
public static class BootHandler
{
    public static bool IsBooting;
}
public sealed class CombatHUD
{
    public bool isActiveAndEnabled = true;
    public bool drawUnitMarkers = true;
    public Aircraft? aircraft = new();
    public Image targetDesignator = null!;
    public Transform iconLayer = null!, targetArrowTail = null!;
    public Image targetArrow = null!;
    public TMPro.TextMeshProUGUI targetInfo = null!, targetText = null!;
    private readonly List<HUDUnitMarker> markers = new();
    public readonly List<Unit> Targets = new();
    public void Add(params HUDUnitMarker[] values) => markers.AddRange(values);
    public List<Unit> GetTargetList() => Targets;
    public readonly List<Unit> SelectedCalls = new();
    public int PhysicalScores;
    private float AssessUnitPriority(Unit unit, Vector3 aim, Vector2 screen)
    {
        PhysicalScores++;
        return screen.x;
    }
    // Native endpoint boundary: preserve its immediate marker + manager state,
    // but do not simulate native sound, map icons or networking.
    public void SelectUnit(Unit? unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        SelectedCalls.Add(unit);
        markers.First(marker => marker.unit == unit).selected = true;
        aircraft!.weaponManager!.Targets.Insert(0, unit);
    }
}
public sealed class TargetListSelector
{
    public readonly HashSet<Unit> Excluded = new();
    public int CheckExclusionsCalls;
    public bool CheckExclusions(Unit unit)
    {
        CheckExclusionsCalls++;
        return Excluded.Contains(unit);
    }
}
public static class SceneSingleton<T> where T : class
{
    public static T? i;
}
public static class GameManager
{
    public static bool flightControlsEnabled = true;
    public static Mapper? controlMapper;
    public static readonly Player playerInput = new();
}
public class Player { public bool GetButton(string action) => false; }
public class Mapper { public bool isOpen; }
public enum CursorFlags { GameMenu }
public static class CursorManager { public static bool GetFlag(CursorFlags flags) => false; }
public class RadialMenuMain { public static bool IsInUse() => false; }

public enum CameraMode
{
    cockpit, orbit
}
public static class CameraStateManager
{
    public static CameraMode cameraMode = CameraMode.cockpit;
}
public static class DynamicMap
{
    public static bool mapMaximized;
    // Native faction classification boundary: the local HQ's allies are
    // friendly, anything else with a faction is an enemy.
    public static readonly HashSet<FactionHQ> FriendlyFactions = new();
    public static int GetFactionModeCalls;
    public static FactionMode GetFactionMode(FactionHQ? hq)
    {
        GetFactionModeCalls++;
        return hq == null ? FactionMode.NoFaction : FriendlyFactions.Contains(hq) ? FactionMode.Friendly : FactionMode.Enemy;
    }
}
namespace UnityEngine.XR
{
    public static class XRSettings
    {
        public static bool enabled = true;
    }
}
namespace NOVR
{
    public static class APIBus
    {
        public static Camera? MainCamera, CockpitHudCamera;
    }
}
namespace NOVR.VrUi
{
    public static class WristMenu { public static bool IsOpen; }
    public class NOUIManager
    {
        public static NOUIManager? I = new();
    }
}
namespace NOVR.VrUi.SpecialBehavior
{
    public enum HudElementKind { Marker }
    public static class HudElementStyle
    {
        public static void Add(Image image, HudElementKind kind) { }
    }
    public class UIRenderedCanvasBehavior : MonoBehaviour
    {
    }
}
namespace NOVR.MotionControls
{
    public static class CockpitLayout { public static bool Active; }
    public class ControllerActions
    {
        public static ControllerActions? Instance;
        public bool TargetSelecting;
    }
    public static class FlightControlMath
    {
        public static bool IsFinite(float value) => float.IsFinite(value);
    }
}

namespace NOVR.VrCamera
{
    internal static class VrCameraZoom { internal static float CurrentFactor = 1; }
}
namespace TMPro
{
    public class TMP_Text : Behaviour { }
    public sealed class TextMeshProUGUI : TMP_Text { }
}
