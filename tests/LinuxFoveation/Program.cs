using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using Runtime = NOVR.Rendering.LinuxFoveationRuntime;
using Sample = NOVR.Rendering.LinuxFoveationRuntime.Sample;
using State = NOVR.Rendering.LinuxFoveationRuntime.State;
using Caps = NOVR.Rendering.LinuxFoveationRuntime.Capabilities;

var checks = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    checks++;
}
void Invoke(Runtime owner, string name) =>
    typeof(Runtime).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(owner, null);
var original = Environment.GetEnvironmentVariable("NOVR_LINUX_FOVEATION");
var priorVrs = Environment.GetEnvironmentVariable("NOVR_LINUX_VRS");
Environment.SetEnvironmentVariable("NOVR_LINUX_VRS", null);
try
{
    Check(Marshal.SizeOf<Sample>() == 20, "Native gaze ABI matches");
    foreach (var platform in new[] { RuntimePlatform.WindowsPlayer, RuntimePlatform.LinuxPlayer })
    foreach (var value in new[] { null, "true", "0", "1" })
    {
        Application.platform = platform;
        Environment.SetEnvironmentVariable("NOVR_LINUX_FOVEATION", value);
        var owner = new Runtime();
        Invoke(owner, "Awake");
        var requested = platform == RuntimePlatform.LinuxPlayer && value == "1";
        Check(owner.enabled == requested, "Only an explicit native Linux request enables sampling");
        Invoke(owner, "LateUpdate");
        Check(Debug.Warnings == 0, "XR is inactive so the native library is never requested");
    }
    var active = new Runtime();
    Invoke(active, "Awake");
    XRSettings.enabled = true;
    var valid = new Sample { Caps = (Caps)15 | Caps.OffersShadingRate, Z = 1, AgeMs = 17 };
    active.UpdateSample(State.Tracked, valid);
    Check(active.TryGetDirection(out var ray) && ray.z == 1 && Runtime.Status.Contains("gaze=Tracked") &&
        Runtime.Status.StartsWith("Off") && Runtime.Status.Contains("OffersShadingRate"), "Usable input is not mistaken for reduced shading");
    Time.frameCount++;
    Check(!active.TryGetDirection(out ray) && ray == default, "No cross-frame replay");
    foreach (var state in Enum.GetValues<State>().Where(x => x != State.Tracked))
    {
        active.UpdateSample(State.Tracked, valid);
        active.UpdateSample(state, valid);
        Check(!active.TryGetDirection(out ray) && ray == default, "Invalidates gaze on " + state);
    }
    foreach (var bad in new[]
    {
        valid with { X = float.NaN }, valid with { Y = float.PositiveInfinity }, valid with { Z = -1 },
        valid with { AgeMs = 100.1f }, valid with { AgeMs = -1 }, valid with { AgeMs = float.NaN },
        valid with { Caps = Caps.AdvertisesGaze }, valid with { Z = 0.02f }
    })
    {
        active.UpdateSample(State.Tracked, bad);
        Check(!active.TryGetDirection(out ray) && Runtime.Status.Contains("Invalid"), "Invalid or stale sample cannot be used");
    }
    active.UpdateSample(State.Tracked, valid);
    XRSettings.enabled = false;
    Check(!active.TryGetDirection(out ray), "XR shutdown immediately invalidates gaze");
    Invoke(active, "OnDisable");
    Check(Runtime.Status == "Off", "Disabling clears stale status");
    XRSettings.enabled = true;
    SystemInfo.graphicsDeviceType = GraphicsDeviceType.OpenGLCore;
    Invoke(active, "LateUpdate");
    Check(!active.enabled && Runtime.Status.Contains("Vulkan required"), "Other APIs stay untouched");
    SystemInfo.graphicsDeviceType = GraphicsDeviceType.Vulkan;
    var noProvider = new Runtime();
    Invoke(noProvider, "Awake");
    NativeLibrary.SetDllImportResolver(typeof(Runtime).Assembly, (_, _, _) => throw new DllNotFoundException());
    Invoke(noProvider, "LateUpdate");
    Check(!noProvider.enabled && !noProvider.TryGetDirection(out ray) && Runtime.Status.Contains("provider unavailable"),
        "Missing optional plugin does not break VR");
}
finally
{
    Environment.SetEnvironmentVariable("NOVR_LINUX_FOVEATION", original);
    Environment.SetEnvironmentVariable("NOVR_LINUX_VRS", priorVrs);
}
Console.WriteLine($"Linux foveation checks passed: {checks}");

namespace UnityEngine
{
    internal class MonoBehaviour { public bool enabled = true; }
    internal static class Application { public static RuntimePlatform platform; }
    internal enum RuntimePlatform { LinuxPlayer, WindowsPlayer }
    internal static class SystemInfo
    {
        public static GraphicsDeviceType graphicsDeviceType = GraphicsDeviceType.Vulkan;
        public static int foveatedRenderingCaps => 0;
    }
    internal static class Time { public static int frameCount; }
    internal static class Debug
    {
        public static int Warnings;
        public static void Log(string _) { }
        public static void LogWarning(string _) => Warnings++;
    }
    internal readonly record struct Vector3(float x, float y, float z);
}
namespace UnityEngine.Rendering { internal enum GraphicsDeviceType { Vulkan, OpenGLCore } }
namespace UnityEngine.XR { internal static class XRSettings { public static bool enabled; } }
