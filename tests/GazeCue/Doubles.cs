using BepInEx.Configuration;
using NOVR.MotionControls;
namespace NOVR
{
    public class ModConfiguration
    {
        public static ModConfiguration Instance = null!;
        internal readonly GazeCueSettings LookCue;
        internal readonly ConfigEntry<TargetCueMode> TargetCue;
        public readonly ConfigEntry<float> InstrumentBrightness;
        public ModConfiguration(ConfigFile config)
        {
            Instance = this;
            LookCue = new(config);
            TargetCue = config.Bind("VR HUD", "Target Aim Cue", TargetCueMode.Context);
            InstrumentBrightness = config.Bind("VR HUD", "Instrument Brightness", 1f);
        }
    }
    public static class LayerHelper
    {
        public static int GetVrUiLayer() => 30;
        public static void SetLayerRecursive(UnityEngine.Transform root, int layer) => root.gameObject.layer = layer;
    }
}
namespace UnityEngine
{
    public static class Debug
    {
        public static readonly List<string> Messages = new();
        public static void Log(string message) => Messages.Add(message);
    }
    public class Component
    {
        public GameObject gameObject = null!;
        public string name => gameObject.name;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public Transform transform => gameObject.transform;
    }
    public class Behaviour : Component { public bool enabled = true; }
    public sealed class Sprite { }
    public static class Screen { public const int height = 1080; }
    public readonly record struct Matrix4x4(Vector3 Position, Quaternion Rotation)
    {
        public Vector3 MultiplyPoint3x4(Vector3 point) => Quaternion.Inverse(Rotation) * (point - Position);
    }
    public class Transform : Component
    {
        public Transform? parent;
        public Vector3 position;
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 forward => rotation * Vector3.forward;
        public Matrix4x4 worldToLocalMatrix => new(position, rotation);
        public int childCount => 0;
        public void GetComponentsInChildren<T>(bool inactive, List<T> results) => results.Clear();
        public Vector3 TransformDirection(Vector3 direction) => rotation * direction;
        public void SetParent(Transform value, bool worldPositionStays) => parent = value;
        public void SetPositionAndRotation(Vector3 value, Quaternion orientation)
        {
            position = value;
            rotation = orientation;
        }
    }
    public class RectTransform : Transform
    {
        public Vector2 anchoredPosition, sizeDelta;
        public Rect rect => new(sizeDelta.x, sizeDelta.y);
    }
    public class GameObject
    {
        private readonly List<Component> _components = new();
        public Transform transform;
        public string name;
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public void SetActive(bool value) => activeSelf = value;
        public GameObject(string name, params Type[] components)
        {
            this.name = name;
            transform = new RectTransform { gameObject = this };
            _components.Add(transform);
            foreach (var type in components)
            {
                if (type == typeof(RectTransform)) continue;
                var component = (Component)Activator.CreateInstance(type)!;
                component.gameObject = this;
                _components.Add(component);
            }
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            _components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component => _components.OfType<T>().FirstOrDefault()!;
        public void Remove(Component component) => _components.Remove(component);
    }
    public readonly record struct Vector2(float x, float y)
    {
        public float magnitude => MathF.Sqrt(x * x + y * y);
        public static Vector2 one => new(1, 1);
        public static Vector2 zero => new(0, 0);
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
        public static Vector2 operator *(Vector2 a, float v) => new(a.x * v, a.y * v);
    }
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 zero => default;
        public static Vector3 one => new(1, 1, 1);
        public static Vector3 forward => new(0, 0, 1);
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
        public float sqrMagnitude => SqrMagnitude(this);
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this / magnitude : zero;
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
        public static Vector3 operator /(Vector3 a, float b) => new(a.x / b, a.y / b, a.z / b);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float SqrMagnitude(Vector3 value) => value.x * value.x + value.y * value.y + value.z * value.z;
    }
    public readonly record struct Quaternion(float x, float y, float z, float w)
    {
        public static Quaternion identity => new(0, 0, 0, 1);
        public static Quaternion Inverse(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);
        public Vector3 eulerAngles => throw new NotSupportedException();
        public static Quaternion LookRotation(Vector3 forward, Vector3 up) => throw new NotSupportedException();
        public static Quaternion operator *(Quaternion a, Quaternion b)
        {
            var value = new System.Numerics.Quaternion(a.x,a.y,a.z,a.w) * new System.Numerics.Quaternion(b.x,b.y,b.z,b.w);
            return new(value.X, value.Y, value.Z, value.W);
        }
        public static Quaternion Euler(float pitch, float yaw, float roll)
        {
            var value = System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw * MathF.PI / 180, pitch * MathF.PI / 180, roll * MathF.PI / 180);
            return new(value.X, value.Y, value.Z, value.W);
        }
        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            var value = System.Numerics.Vector3.Transform(new(point.x, point.y, point.z), new System.Numerics.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
            return new(value.X, value.Y, value.Z);
        }
    }
    public class Camera : Component
    {
        public enum MonoOrStereoscopicEye { Mono }
        public Vector3 WorldToScreenPoint(Vector3 point, MonoOrStereoscopicEye eye)
        {
            var p = Quaternion.Inverse(transform.rotation) * (point - transform.position);
            return new Vector3(960f + p.x / p.z * 540f, 540f + p.y / p.z * 540f, p.z);
        }
        public float farClipPlane = 10000;
    }
    public enum RenderMode { WorldSpace }
    public class Canvas : Behaviour
    {
        public RenderMode renderMode;
        public Camera? worldCamera;
        public bool overrideSorting;
        public int sortingOrder;
    }
    public class CanvasGroup : Behaviour
    {
        public float alpha = 1;
        public bool blocksRaycasts = true;
    }
    public class MonoBehaviour : Component
    {
        protected static void Destroy(Component value) => value.gameObject.Remove(value);
        protected static void Destroy(GameObject value) => value.SetActive(false);
    }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DefaultExecutionOrder(int order) : Attribute
    {
        public int Order => order;
    }
    public static class Time
    {
        public static float unscaledTime, timeSinceLevelLoad;
        public static float unscaledDeltaTime = .2f, timeScale = 1;
    }
    public class CanvasRenderer
    {
        public float Alpha = 1;
        public int InheritedAlphaCalls;
        public float GetInheritedAlpha()
        {
            InheritedAlphaCalls++;
            return Alpha;
        }
    }
    public readonly record struct Rect(float width, float height)
    {
        public Vector2 center => Vector2.zero;
    }
    public record struct Color(float r, float g, float b, float a = 1)
    {
        public static Color Lerp(Color a, Color b, float t) => throw new NotSupportedException();
        public static Color operator +(Color a, Color b) => throw new NotSupportedException();
    }
    public static class Mathf
    {
        public const float PI = MathF.PI;
        public const float Epsilon = float.Epsilon, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI;
        public static float Abs(float value) => MathF.Abs(value);
        public static float Atan(float value) => MathF.Atan(value);
        public static float Tan(float value) => MathF.Tan(value);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Sqrt(float value) => MathF.Sqrt(value);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Cos(float a) => MathF.Cos(a);
        public static float Sin(float a) => MathF.Sin(a);
        public static float MoveTowards(float from, float to, float step) => from + Math.Clamp(to - from, -step, step);
    }
}
namespace UnityEngine.UI
{
    public class Image : MaskableGraphic
    {
        public Sprite? sprite;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
        public readonly UnityEngine.CanvasRenderer canvasRenderer = new();
    }
    public class MaskableGraphic : UnityEngine.Behaviour
    {
        public UnityEngine.RectTransform rectTransform => (UnityEngine.RectTransform)transform;
        public UnityEngine.Color color;
        public bool raycastTarget = true;
        public int DirtyCount;
        protected void SetVerticesDirty() => DirtyCount++;
        protected virtual void OnPopulateMesh(VertexHelper helper)
        {
        }
        public VertexHelper Mesh()
        {
            var helper = new VertexHelper();
            OnPopulateMesh(helper);
            return helper;
        }
    }
    public class VertexHelper
    {
        public readonly List<(UnityEngine.Vector2 p, UnityEngine.Color color)> Vertices = new();
        public readonly List<(int a, int b, int c)> Triangles = new();
        public int currentVertCount => Vertices.Count;
        public void Clear()
        {
            Vertices.Clear();
            Triangles.Clear();
        }
        public void AddVert(UnityEngine.Vector2 position, UnityEngine.Color color, UnityEngine.Vector2 uv) => Vertices.Add((position, color));
        public void AddTriangle(int a, int b, int c) => Triangles.Add((a, b, c));
    }
}
namespace NuclearOption.UIStyleSystem
{
    public class ColorTheme
    {
        public UnityEngine.Color AllClear = new(.1f, .8f, .3f);
        public UnityEngine.Color Warning = new(1, 0, 0);
    }
    public class ThemeManager
    {
        public static ThemeManager Active = null!;
        public ColorTheme ColorTheme = new();
    }
}
