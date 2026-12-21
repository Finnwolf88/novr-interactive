using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NOVR.GameplayPatches;

// Both cameras belong to the flat cockpit instrument, not the headset. The
// prefab's stereo defaults can otherwise affect it before its texture is bound.
[HarmonyPatch(typeof(TargetCam), "Initialize")]
internal static class TargetCamStereoFix
{
    private static readonly AccessTools.FieldRef<TargetCam, Camera> CamField =
        AccessTools.FieldRefAccess<TargetCam, Camera>("cam");

    private static readonly AccessTools.FieldRef<TargetCam, Camera> UiCamField =
        AccessTools.FieldRefAccess<TargetCam, Camera>("UICam");

    [HarmonyPostfix]
    private static void Postfix(TargetCam __instance)
    {
        var cam = CamField(__instance);
        var uiCam = UiCamField(__instance);
        MakeInstrumentCamera(cam);
        MakeInstrumentCamera(uiCam);
        Rendering.CockpitScreenCadence.TrackTarget(cam, uiCam);
        Rendering.LightTargetCamera.Track(cam);
        Rendering.TargetingTiming.Track(cam, uiCam);
    }

    private static void MakeInstrumentCamera(Camera? camera)
    {
        if (camera == null)
            return;
        // The window these cameras draw is a cockpit screen too, showing the
        // outside world.
        Rendering.CockpitScreenFilter.Track(camera.targetTexture, interfaceOnly: false);
        // Unity 6 ignores stereoTargetEye in URP. Opt both instrument
        // cameras out of XR via the pipeline's own camera data.
        var data = camera.GetUniversalAdditionalCameraData();
        if (data != null)
            data.allowXRRendering = false;
    }
}
