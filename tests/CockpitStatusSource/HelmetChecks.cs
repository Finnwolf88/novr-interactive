using System.Reflection;
using NOVR.GameplayPatches;
using NOVR.VrUi.SpecialBehavior;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.XR;

internal static class HelmetChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var prefix = typeof(HmdHideDistanceInVr).GetMethod("Prefix", flags)!;
        var finalizer = typeof(HmdHideDistanceInVr).GetMethod("Finalizer", flags)!;
        var root = new GameObject("HMDCenter");
        var helmet = root.AddComponent<HeadMountedDisplay>();
        var mode = SceneSingleton<HUDModeManager>.i = root.AddComponent<HUDModeManager>();

        void Update(float expected)
        {
            const float native = 36000f;
            object?[] args = { helmet, native, null };
            prefix.Invoke(null, args);
            check(Math.Abs((float)args[1]! - expected) < .01f, "Helmet uses the appropriate distance during Update");
            object?[] restore = { args[1], args[2] };
            finalizer.Invoke(null, restore);
            check((float)restore[0]! == native, "The native distance survives the VR override");
        }

        PlayerSettings.hmdBearingAngle = 24f;
        CameraStateManager.cameraMode = CameraMode.cockpit;
        XRSettings.enabled = true;
        Update(36000f); // untracked
        root.AddComponent<NOVRHMDBehavior>();
        Update(415.8234f);
        PlayerSettings.hmdBearingAngle = 60f;
        Update(1000f);
        mode.CurrentMode = HUDMode.Physical3D;
        Update(36000f);
        mode.CurrentMode = HUDMode.LegacyCanvas;
        CameraStateManager.cameraMode = CameraMode.external;
        Update(36000f);
        CameraStateManager.cameraMode = CameraMode.cockpit;
        XRSettings.enabled = false;
        Update(36000f);
    }
}

internal enum CameraMode { cockpit, external }
internal static class CameraStateManager { internal static CameraMode cameraMode; }
internal sealed class HeadMountedDisplay : MonoBehaviour
{
    public bool TryGetComponent<T>(out T value) where T : Component
    {
        value = GetComponent<T>();
        return value != null;
    }
}
namespace NOVR.VrUi.SpecialBehavior { internal sealed class NOVRHMDBehavior : MonoBehaviour { } }
namespace HarmonyLib
{
    internal sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string name) { } }
    internal sealed class HarmonyPrefix : Attribute { }
    internal sealed class HarmonyFinalizer : Attribute { }
}
