using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.GameplayPatches;

// Nuclear Option 0.35 defaults to a "Physical3D" HUD: a separate camera draws the
// symbology into a desktop-sized texture and the post-processing renderer blends it
// over the screen. Neither part works in the multi-pass VR camera stack, so in VR
// only the weapon readout was left. NOVR's HUD adapters are built on the legacy
// canvas HUD, which the game still ships: with "Use Legacy HUD" on, start each flight
// in that mode while VR is running. Otherwise PhysicalHudVrCamera draws the new HUD.
[HarmonyPatch(typeof(HUDModeManager), "Awake")]
internal static class LegacyHudInVr
{
    private static readonly AccessTools.FieldRef<HUDModeManager, HUDMode> DefaultMode =
        AccessTools.FieldRefAccess<HUDModeManager, HUDMode>("defaultMode");

    [HarmonyPrefix]
    private static void Prefix(HUDModeManager __instance)
    {
        if (!XRSettings.enabled || !ModConfiguration.Instance.LegacyHudInVr.Value || DefaultMode(__instance) == HUDMode.LegacyCanvas)
            return;
        DefaultMode(__instance) = HUDMode.LegacyCanvas;
        Debug.Log("[NOVR] Using the legacy canvas HUD in VR ('Use Legacy HUD' is on).");
    }
}
