using UnityEngine;
using NOVR.VrUi.HarmonyPatches;

namespace NOVR.MotionControls;

internal static class GazeCueRay
{
    // Keep the original 3 m reference geometry for angular size and aim.
    private static Vector3 ReferenceCentre => new(0,
        ModConfiguration.Instance.LookCue.CanvasOffsetY * GazeCueSettings.CanvasScale,
        GazeCueSettings.ViewDepthMeters);

    internal static Vector3 Direction(Transform camera) =>
        camera.TransformDirection(ReferenceCentre).normalized;

    internal static void PlaceCanvas(Transform canvas, Transform camera, float distance = VrHudProjection.HudDistance)
    {
        // Stay attached through the pose driver's before-render update. The
        // visible offset ring must lie on the same sphere as the designator
        // and markers in *both* eyes, including at non-zero vertical angles.
        if (canvas.parent != camera)
        {
            canvas.SetParent(camera, false);
            canvas.localRotation = Quaternion.identity;
        }
        var scale = distance / ReferenceCentre.magnitude;
        canvas.localPosition = Vector3.forward * (GazeCueSettings.ViewDepthMeters * scale);
        canvas.localScale = Vector3.one * (GazeCueSettings.CanvasScale * scale);
    }

    internal static void AlignDesignator(Transform designator, Transform camera) =>
        designator.SetPositionAndRotation(
            camera.position + Direction(camera) * VrHudProjection.HudDistance,
            camera.rotation);
}
