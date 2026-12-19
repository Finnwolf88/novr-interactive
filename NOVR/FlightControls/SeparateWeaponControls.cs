using System.Collections.Generic;
using HarmonyLib;

namespace NOVR.MotionControls;

// The game's normal Pilot.Fire path has already applied pilot strength, menu
// safety and cockpit checks. Split only the local VR request here, preserving
// selection, target lists, native station safety, reloads and network commands.
[HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
internal static class SeparateWeaponControls
{
    [HarmonyPrefix]
    private static bool Prefix(WeaponManager __instance, List<Unit> ___targetList)
    {
        var actions = ControllerActions.Instance;
        if (actions == null || !actions.HasCurrentSample || !(actions.GunsHeld || actions.WeaponReleaseHeld) ||
            GameManager.playerInput == null || GameManager.playerInput.GetButton("Fire") ||
            !GameManager.GetLocalAircraft(out var aircraft) || aircraft.weaponManager != __instance)
            return true;

        // The adapter augments PilotPlayerState only. The direct Rewired
        // check above therefore preserves simultaneous HOTAS fire. The
        // optional VR Fire Selected binding can also coexist with split fire.
        var selectedGun = __instance.currentWeaponStation != null && __instance.currentWeaponStation.WeaponInfo.gun;
        if (selectedGun)
            return actions.GunsHeld || actions.FireSelectedHeld;

        if (actions.GunsHeld && !aircraft.remoteSim)
        {
            var target = ___targetList.Count > 0 ? ___targetList[0] : null;
            foreach (var station in aircraft.weaponStations)
                if (station.WeaponInfo.gun && station.TurretCount() == 0 && !station.SafetyIsOn(aircraft) && station.Ready())
                    station.Fire(aircraft, target);
        }
        // A never fires guns. Non-gun weapons retain the game's ordinary
        // launch/lock/salvo behavior; holding trigger cannot launch a missile.
        return actions.WeaponReleaseHeld || actions.FireSelectedHeld;
    }
}
