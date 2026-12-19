using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.HarmonyPatches;

internal static class FlightHudVelocityVectorPatch
{
    private const float VelocityVectorProjectionDistance = 1000.0f;
    [HarmonyPatch(typeof(global::FlightHud), "Update")]
    private static class UpdatePatch
    {
        [HarmonyPostfix]
        private static void Postfix(global::FlightHud __instance)
        {
            if (!XRSettings.enabled || !__instance.LegacyHUDVisible)
                return;
            var velocityVector = __instance.velocityVector;
            if (velocityVector == null)
                return;
            var aircraft = __instance.CurrentAircraft;
            if (BootHandler.IsBooting || aircraft == null || aircraft.cockpit == null || aircraft.cockpit.rb == null)
            {
                velocityVector.enabled = false;
                return;
            }

            // The native update decides when the vector is active (10 m/s).
            // Only replace the desktop projection, never its visibility rules.
            if (!velocityVector.gameObject.activeSelf)
                return;
            var velocity = aircraft.cockpit.rb.linearVelocity;
            var cockpitTransform = aircraft.cockpit.transform;

            // FlightHud just wrote desktop pixels. Never display that pose
            // during the gap between an old camera and its replacement.
            var velocityWorldPosition = cockpitTransform.position + velocity * VelocityVectorProjectionDistance;
            if (!VrHudProjection.HudView.TryCapture(out var view) || !view.TryProject(velocityWorldPosition, out var hudPosition))
            {
                velocityVector.enabled = false;
                return;
            }

            velocityVector.transform.SetPositionAndRotation(hudPosition, view.HudRotation);
            velocityVector.enabled = true;
        }
    }
}
