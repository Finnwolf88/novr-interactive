using NOVR.VrUi;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

internal static class PhysicalStereoChecks
{
    internal static void Run(Camera main, Camera ui, Action<bool, string> check)
    {
        var mode = SceneSingleton<HUDModeManager>.i = new HUDModeManager();
        var session = new LegacyHudSession(physical: true);
        var head = main.GetComponent<UniversalAdditionalCameraData>()!;
        var allow = head.allowXRRendering;
        head.allowXRRendering = true;
        var original = head.cameraStack.ToArray();
        var source = new GameObject("native camera");
        var camera = source.AddComponent<Camera>();
        var data = source.AddComponent<UniversalAdditionalCameraData>();
        var root = SceneSingleton<PhysicalHUDRoot>.i = new PhysicalHUDRoot { HUDOverlayCamera = camera };
        SceneSingleton<CameraStateManager>.i = new CameraStateManager { mainCamera = main, followingUnit = root.CurrentAircraft };
        var events = Application.Subscribers;
        camera.targetTexture = root.HUDRenderTexture;
        camera.cullingMask = 1 << 9;
        data.renderPostProcessing = true;
        void Tick() { session.Update(); session.LateUpdate(); }
        Tick();
        Tick();
        check(mode.Changes.Count == 0 && PhysicalHudStereo.Current == root && !PhysicalHudGlowPatch.Prefix() &&
            PhysicalHudStereo.IsCamera(camera) && data.renderType == CameraRenderType.Overlay && data.allowXRRendering &&
            camera.targetTexture == null && !data.renderPostProcessing, "Physical mode draws native camera in stereo without compositing the mono RT");
        check(head.cameraStack.Count == original.Length + 1 && head.cameraStack.IndexOf(camera) + 1 == head.cameraStack.IndexOf(ui) &&
            Application.Subscribers == events + 1, "One native HUD camera before VR UI, one late-pose subscription");
        head.cameraStack.Remove(camera);
        camera.targetTexture = root.HUDRenderTexture = new object();
        Tick();
        check(camera.targetTexture == null && head.cameraStack.Contains(camera), "Stack and resized target are repaired on the next frame");
        main.transform.position = new Vector3(3, 2, 1);
        Application.Render();
        check(camera.transform.position == main.transform.position, "Physical camera follows the last rendered base pose");
        main.transform.position = default;
        DynamicMap.mapMaximized = true;
        Tick();
        check(head.cameraStack.SequenceEqual(original) && PhysicalHudGlowPatch.Prefix() && Application.Subscribers == events &&
            data.renderType == CameraRenderType.Base && !data.allowXRRendering && data.renderPostProcessing &&
            camera.targetTexture == root.HUDRenderTexture, "Map returns the latest native target and original camera state");
        DynamicMap.mapMaximized = false;
        Tick();
        XRSettings.enabled = false;
        Tick();
        check(PhysicalHudStereo.Current == null && head.cameraStack.SequenceEqual(original) && mode.Changes.Count == 0,
            "XR exit preserves native mode without a forced reset");
        XRSettings.enabled = true;
        Tick();
        data.clearDepth = false;
        Tick();
        data.clearDepth = true;
        Tick();
        check(head.cameraStack.SequenceEqual(original) && mode.Changes.SequenceEqual(new[] { HUDMode.LegacyCanvas }) &&
            PhysicalHudGlowPatch.Prefix(), "Unsupported stack falls back once with no remaining camera override");
        session.Release();
        check(mode.CurrentMode == HUDMode.Physical3D, "Fallback restoration remembers the previous desktop setting");
        SceneSingleton<HUDModeManager>.i = new HUDModeManager();
        Tick();
        check(PhysicalHudStereo.Current == root, "Replacement scene retries the experimental path");
        session.Release();
        session.Release();
        check(head.cameraStack.SequenceEqual(original) && Application.Subscribers == events, "Repeated release is harmless");
        head.allowXRRendering = allow;
        SceneSingleton<HUDModeManager>.i = null;
        SceneSingleton<CameraStateManager>.i = null;
        SceneSingleton<PhysicalHUDRoot>.i = null;
    }
}
public enum CameraMode { cockpit }
public class CameraStateManager
{
    public static CameraMode cameraMode = CameraMode.cockpit;
    public Camera mainCamera = null!;
    public object followingUnit = null!;
}
public sealed class Aircraft
{
    public bool disabled;
    public Cockpit cockpit = new();
}
public sealed class Cockpit { public bool IsDetached() => false; }
public static class DynamicMap { public static bool mapMaximized; }
namespace NuclearOption.PhysicalHUD
{
    public sealed class PhysicalHUDRoot : MonoBehaviour
    {
        public Camera HUDOverlayCamera = null!;
        public object HUDRenderTexture = new();
        public Aircraft CurrentAircraft = new();
    }
}
namespace NuclearOption.PhysicalHUD.Rendering
{
    public class HUDUnifiedGlowFeature { public void AddRenderPasses() { } }
}
