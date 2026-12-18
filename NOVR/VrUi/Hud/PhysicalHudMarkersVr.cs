using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOVR.VrUi.Hud;

// The Physical3D HUD draws its unit markers (friendly, hostile, targets) with one
// indirect GPU draw restricted to the game's own HUD overlay camera, so the VR HUD
// camera never received them. Repeat the same draw for the VR HUD camera.
[HarmonyPatch(typeof(PhysicalHUDMarkerManager), nameof(PhysicalHUDMarkerManager.Refresh))]
internal static class PhysicalHudMarkersVr
{
    private static readonly AccessTools.FieldRef<PhysicalHUDMarkerManager, bool> MarkersDrawn =
        AccessTools.FieldRefAccess<PhysicalHUDMarkerManager, bool>("markersDrawn");
    private static readonly AccessTools.FieldRef<PhysicalHUDMarkerManager, Material> MarkerMaterial =
        AccessTools.FieldRefAccess<PhysicalHUDMarkerManager, Material>("markerMaterial");
    private static readonly AccessTools.FieldRef<PhysicalHUDMarkerManager, MaterialPropertyBlock> PropertyBlock =
        AccessTools.FieldRefAccess<PhysicalHUDMarkerManager, MaterialPropertyBlock>("materialPropertyBlock");
    private static readonly AccessTools.FieldRef<PhysicalHUDMarkerManager, GraphicsBuffer> ArgsBuffer =
        AccessTools.FieldRefAccess<PhysicalHUDMarkerManager, GraphicsBuffer>("argsBuffer");
    private static readonly MethodInfo GetQuadMesh = AccessTools.Method(typeof(PhysicalHUDMarkerManager), "GetQuadMesh");
    private static bool _reported;

    [HarmonyPostfix]
    private static void Postfix(PhysicalHUDMarkerManager __instance)
    {
        var camera = PhysicalHudVrCamera.Active;
        if (camera == null || !MarkersDrawn(__instance))
            return;
        var material = MarkerMaterial(__instance);
        var args = ArgsBuffer(__instance);
        if (material == null || args == null || GetQuadMesh.Invoke(null, null) is not Mesh quad)
            return;
        var renderParams = new RenderParams(material)
        {
            matProps = PropertyBlock(__instance),
            camera = camera,
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f),
            layer = (int)LayerHelper.Layers.HUD,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false
        };
        Graphics.RenderMeshIndirect(in renderParams, quad, args);
        if (!_reported)
        {
            _reported = true;
            Debug.Log("[NOVR] Drawing Physical3D HUD unit markers for the VR HUD camera.");
        }
    }
}
