using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.GameplayPatches;

// Finnwolf88's angular correction from PR #8. The native threshold is in
// display pixels. The legacy VR canvases sit on a sphere around the viewer,
// so the distance between their centers is a chord of that sphere.
[HarmonyPatch(typeof(HeadMountedDisplay), "Update")]
internal static class HmdHideDistanceInVr
{
    private const float HudSphereRadius = 1000f;

    [HarmonyPrefix]
    private static void Prefix(HeadMountedDisplay __instance, ref float ___hideDistance, out float? __state)
    {
        __state = null;
        if (!XRSettings.enabled || CameraStateManager.cameraMode != CameraMode.cockpit)
            return;
        var mode = SceneSingleton<HUDModeManager>.i;
        if (mode == null || mode.CurrentMode != HUDMode.LegacyCanvas ||
            !__instance.TryGetComponent<NOVRHMDBehavior>(out var hmd) || !hmd.isActiveAndEnabled)
            return;

        __state = ___hideDistance;
        var angle = Mathf.Clamp(PlayerSettings.hmdBearingAngle, 0f, 90f);
        ___hideDistance = 2f * HudSphereRadius * Mathf.Sin(angle * 0.5f * Mathf.Deg2Rad);
    }

    // Restore even when Update exits early or throws. Physical HUD and flat
    // sessions must keep their own settings when the player switches modes.
    [HarmonyFinalizer]
    private static void Finalizer(ref float ___hideDistance, float? __state)
    {
        if (__state.HasValue)
            ___hideDistance = __state.Value;
    }
}
