using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.HarmonyPatches;

// Native icons write world XY rotations. Keep their headings in the map plane,
// including when the minimized map is mounted on the tilted 3D console.
[HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.UpdateIcon))]
internal static class UnitMapIconPlanePatch
{
    [HarmonyPostfix]
    private static void Postfix(UnitMapIcon __instance, Transform mapTransform, bool ___orient, TrackingInfo ___trackingInfo)
    {
        if (!XRSettings.enabled || __instance.iconImage == null || mapTransform == null)
            return;
        var icon = __instance.iconImage.transform;
        if (icon != __instance.transform)
            __instance.transform.localRotation = Quaternion.identity;
        if (___orient)
        {
            // Preserve the last known heading for contacts that are not observed.
            if (__instance.unit != null && (___trackingInfo == null || ___trackingInfo.Observed()))
                icon.rotation = mapTransform.rotation * Quaternion.Euler(0, 0, -__instance.unit.transform.eulerAngles.y);
        }
        else
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map?.mapBackground != null)
                icon.rotation = map.mapBackground.transform.rotation;
        }
    }
}

[HarmonyPatch(typeof(AirbaseMapIcon), nameof(AirbaseMapIcon.UpdateIcon))]
internal static class AirbaseMapIconPlanePatch
{
    [HarmonyPostfix]
    private static void Postfix(AirbaseMapIcon __instance)
    {
        if (!XRSettings.enabled || __instance.iconImage == null)
            return;
        var map = SceneSingleton<DynamicMap>.i;
        if (map?.mapBackground == null)
            return;
        if (__instance.iconImage.transform != __instance.transform)
            __instance.transform.localRotation = Quaternion.identity;
        __instance.iconImage.transform.rotation = map.mapBackground.transform.rotation;
    }
}

// Native DynamicMap instantiates map icons at world (0, 0, 0), parents them with
// worldPositionStays = true, and defers UpdateIcon to a 20%-per-frame round-robin.
// In VR, world (0, 0, 0) sits right at VrCockpitHudCamera (between the pilot's eyes)
// and projects inside the tilted cockpit map's 2D RectMask2D clip rect, causing red
// and blue unit icons to flash in the nasal periphery during crowded battles.
internal static class MapIconInitialPlacement
{
    internal static void PlaceImmediately(DynamicMap? map, MapIcon? icon)
    {
        if (!XRSettings.enabled || map == null || icon == null)
            return;

        icon.transform.localPosition = Vector3.zero;
        icon.transform.localRotation = Quaternion.identity;

        var parent = icon.transform.parent;
        if (parent != null && icon.gameObject.layer != parent.gameObject.layer)
            LayerHelper.SetLayerRecursive(icon.transform, (LayerHelper.Layers)parent.gameObject.layer);

        if (map.mapImage == null)
            return;

        var mapTransform = map.mapImage.transform;
        var scaleX = mapTransform.localScale.x;
        if (Mathf.Abs(scaleX) <= Mathf.Epsilon)
            return;

        icon.UpdateIcon(map.mapDisplayFactor, 1f / scaleX, mapTransform, DynamicMap.mapMaximized);
    }
}

// 0.35 replaced SpawnIconForUnit(Unit) -> UnitMapIcon with TrySpawnIcon(Unit, out UnitMapIcon) -> bool.
[HarmonyPatch(typeof(DynamicMap), "TrySpawnIcon")]
internal static class DynamicMapSpawnUnitIconPatch
{
    [HarmonyPostfix]
    private static void Postfix(DynamicMap __instance, bool __result, UnitMapIcon? mapIconScript)
    {
        if (__result)
            MapIconInitialPlacement.PlaceImmediately(__instance, mapIconScript);
    }
}

[HarmonyPatch(typeof(AirbaseMapIcon), nameof(AirbaseMapIcon.SetIcon))]
internal static class AirbaseMapIconInitialPlacementPatch
{
    [HarmonyPostfix]
    private static void Postfix(AirbaseMapIcon __instance) =>
        MapIconInitialPlacement.PlaceImmediately(SceneSingleton<DynamicMap>.i, __instance);
}
