// Bounded Unity hierarchy/lifecycle doubles; run the actual source adapter.
// These checks do not simulate rendering, native game events or a VR headset.
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        internal bool Dead;
        public static bool operator ==(Object? a, Object? b) =>
            ReferenceEquals(a, b) || (a is null || a.Dead) && (b is null || b.Dead);
        public static bool operator !=(Object? a, Object? b) => !(a == b);
        public override bool Equals(object? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object? value)
        {
            if (value == null)
                return;
            if (value is GameObject go)
            {
                foreach (var child in go.transform.Children.ToArray())
                    Destroy(child.gameObject);
                foreach (var component in go.Components)
                    component.Dead = true;
                go.transform.SetParent(null, false);
            }
            value!.Dead = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject = null!;
        public Transform transform => gameObject.transform;
        // In the engine, reading a name copies a string out of native memory.
        public static int NameReads;
        public string name
        {
            get
            {
                NameReads++;
                return gameObject.name;
            }
        }
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public T GetComponentInParent<T>() where T : Component
        {
            for (var node = transform; node != null; node = node.parent)
                if (node.GetComponent<T>() is { } found)
                    return found;
            return null!;
        }
        // Every object a hierarchy search visited and what it was looking for,
        // so checks can tell which parts of the HUD each search walked.
        public static readonly List<(GameObject Object, Type Wanted)> Visited = new();
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : Component
        {
            void Visit(Transform root)
            {
                if (!includeInactive && !root.gameObject.activeInHierarchy)
                    return;
                Visited.Add((root.gameObject, typeof(T)));
                results.AddRange(root.gameObject.Components.OfType<T>().Where(x => !x.Dead));
                foreach (var child in root.Children)
                    Visit(child);
            }
            Visit(transform);
        }
        public void GetComponents<T>(List<T> results) where T : Component
        {
            results.Clear();
            results.AddRange(gameObject.Components.OfType<T>().Where(x => !x.Dead));
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component
        {
            var found = new List<T>();
            GetComponentsInChildren(includeInactive, found);
            return found.FirstOrDefault()!;
        }
    }
    public class MonoBehaviour : Component
    {
        public bool isActiveAndEnabled => gameObject.activeInHierarchy;
    }
    public sealed class GameObject : Object
    {
        internal readonly List<Component> Components = new();
        public readonly RectTransform transform;
        public string name;
        public int layer;
        public bool activeSelf = true, FailNextCanvasGroup;
        public bool activeInHierarchy => !Dead && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public GameObject(string name, params Type[] types)
        {
            this.name = name;
            transform = new RectTransform { gameObject = this };
            Components.Add(transform);
            foreach (var type in types)
                if (type != typeof(RectTransform))
                    Add(type);
        }
        public T GetComponent<T>() where T : Component => Components.OfType<T>().FirstOrDefault(x => !x.Dead)!;
        public T AddComponent<T>() where T : Component, new() => (T)Add(typeof(T));
        private Component Add(Type type)
        {
            if (type == typeof(CanvasGroup) && GetComponent<CanvasGroup>() != null)
                throw new InvalidOperationException("Unity rejects duplicate CanvasGroups");
            if (type == typeof(CanvasGroup) && FailNextCanvasGroup)
            {
                FailNextCanvasGroup = false;
                throw new InvalidOperationException("synthetic attach failure");
            }
            var component = (Component)Activator.CreateInstance(type)!;
            component.gameObject = this;
            Components.Add(component);
            if (component is UnityEngine.UI.Graphic && GetComponent<CanvasRenderer>() == null)
                AddComponent<CanvasRenderer>();
            type.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(component, null);
            return component;
        }
        public void SetActive(bool active) => activeSelf = active;
    }
    public class Transform : Component
    {
        internal readonly List<Transform> Children = new();
        public Transform parent = null!;
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public int childCount => Children.Count;
        public Transform GetChild(int index) => Children[index];
        public Transform? Find(string name) => Children.FirstOrDefault(child => child.name == name);
        public void SetParent(Transform? next, bool worldPositionStays)
        {
            parent?.Children.Remove(this);
            parent = next!;
            next?.Children.Add(this);
        }
        public int GetSiblingIndex() => parent?.Children.IndexOf(this) ?? 0;
        public void SetSiblingIndex(int index)
        {
            if (parent == null)
                return;
            parent.Children.Remove(this);
            parent.Children.Insert(Math.Clamp(index, 0, parent.Children.Count), this);
        }
        public bool IsChildOf(Transform ancestor)
        {
            for (var node = parent; node != null; node = node.parent)
                if (node == ancestor)
                    return true;
            return false;
        }
        private Vector3 Offset => this is RectTransform rect && parent is RectTransform p
            ? (Vector3)(p.rect.min + p.rect.size * rect.anchorMin) : Vector3.zero;
        public Vector3 TransformPoint(Vector3 point)
        {
            var result = localPosition + Offset + localRotation.Rotate(point * localScale);
            return parent == null ? result : parent.TransformPoint(result);
        }
        public Vector3 InverseTransformPoint(Vector3 point)
        {
            if (parent != null)
                point = parent.InverseTransformPoint(point);
            return localRotation.InverseRotate(point - localPosition - Offset) / localScale;
        }
    }
    public sealed class RectTransform : Transform
    {
        public Vector2 anchoredPosition;
        public Vector2 anchorMin = new(.5f, .5f), anchorMax = new(.5f, .5f), pivot = new(.5f, .5f), sizeDelta = new(100, 100);
        public Rect rect => new(-pivot * sizeDelta, sizeDelta);
        public void GetWorldCorners(Vector3[] corners)
        {
            var min = rect.min;
            var max = min + rect.size;
            corners[0] = TransformPoint(new Vector3(min.x, min.y, 0));
            corners[1] = TransformPoint(new Vector3(min.x, max.y, 0));
            corners[2] = TransformPoint(new Vector3(max.x, max.y, 0));
            corners[3] = TransformPoint(new Vector3(max.x, min.y, 0));
        }
    }
    public sealed class CanvasGroup : Component
    {
        public float alpha = 1; public bool interactable = true, blocksRaycasts = true;
    }
    public sealed class CanvasRenderer : Component
    {
        public bool cull;
    }
    public sealed class Canvas : Component
    {
        public static event Action? willRenderCanvases; public static void Render() => willRenderCanvases?.Invoke();
    }
    public readonly record struct Vector2(float x, float y)
    {
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a) => new(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, Vector2 b) => new(a.x * b.x, a.y * b.y);
        public static implicit operator Vector3(Vector2 a) => new(a.x, a.y, 0);
    }
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 zero => new(0, 0, 0);
        public static Vector3 one => new(1, 1, 1);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float f) => new(a.x * f, a.y * f, a.z * f);
        public static Vector3 operator *(Vector3 a, Vector3 b) => new(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 operator /(Vector3 a, Vector3 b) => new(a.x / b.x, a.y / b.y, a.z / b.z);
    }
    public readonly record struct Quaternion(float x, float y, float z, float w)
    {
        public static Quaternion identity => new(0, 0, 0, 1);
        public static Quaternion EulerZ(float degrees)
        {
            var half = degrees * MathF.PI / 360;
            return new(0, 0, MathF.Sin(half), MathF.Cos(half));
        }
        internal Vector3 Rotate(Vector3 point)
        {
            var p = System.Numerics.Vector3.Transform(new(point.x, point.y, point.z), new System.Numerics.Quaternion(x, y, z, w));
            return new(p.X, p.Y, p.Z);
        }
        internal Vector3 InverseRotate(Vector3 point)
        {
            var q = System.Numerics.Quaternion.Inverse(new(x, y, z, w));
            var p = System.Numerics.Vector3.Transform(new(point.x, point.y, point.z), q);
            return new(p.X, p.Y, p.Z);
        }
    }
    public readonly record struct Rect(Vector2 min, Vector2 size)
    {
        public Vector2 center => min + size * new Vector2(.5f, .5f);
        public float width => size.x; public float height => size.y;
        public float xMax => min.x + size.x; public float yMax => min.y + size.y;
    }
    public static class Mathf
    {
        public const float Deg2Rad = MathF.PI / 180f;
        public static float Sin(float value) => MathF.Sin(value);
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static int Clamp(int a, int min, int max) => Math.Clamp(a, min, max);
        public static int RoundToInt(float n) => (int)MathF.Round(n);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Abs(float value) => Math.Abs(value);
        public static float Sqrt(float value) => MathF.Sqrt(value);
    }
    public sealed class Sprite : Object { }
    public record struct Color(float r, float g, float b, float a)
    {
        public static readonly Color red = new(1,0,0,1), green = new(0,1,0,1), gray = new(.5f,.5f,.5f,1);
    }
    public static class Time
    {
        public static float unscaledTime;
    }
    public static class Debug
    {
        public static int Warnings; public static void LogWarning(string message) => Warnings++;
    }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DefaultExecutionOrder(int order) : Attribute
    {
        public int Order => order;
    }
}
namespace UnityEngine.UI
{
    public class Graphic : UnityEngine.Component
    {
        public bool enabled = true, raycastTarget = true;
        public UnityEngine.Color color = new(1, 1, 1, 1);
        public UnityEngine.RectTransform rectTransform => (UnityEngine.RectTransform)transform;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
        public UnityEngine.CanvasRenderer canvasRenderer => GetComponent<UnityEngine.CanvasRenderer>();
        public void SetVerticesDirty()
        {
        }
    }
    public sealed class Image : Graphic
    {
        public UnityEngine.Sprite? sprite;
    }
    public sealed class Text : Graphic
    {
        public string text = "";
        public int fontSize = 12;
    }
}
namespace TMPro
{
    public sealed class TextMeshProUGUI : UnityEngine.UI.Graphic
    {
        public string text = "";
    }
}
namespace UnityEngine.XR
{
    public static class XRSettings
    {
        public static bool enabled = true;
    }
}
public sealed class Aircraft : UnityEngine.Object
{
    public WeaponManager weaponManager = new();
    public CountermeasureManager countermeasureManager = new();
    public PowerSupply? Power = new();
    public PowerSupply? GetPowerSupply() => Power;
}
public sealed class FlightHud : UnityEngine.MonoBehaviour
{
    public UnityEngine.Transform HMDCenter = null!;
    public UnityEngine.Transform HUDCenter = null!;
    public UnityEngine.Transform GetHUDCenter() => HUDCenter;
}
public sealed class WeaponStatus : UnityEngine.MonoBehaviour { }
public sealed class ChargeIndicator : UnityEngine.MonoBehaviour { }
public sealed class NozzleGauge : UnityEngine.MonoBehaviour { }
public sealed class StatusDisplay : UnityEngine.MonoBehaviour { }
public sealed class AircraftActionsReport : UnityEngine.MonoBehaviour { }
public sealed class AirbaseOverlay : UnityEngine.MonoBehaviour { }
public static class SceneSingleton<T>
{
    public static T? i;
}
public static class GameManager
{
    public static Aircraft? Aircraft;
    public static bool GetLocalAircraft(out Aircraft aircraft)
    {
        aircraft = Aircraft!;
        return aircraft != null;
    }
}
namespace NOVR.VrUi.SpecialBehavior
{
    internal sealed class CockpitHudWidgets
    {
        internal static CockpitHudWidgets Instance = new();
        internal bool Available = true;
        internal bool Visible;
        internal CockpitHudWidgets GetPose(string id) => this;
        internal static Aircraft? CurrentAircraft;
        internal static readonly Dictionary<string, UnityEngine.RectTransform> Slots = new();
        internal static readonly Dictionary<string, bool> Content = new();
        internal static bool TryGetContent(string id, out UnityEngine.RectTransform content) => Slots.TryGetValue(id, out content!);
        internal static void SetHasContent(string id, bool visible) => Content[id] = visible;
    }
}
public static class PlayerSettings
{
    public static int hudWeapons;
    public static float hudTextSize, hmdBearingAngle;
}
namespace NuclearOption.PhysicalHUD
{
    public enum HUDMode { LegacyCanvas, Physical3D }
    public sealed class HUDModeManager : UnityEngine.MonoBehaviour
    {
        public HUDMode CurrentMode;
    }
}
public sealed class HUDAppManager : UnityEngine.MonoBehaviour
{
    public Aircraft aircraft = null!;
    public HUDApp[] apps = new[] { new HUDApp() };
}
public class HUDApp : UnityEngine.MonoBehaviour
{
    public void Refresh() => throw new Exception("Native refresh already owns its safety notifications.");
    public void RefreshSettings() => throw new Exception("Native settings must remain untouched.");
}
public sealed class WeaponIndicator : HUDApp
{
    public UnityEngine.UI.Image weaponImage = null!;
    public UnityEngine.UI.Text weaponName = null!, weaponAmmo = null!;
}
public sealed class CountermeasureIndicator : HUDApp
{
    public UnityEngine.UI.Image counterImage = null!;
    public UnityEngine.UI.Text counterName = null!, counterAmmo = null!;
}
public sealed class PowerSupply
{
    public float Charge;
    public float GetCharge() => Charge;
}
public sealed class WeaponManager
{
    public WeaponStation? currentWeaponStation;
}
public sealed class WeaponStation
{
    public int Ammo;
    public bool Cargo, Safe;
    public UnitCargo? CargoItem;
    public WeaponInfo WeaponInfo = new();
    public UnitCargo? GetNextCargo() => CargoItem;
    public bool SafetyIsOn(Aircraft aircraft) => Safe;
}
public sealed class WeaponInfo
{
    public bool energy;
    public string shortName = "", weaponName = "";
    public UnityEngine.Sprite weaponIcon = new();
}
public sealed class UnitCargo
{
    public UnitDefinition shownDefinition = new();
}
public sealed class UnitDefinition
{
    public UnityEngine.Sprite friendlyIcon = new();
    public string unitName = "";
}
public class Countermeasure
{
    public UnityEngine.Sprite displayImage = new();
    public string displayName = "";
}
public sealed class FlareEjector : Countermeasure
{
    public int Ammo;
    public int GetAmmo() => Ammo;
}
public sealed class CountermeasureManager
{
    public Countermeasure? Current;
    public Countermeasure? GetActiveCountermeasure() => Current;
}
