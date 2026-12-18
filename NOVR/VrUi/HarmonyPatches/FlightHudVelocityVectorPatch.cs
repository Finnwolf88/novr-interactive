using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.HarmonyPatches;

internal static class FlightHudVelocityVectorPatch
{
    private const float VelocityVectorProjectionDistance = 1000.0f;
    private static readonly AccessTools.FieldRef<global::FlightHud, Transform> CockpitTransform =
        AccessTools.FieldRefAccess<global::FlightHud, Transform>("cockpitTransform");

    [HarmonyPatch(typeof(global::FlightHud), "Update")]
    private static class UpdatePatch
    {
        [HarmonyPostfix]
        private static void Postfix(global::FlightHud __instance)
        {
            var velocityVector = __instance.velocityVector;
            if (velocityVector == null || !__instance.LegacyHUDVisible)
                return;

            var cockpitTransform = CockpitTransform(__instance);
            // 0.35 removed FlightHud.cockpitRB; the game now reads the aircraft cockpit's rigidbody.
            var aircraft = __instance.CurrentAircraft;
            var cockpitRb = aircraft != null && aircraft.cockpit != null ? aircraft.cockpit.rb : null;
            if (cockpitTransform == null || cockpitRb == null)
                return;

            var velocity = cockpitRb.linearVelocity;
            var active = velocity.sqrMagnitude > 100.0f;
            if (velocityVector.gameObject.activeSelf != active)
                velocityVector.gameObject.SetActive(active);
            if (!active)
                return;

            var mainCamera = APIBus.MainCamera;
            var cockpitHudCamera = APIBus.CockpitHudCamera;
            if (mainCamera == null || cockpitHudCamera == null)
                return;

            var velocityWorldPosition = cockpitTransform.position + velocity * VelocityVectorProjectionDistance;
            if (!VrHudProjection.TryProjectToCockpitHud(velocityWorldPosition, out var hudPosition))
            {
                velocityVector.enabled = false;
                return;
            }

            velocityVector.enabled = true;
            velocityVector.transform.position = hudPosition;
            velocityVector.transform.rotation = cockpitHudCamera.transform.rotation;
        }
    }
}
