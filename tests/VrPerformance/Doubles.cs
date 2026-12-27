using System.Reflection;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type type, string method) { }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPrefix : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPostfix : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyFinalizer : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyTargetMethod : Attribute { }
    public sealed class HarmonyPrepare : Attribute { }
    public sealed class HarmonyTranspiler : Attribute { }
    public sealed record CodeInstruction(System.Reflection.Emit.OpCode opcode, object? operand = null);

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) =>
            type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingMethodException();
        public delegate ref TField FieldRef<T, TField>(T instance);

        public static FieldRef<T, TField> FieldRefAccess<T, TField>(string fieldName)
        {
            if (typeof(T) == typeof(UnityEngine.Rendering.Universal.Internal.MainLightShadowCasterPass) &&
                typeof(TField) == typeof(bool) &&
                fieldName == "m_CreateEmptyShadowmap")
            {
                FieldRef<UnityEngine.Rendering.Universal.Internal.MainLightShadowCasterPass, bool> accessor =
                    pass => ref pass.m_CreateEmptyShadowmap;
                return (FieldRef<T, TField>)(object)accessor;
            }
            throw new NotSupportedException($"{typeof(T).Name}.{fieldName}");
        }

        public static MethodBase Method(Type type, string name, Type[] parameters) =>
            type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance, null, parameters, null)
            ?? throw new MissingMethodException(type.FullName, name);
    }
}

namespace UnityEngine
{
    public class Object
    {
        internal bool Dead;
        public string name = "";

        public static bool operator ==(Object? a, Object? b) =>
            ReferenceEquals(a, b) || (a is null || a.Dead) && (b is null || b.Dead);

        public static bool operator !=(Object? a, Object? b) => !(a == b);

        public override bool Equals(object? other) => ReferenceEquals(this, other);

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

        public static void Destroy(Object? value)
        {
            if (value is not null)
                value.Dead = true;
        }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DefaultExecutionOrderAttribute : Attribute
    {
        public int Order { get; }
        public DefaultExecutionOrderAttribute(int order) => Order = order;
    }

    public sealed class GameObject : Object
    {
        public bool activeInHierarchy = true;
    }

    public class Component : Object
    {
        public GameObject gameObject = new();
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour { }

    public sealed class RenderTexture : Object
    {
        private bool _created = true;
        public static RenderTexture? active;
        internal int Clears;
        public bool IsCreated() => _created;
        public void SetCreated(bool created) => _created = created;
    }

    public sealed class Camera : Behaviour
    {
        public RenderTexture? targetTexture;
    }

    public static class GL
    {
        public static void Clear(bool clearDepth, bool clearColor, Color color)
        {
            if (RenderTexture.active is null)
                throw new InvalidOperationException("cleared the back buffer");
            RenderTexture.active.Clears++;
        }
    }

    public static class Time
    {
        public static int frameCount;
    }

    public static class Application
    {
        public static event Action? onBeforeRender;
        internal static int Subscribers => onBeforeRender?.GetInvocationList().Length ?? 0;
        internal static void BeforeRender() => onBeforeRender?.Invoke();
    }

    public static class Debug
    {
        internal static readonly List<string> Logs = new();
        public static void Log(object message) => Logs.Add(message.ToString() ?? "");
        public static void LogWarning(object message) => Log(message);
    }

    public struct Color
    {
        public static readonly Color black = new();
    }

    public struct Matrix4x4 { }
}

namespace UnityEngine.XR
{
    public static class XRSettings
    {
        public static bool enabled;
    }
}

namespace UnityEngine.Rendering
{
    public enum ClearFlag
    {
        None = 0,
        All = 7,
    }

    public sealed class CommandBuffer { }

    public readonly struct ScriptableRenderContext { }

    public static class RenderPipelineManager
    {
        public static event Action<ScriptableRenderContext, Camera>? beginCameraRendering, endCameraRendering;
        internal static void BeginCamera(Camera camera) => beginCameraRendering?.Invoke(default, camera);
        internal static void EndCamera(Camera camera) => endCameraRendering?.Invoke(default, camera);
        internal static int CameraHooks => (beginCameraRendering?.GetInvocationList().Length ?? 0) +
            (endCameraRendering?.GetInvocationList().Length ?? 0);
        public static event Action<ScriptableRenderContext, List<Camera>>? endContextRendering;
        internal static int Subscribers => endContextRendering?.GetInvocationList().Length ?? 0;
        private static readonly List<Camera> Cameras = new();
        internal static void EndContext() => endContextRendering?.Invoke(default, Cameras);
    }
}

namespace UnityEngine.Rendering.Universal
{
    public sealed class XrPass
    {
        public bool enabled = true;
        public bool singlePassEnabled;
        public int multipassId;
    }

    public struct CameraData
    {
        public Camera? camera;
        public XrPass? xr;
    }

    public struct ShadowData
    {
        public bool supportsMainLightShadows;
    }

    public struct RenderingData
    {
        public CameraData cameraData;
        public ShadowData shadowData;
    }

    public struct ShadowSliceData { }

    public struct ShadowDrawingSettings { }

    public static class ShadowUtils
    {
        public static void RenderShadowSlice(
            CommandBuffer cmd,
            ref ScriptableRenderContext context,
            ref ShadowSliceData shadowSliceData,
            ref ShadowDrawingSettings settings,
            Matrix4x4 proj,
            Matrix4x4 view)
        {
        }
    }
}

namespace UnityEngine.Rendering.Universal.Internal
{
    public sealed class MainLightShadowCasterPass
    {
        internal bool m_CreateEmptyShadowmap;
        internal ClearFlag LastClearFlag = ClearFlag.All;
        internal int ConfigureClearCalls;

        public bool Setup(ref RenderingData renderingData) => true;
        public void Configure() { }

        public void ConfigureClear(ClearFlag clearFlag, Color clearColor)
        {
            LastClearFlag = clearFlag;
            ConfigureClearCalls++;
        }

        public void Execute(ScriptableRenderContext context, ref RenderingData renderingData) { }
    }
}

public enum CameraMode
{
    cockpit,
    orbit,
    menu,
}

public static class CameraStateManager
{
    public static CameraMode cameraMode = CameraMode.cockpit;
}

public static class DynamicMap
{
    public static bool mapMaximized;
}

namespace NOVR
{
    internal sealed class Setting
    {
        internal bool Value;
        internal Setting(bool value) => Value = value;
    }

    internal sealed class IntSetting
    {
        internal int Value;
        internal IntSetting(int value) => Value = value;
    }

    internal sealed class ModConfiguration
    {
        internal static ModConfiguration? Current;
        internal static ModConfiguration Instance => Current ?? throw new InvalidOperationException("uninitialized");
        internal readonly Setting ShareEyeShadows = new(true);
        internal readonly Setting HalfRateCockpitScreens = new(true);
        internal readonly IntSetting TargetCameraInterval = new(2);
        internal readonly Setting TargetCamera = new(true);
    }
}
