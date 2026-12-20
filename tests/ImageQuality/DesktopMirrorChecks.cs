using System.Reflection;
using NOVR.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.XR;

internal static class DesktopMirrorChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var main = Camera.main = new Camera();
        var cameras = new List<Camera> { main };
        void Frame()
        {
            ++Time.frameCount;
            RenderPipelineManager.End(cameras);
            RenderPipelineManager.End(cameras); // multiple URP contexts in one frame
        }

        XRDisplaySubsystem Start(string? preference = null, RuntimePlatform platform = RuntimePlatform.WindowsPlayer,
                                 GraphicsDeviceType api = GraphicsDeviceType.Direct3D11)
        {
            RenderPipelineManager.Reset();
            Shader.Mirror = new Shader();
            Shader.Lookups = ScriptableRenderContext.Submissions = 0;
            Application.platform = platform;
            SystemInfo.graphicsDeviceType = api;
            DesktopMirror.Attach(new GameObject(), preference);
            return XRSystem.Display = new XRDisplaySubsystem();
        }

        var display = Start();
        display.Passes = 1;
        Frame();
        display.Passes = 2;
        display.Eye.dimension = TextureDimension.Tex2DArray;
        Frame();
        display.Eye.dimension = TextureDimension.Tex2D;
        main.targetTexture = display.Eye;
        Frame();
        main.targetTexture = null;
        check(display.Queries == 0 && ScriptableRenderContext.Submissions == 0,
            "Wait for a multipass eye in the main on-screen camera context");
        Frame();
        Frame();
        check(ScriptableRenderContext.Submissions == 2 && display.Queries == 1 && Shader.Lookups == 1,
            "A stripped XR mirror shader needs one eye copy per frame and one probe per session");

        display.running = false;
        Frame();
        display.Native = display.running = true;
        Frame();
        Frame();
        check(ScriptableRenderContext.Submissions == 2 && display.Queries == 2 && Shader.Lookups == 1,
            "A restarted display with native mirroring takes over, skipping the shader check");

        display = Start();
        Shader.Mirror!.passCount = 1;
        Frame();
        Frame();
        check(ScriptableRenderContext.Submissions == 0 && display.Queries == 1 && Shader.Lookups == 1,
            "Keep the working URP mirror and cache the decision");
        XRSystem.Display = new XRDisplaySubsystem();
        Shader.Mirror = null;
        Frame();
        check(ScriptableRenderContext.Submissions == 1, "Re-evaluate the mirror after a display replacement");

        Start();
        Shader.Mirror = new Shader { isSupported = false, passCount = 3 };
        Frame();
        check(ScriptableRenderContext.Submissions == 1,
            "Unity can report passes on its error shader when XRMirrorView is unsupported");

        Start().Mode = XRMirrorViewBlitMode.None;
        Frame();
        check(ScriptableRenderContext.Submissions == 0, "Honor the runtime mirror opt-out");
        foreach (var d in new Action[] {
            () => Start("0"), () => Start(platform: RuntimePlatform.LinuxPlayer), () => Start(api: GraphicsDeviceType.Vulkan)
        })
        {
            d();
            Frame();
            check(XRSystem.Display.Queries == 0 && ScriptableRenderContext.Submissions == 0,
                "Explicit off and other platforms or graphics APIs do not auto-mirror");
        }
        Start("1", RuntimePlatform.LinuxPlayer, GraphicsDeviceType.Vulkan).Native = true;
        Frame();
        check(XRSystem.Display.Queries == 0 && ScriptableRenderContext.Submissions == 1,
            "The explicit Linux multipass override still copies the eye without an automatic probe");
        RenderPipelineManager.Reset();
        Camera.main = null;
    }
}

// Minimal URP and XR boundaries for the actual component's end-of-context callback.
namespace UnityEngine
{
    public enum RuntimePlatform { WindowsPlayer, LinuxPlayer }
    public static class Screen { public static int width => 1920; public static int height => 1080; }
    public sealed class GameObject
    {
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T();
            typeof(T).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);
            return component;
        }
    }
    public sealed class Shader : Object
    {
        public static Shader? Mirror;
        public static int Lookups;
        public bool isSupported = true;
        public int passCount;
        public static Shader? Find(string name)
        {
            Lookups++;
            return name == "Hidden/Universal Render Pipeline/XR/XRMirrorView" ? Mirror : null;
        }
    }
}

namespace UnityEngine.Experimental.Rendering
{
    public static class XRSystem
    {
        public static XRDisplaySubsystem Display = null!;
        public static XRDisplaySubsystem GetActiveDisplay() => Display;
    }
}

namespace UnityEngine.XR
{
    public static class XRMirrorViewBlitMode { public const int None = -6; }
    public sealed class XRDisplaySubsystem
    {
        public bool running = true, Native;
        public int Mode = -1, Passes = 2, Queries;
        public readonly RenderTexture Eye = new() { width = 2504, height = 2504 };
        public int GetRenderPassCount() => Passes;
        public RenderTexture GetRenderTextureForRenderPass(int index) => index == 0 ? Eye : throw new Exception("Wrong eye");
        public int GetPreferredMirrorBlitMode() => Mode;
        public readonly record struct XRMirrorViewBlitDesc(bool nativeBlitAvailable);
        public bool GetMirrorViewBlitDesc(RenderTexture? target, out XRMirrorViewBlitDesc desc, int mode)
        {
            if (target != null || mode != Mode) throw new Exception("Wrong mirror mode");
            Queries++;
            desc = new(Native);
            return true;
        }
    }
}

namespace UnityEngine.Rendering
{
    public enum GraphicsDeviceType { Direct3D11, Vulkan }
    public enum TextureDimension { Tex2D, Tex2DArray }
    public enum BuiltinRenderTextureType { CameraTarget }
    public static class RenderPipelineManager
    {
        public static event Action<ScriptableRenderContext, List<Camera>>? endContextRendering;
        public static void End(List<Camera> cameras) => endContextRendering?.Invoke(new(), cameras);
        public static void Reset() => endContextRendering = null;
    }
    public struct ScriptableRenderContext
    {
        public static int Submissions;
        public void ExecuteCommandBuffer(CommandBuffer commands) { }
        public void Submit() => Submissions++;
    }
    public static class CommandBufferPool
    {
        public static CommandBuffer Get(string label) => new();
        public static void Release(CommandBuffer commands) { }
    }
    public sealed class CommandBuffer
    {
        public void Blit(RenderTexture source, BuiltinRenderTextureType target, Vector2 scale, Vector2 offset) { }
    }
}
