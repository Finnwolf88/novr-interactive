using HarmonyLib;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.HarmonyPatches;

internal static class ThreatItemNotchDirectionPatch
{
    private const float NotchIndicatorDistance = 1000.0f;
    private static readonly AccessTools.FieldRef<global::ThreatItem, global::Missile> ThreatMissile =
        AccessTools.FieldRefAccess<global::ThreatItem, global::Missile>("missile");
    private static readonly AccessTools.FieldRef<global::ThreatItem, GameObject> NotchLine =
        AccessTools.FieldRefAccess<global::ThreatItem, GameObject>("notchLine");
    private static readonly AccessTools.FieldRef<global::ThreatItem, GameObject> NotchIndicator =
        AccessTools.FieldRefAccess<global::ThreatItem, GameObject>("notchIndicator");
    private static readonly AccessTools.FieldRef<global::ThreatItem, Image> NotchIndicatorBox =
        AccessTools.FieldRefAccess<global::ThreatItem, Image>("notchIndicatorBox");
    private static readonly AccessTools.FieldRef<global::ThreatItem, Text> NotchIndicatorLabel =
        AccessTools.FieldRefAccess<global::ThreatItem, Text>("notchIndicatorLabel");
    private static readonly AccessTools.FieldRef<global::ThreatItem, Transform> PlayerAircraftIconTransform =
        AccessTools.FieldRefAccess<global::ThreatItem, Transform>("playerAircraftIconTransform");

    [HarmonyPatch(typeof(global::CombatHUD), nameof(global::CombatHUD.ShowNotchIndicator))]
    private static class PrepareNotchIndicator
    {
        [HarmonyPostfix]
        private static void Postfix(GameObject __result)
        {
            if (__result == null)
                return;
            // These are instantiated after the flight canvas is converted to VR.
            // Parenting alone retains the prefab's original HUD layer, which the
            // VR HUD camera does not render.
            LayerHelper.SetLayerRecursive(__result.transform, LayerHelper.GetVrUiLayer());
            // Keep the game's hollow, sliced box and its authored label below
            // it. Treat this compact widget as one symbol: scaling both drawn
            // meshes around the shared origin preserves its proportions, label
            // spacing and evasion bearing, without altering the RectTransforms.
            HudElementStyle.Add(__result.GetComponent<Image>(), HudElementKind.Marker);
            HudElementStyle.Add(__result.GetComponentInChildren<Text>(), HudElementKind.Marker, __result.transform);
        }
    }

    [HarmonyPatch(typeof(global::ThreatItem), "AlignNotchLine")]
    private static class AlignNotchLinePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(global::ThreatItem __instance)
        {
            var notchLine = NotchLine(__instance);
            var playerAircraftIconTransform = PlayerAircraftIconTransform(__instance);
            var dynamicMap = SceneSingleton<DynamicMap>.i;
            if (notchLine == null || playerAircraftIconTransform == null || dynamicMap == null || dynamicMap.mapImage == null ||
                !TryGetNotchDirection(__instance, out var notchDirection))
                return false;

            var flattenedNotchDirection = new Vector3(notchDirection.x, 0.0f, notchDirection.z);
            if (flattenedNotchDirection.sqrMagnitude <= Mathf.Epsilon)
                return false;

            var notchYawDegrees = Quaternion.LookRotation(flattenedNotchDirection, Vector3.up).eulerAngles.y;
            notchLine.transform.position = playerAircraftIconTransform.position;
            notchLine.transform.rotation = dynamicMap.mapImage.transform.rotation * Quaternion.Euler(0.0f, 0.0f, -notchYawDegrees);

            return false;
        }
    }

    [HarmonyPatch(typeof(global::ThreatItem), "AlignNotchIndicator")]
    private static class AlignNotchIndicatorPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(global::ThreatItem __instance)
        {
            var notchIndicator = NotchIndicator(__instance);
            if (notchIndicator == null)
                return false;
            if (!TryGetNotchDirection(__instance, out var notchDirection))
                return false;

            var missile = ThreatMissile(__instance);
            var combatHud = SceneSingleton<CombatHUD>.i;
            var aircraft = combatHud != null ? combatHud.aircraft : null;
            var mainCamera = APIBus.MainCamera;
            var cockpitHudCamera = APIBus.CockpitHudCamera;
            if (missile == null || aircraft == null || mainCamera == null || cockpitHudCamera == null)
                return false;

            var worldPosition = aircraft.GlobalPosition().ToLocalPosition() + notchDirection * NotchIndicatorDistance;
            if (!VrHudProjection.TryProjectDirectionToCockpitHud(worldPosition, out var hudWorldPosition))
                return false;
            var mainCameraLocalNotchDirection = mainCamera.transform.InverseTransformDirection(notchDirection);
            var hudNotchDirection = cockpitHudCamera.transform.TransformDirection(mainCameraLocalNotchDirection);

            // Keep the evasion bearing relative to the HUD camera, including
            // head translation / recentering, rather than the UI world's origin.
            notchIndicator.transform.position = hudWorldPosition;
            var projectedNotchDirection = Vector3.ProjectOnPlane(hudNotchDirection, cockpitHudCamera.transform.forward);
            Vector3 indicatorUp;
            if (projectedNotchDirection.sqrMagnitude <= Mathf.Epsilon)
            {
                indicatorUp = cockpitHudCamera.transform.up;
            }
            else
            {
                indicatorUp = Vector3.Cross(-cockpitHudCamera.transform.forward, projectedNotchDirection).normalized;
                if (Vector3.Dot(indicatorUp, -cockpitHudCamera.transform.up) > 0.0f)
                    indicatorUp = -indicatorUp;
            }

            notchIndicator.transform.rotation = Quaternion.LookRotation(
                cockpitHudCamera.transform.forward,
                indicatorUp);

            var distance = FastMath.Distance(aircraft.transform.position, missile.transform.position);
            var color = Color.green;
            if (missile.seekerMode == Missile.SeekerMode.activeLock)
                color = Color.Lerp(Color.yellow, Color.red, Mathf.Sin(Time.timeSinceLevelLoad * 20f) + 0.5f);
            else if (missile.seekerMode == Missile.SeekerMode.activeSearch)
                color = Color.Lerp(Color.green, Color.yellow, Mathf.Sin(Time.timeSinceLevelLoad * 10f) + 0.5f);

            var notchIndicatorBox = NotchIndicatorBox(__instance);
            if (notchIndicatorBox != null)
            {
                // Do not replace the native rectangle with full-height lines:
                // those alias badly in the headset and lose the notch-box cue.
                notchIndicatorBox.color = color;
                notchIndicatorBox.raycastTarget = false;
            }

            var notchIndicatorLabel = NotchIndicatorLabel(__instance);
            if (notchIndicatorLabel != null)
            {
                notchIndicatorLabel.text = $"[{missile.GetSeekerType()}] {UnitConverter.DistanceReading(distance)}";
                notchIndicatorLabel.color = color;
                notchIndicatorLabel.raycastTarget = false;
            }

            return false;
        }
    }

    internal static bool TryGetNotchDirection(global::ThreatItem threatItem, out Vector3 notchDirection)
    {
        notchDirection = Vector3.zero;

        var missile = ThreatMissile(threatItem);
        var combatHud = SceneSingleton<CombatHUD>.i;
        var aircraft = combatHud != null ? combatHud.aircraft : null;
        var mainCamera = APIBus.MainCamera;
        if (missile == null || aircraft == null || mainCamera == null)
            return false;

        var evasionPointToTarget = aircraft.GlobalPosition() - missile.GetEvasionPoint();
        if (evasionPointToTarget.sqrMagnitude <= Mathf.Epsilon)
            return false;

        notchDirection = Vector3.ProjectOnPlane(mainCamera.transform.forward, evasionPointToTarget.normalized);
        if (notchDirection.sqrMagnitude <= Mathf.Epsilon)
            notchDirection = Vector3.ProjectOnPlane(aircraft.transform.forward, evasionPointToTarget.normalized);
        if (notchDirection.sqrMagnitude <= Mathf.Epsilon)
            notchDirection = Vector3.Cross(evasionPointToTarget.normalized, Vector3.up);
        if (notchDirection.sqrMagnitude <= Mathf.Epsilon)
            notchDirection = Vector3.Cross(evasionPointToTarget.normalized, Vector3.right);

        if (notchDirection.sqrMagnitude <= Mathf.Epsilon)
            return false;

        notchDirection.Normalize();
        return true;
    }
}
