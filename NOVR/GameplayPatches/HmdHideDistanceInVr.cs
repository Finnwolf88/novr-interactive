using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.GameplayPatches;

// Nuclear Option 0.35 hides each helmet readout (speed, altitude, bearing, horizon)
// while it lies within hideDistance of the HUD centre, and now derives that distance
// from "HMD Bearing Angle" in desktop pixels: hmdBearingAngle * (width + height) / 2,
// e.g. 36000. NOVR places the HUD and the head-following HMD on a 1000 m sphere around
// the head, where the readouts are at most ~2000 apart, so they were always hidden.
// In VR, treat the setting as what it says: an angle from the HUD centre, as a chord
// on that sphere.
[HarmonyPatch(typeof(HeadMountedDisplay), nameof(HeadMountedDisplay.RefreshSettings))]
internal static class HmdHideDistanceInVr
{
    private const float HudSphereRadius = 1000f;

    private static readonly AccessTools.FieldRef<HeadMountedDisplay, float> HideDistance =
        AccessTools.FieldRefAccess<HeadMountedDisplay, float>("hideDistance");

    [HarmonyPostfix]
    private static void Postfix(HeadMountedDisplay __instance)
    {
        if (!XRSettings.enabled)
            return;
        var angle = Mathf.Clamp(PlayerSettings.hmdBearingAngle, 0f, 90f);
        HideDistance(__instance) = 2f * HudSphereRadius * Mathf.Sin(angle * 0.5f * Mathf.Deg2Rad);
    }
}
