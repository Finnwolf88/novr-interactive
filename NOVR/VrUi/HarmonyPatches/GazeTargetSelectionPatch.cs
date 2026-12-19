using HarmonyLib;
using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.HarmonyPatches;

[HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
internal static class GazeTargetSelectionPatch
{
    [HarmonyPrefix]
    internal static bool Prefix(CombatHUD __instance, bool paint)
    {
        // Keep native paint/multi-selection, tactical-map and desktop behavior.
        if (!XRSettings.enabled || CameraStateManager.cameraMode != CameraMode.cockpit || DynamicMap.mapMaximized)
            return true;
        // The native boot sequence owns input until ignition completes.
        // Physical HUD selection uses a separate sensor marker buffer.
        var physical = PhysicalCueCandidates.Root(__instance);
        if (BootHandler.IsBooting || !__instance.drawUnitMarkers && physical == null)
        {
            Debug.Log($"[NOVR] Gaze Select deferred to native HUD, boot={BootHandler.IsBooting}, legacy={__instance.drawUnitMarkers}.");
            return true;
        }
        // CombatHUD selects before the designator's LateUpdate. Refresh it now
        // so native multi-selection, and the game's priority score for a tap,
        // use this frame's adjusted cue ray.
        var camera = APIBus.CockpitHudCamera;
        if (physical != null && paint && __instance.targetDesignator != null && APIBus.MainCamera != null)
            __instance.targetDesignator.transform.position = PhysicalCueCandidates.ScreenPoint(APIBus.MainCamera);
        else if (physical == null && camera != null && __instance.targetDesignator != null)
            GazeCueRay.AlignDesignator(__instance.targetDesignator.transform, camera.transform);
        if (paint)
        {
            Debug.Log("[NOVR] Gaze Select hold, native group selection.");
            return true;
        }
        var aircraft = __instance.aircraft;
        if (aircraft == null || aircraft.disabled || aircraft.weaponManager == null ||
            aircraft.cockpit == null || aircraft.cockpit.IsDetached())
        {
            Debug.Log("[NOVR] Gaze Select tap, no active cockpit or weapon manager.");
            return false;
        }
        // The pick stays here rather than in the native method so the cue's
        // own rules keep applying: the friendly-units option, the live target
        // list, and an empty cue selecting nothing.
        string reason;
        var candidate = physical != null
            ? PhysicalCueCandidates.Find(__instance, physical, true, out reason)
            : TargetCueCandidates.Pick(__instance, out reason)?.unit;
        if (candidate != null)
            __instance.SelectUnit(candidate);
        Debug.Log($"[NOVR] Gaze Select tap, {reason}.");
        return false;
    }
}
