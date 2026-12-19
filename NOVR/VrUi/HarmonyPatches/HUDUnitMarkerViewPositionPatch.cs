using System.Collections.Generic;
using HarmonyLib;
using NOVR.VrUi.SpecialBehavior;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using HudView = NOVR.VrUi.HarmonyPatches.VrHudProjection.HudView;

namespace NOVR.VrUi.HarmonyPatches;

// Both the native marker loop and the optional fast path must retire a
// previous frame's image before either gaze or native paint can select it.
internal static class HudMarkerProjection
{
    internal static bool TryResolve(HUDUnitMarker marker, FactionHQ? hq, out Vector3 worldPosition)
    {
        worldPosition = default;
        if (marker.unit == null)
            return false;
        GlobalPosition known;
        if (!marker.outdated)
            known = marker.unit.GlobalPosition();
        else if (hq == null || !hq.TryGetKnownPosition(marker.unit, out known))
            return false;
        worldPosition = known.ToLocalPosition();
        return true;
    }

    internal static bool Place(Image image, Transform marker, in HudView view, Vector3 worldPosition)
    {
        if (!view.TryProject(worldPosition, out var position))
        {
            if (image.enabled)
                image.enabled = false;
            return false;
        }
        marker.position = position;
        if (!image.enabled)
            image.enabled = true;
        return true;
    }
}

// Ensures our hud markers are in our VR UI camera's space.
//
// The game calls UpdatePosition for every unit marker on every frame, so this
// is the mod's hottest patch. Private fields are read through field-reference
// delegates (no reflection or boxing), and everything that is the same for all
// markers in one pass (both camera poses, the shared target-info label) is
// done once per CombatHUD.UpdateMarkers call instead of once per marker.
internal static class HUDUnitMarkerViewPositionPatch
{
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, bool> Hidden =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, bool>("hidden");
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, Transform> MarkerTransform =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, Transform>("_transform");
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, Sprite> Icon =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, Sprite>("icon");
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, float> TimeCreated =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, float>("timeCreated");
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, Color> MarkerColor =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, Color>("color");
    private static readonly AccessTools.FieldRef<global::HUDUnitMarker, bool> Flashing =
        AccessTools.FieldRefAccess<global::HUDUnitMarker, bool>("flashing");
    private static readonly AccessTools.FieldRef<global::CombatHUD, Image> TargetArrow =
        AccessTools.FieldRefAccess<global::CombatHUD, Image>("targetArrow");
    private static readonly AccessTools.FieldRef<global::CombatHUD, Transform> TargetArrowTail =
        AccessTools.FieldRefAccess<global::CombatHUD, Transform>("targetArrowTail");
    private static readonly AccessTools.FieldRef<global::CombatHUD, TextMeshProUGUI> TargetText =
        AccessTools.FieldRefAccess<global::CombatHUD, TextMeshProUGUI>("targetText");
    private static readonly AccessTools.FieldRef<global::CombatHUD, TextMeshProUGUI> TargetInfo =
        AccessTools.FieldRefAccess<global::CombatHUD, TextMeshProUGUI>("targetInfo");
    private static readonly AccessTools.FieldRef<global::CombatHUD, List<global::HUDUnitMarker>> Markers =
        AccessTools.FieldRefAccess<global::CombatHUD, List<global::HUDUnitMarker>>("markers");

    // State of the CombatHUD.UpdateMarkers call in progress, if any.
    private static bool _pass, _passHasView;
    private static HudView _passView;
    private static global::CombatHUD? _passHud;

    // Markers whose image already carries the size style, so the component
    // lookup happens once per marker instead of on every frame. Keyed by the
    // marker with the styled image as value: a replaced image is styled again.
    private static readonly Dictionary<global::HUDUnitMarker, Image> Styled = new();
    private static readonly List<TMP_Text> SharedLabels = new(32);
    private static global::CombatHUD? _styledOwner;

    private static void EnsureStyled(global::HUDUnitMarker marker)
    {
        var image = marker.image;
        if (image == null)
            return;
        if (Styled.TryGetValue(marker, out var styled) && ReferenceEquals(styled, image))
            return;
        // 0.35 creates unitIcon on the desktop UI layer (5) even below the
        // converted canvas. Make a fresh contact visible on its first frame,
        // before the periodic hierarchy sync and native Select processing.
        image.gameObject.layer = (int)LayerHelper.GetVrUiLayer();
        HudElementStyle.Add(image, HudElementKind.Marker);
        Styled[marker] = image;
    }

    // Removed markers would otherwise keep their units alive through this map.
    private static void PruneStyled(global::CombatHUD hud)
    {
        if (!ReferenceEquals(_styledOwner, hud))
        {
            _styledOwner = hud;
            Styled.Clear();
            return;
        }
        var markers = Markers(hud);
        if (markers == null || Styled.Count <= markers.Count + 64)
            return;
        Styled.Clear();
    }

    private static void RotateTargetInfo(global::CombatHUD? hud, Quaternion rotation)
    {
        if (hud == null)
            return;
        var targetInfo = TargetInfo(hud);
        if (targetInfo != null)
            targetInfo.transform.rotation = rotation;
    }

    private static void BillboardTmpChildren(Transform? root, Quaternion rotation)
    {
        if (root == null)
            return;
        SharedLabels.Clear();
        try
        {
            root.GetComponentsInChildren(false, SharedLabels);
            for (var i = 0; i < SharedLabels.Count; i++)
            {
                var label = SharedLabels[i];
                if (label != null)
                    label.transform.rotation = rotation;
            }
        }
        finally
        {
            SharedLabels.Clear();
        }
    }

    private static bool SameRotation(Quaternion a, Quaternion b)
    {
        var dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        return dot > 0.9999f || dot < -0.9999f;
    }

    [HarmonyPatch(typeof(global::CombatHUD), "UpdateMarkers")]
    private static class UpdateMarkersPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void Prefix(global::CombatHUD __instance)
        {
            _passHud = __instance;
            _passHasView = XRSettings.enabled && HudView.TryCapture(out _passView);
            if (_passHasView)
                RotateTargetInfo(_passHud, _passView.HudRotation);
            PruneStyled(__instance);
            _pass = true;
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(global::CombatHUD __instance)
        {
            if (!_passHasView || !XRSettings.enabled || __instance == null)
                return;
            BillboardTmpChildren(__instance.iconLayer, _passView.HudRotation);
        }

        // A finalizer also runs when the game's loop throws, so a failed frame
        // cannot leave a stale view behind for later calls.
        [HarmonyFinalizer]
        private static void Finalizer()
        {
            _pass = false;
            _passHud = null;
        }
    }

    [HarmonyPatch(typeof(global::HUDUnitMarker), nameof(global::HUDUnitMarker.UpdatePosition))]
    private static class UpdatePositionPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(global::HUDUnitMarker __instance, FactionHQ hq, global::GlobalPosition viewPosition, Vector3 cameraForward)
        {
            HudView view;
            global::CombatHUD? hud;
            if (_pass)
            {
                if (!_passHasView)
                    return true;
                view = _passView;
                hud = _passHud;
            }
            else
            {
                // Outside the per-frame pass (a marker positions itself once
                // when it is created): same work, for this one call.
                if (!XRSettings.enabled || !HudView.TryCapture(out view))
                    return true;
                hud = SceneSingleton<global::CombatHUD>.i;
                RotateTargetInfo(hud, view.HudRotation);
            }

            var markerTransform = MarkerTransform(__instance);
            if (__instance.image == null)
                return false;
            EnsureStyled(__instance);
            // CombatHUD has one shared arrow and target label for targetList[0].
            // A later secondary marker must not overwrite the primary bearing.
            var primary = __instance.selected && hud != null && hud.GetTargetList() is { Count: > 0 } targets &&
                targets[0] == __instance.unit;
            if (markerTransform == null || Hidden(__instance) || __instance.unit == null ||
                !HudMarkerProjection.TryResolve(__instance, hq, out var knownWorldPosition))
            {
                if (__instance.image.enabled)
                    __instance.image.enabled = false;
                if (primary)
                    SetTargetArrow(hud, false, Vector3.zero, 0.0f, view);
                return false;
            }
            markerTransform.rotation = view.HudRotation;
            if (__instance.selected)
            {
                if (primary && view.PinToScreenEdge(knownWorldPosition, out var rayToScreen, out var arrowAngle))
                {
                    __instance.image.enabled = false;
                    SetTargetArrow(hud, true, rayToScreen, arrowAngle, view);
                }
                else
                {
                    if (primary)
                        SetTargetArrow(hud, false, Vector3.zero, 0.0f, view);
                    if (!HudMarkerProjection.Place(__instance.image, markerTransform, view, knownWorldPosition))
                        return false;
                }

                if (!__instance.unit.HasRadarEmission())
                    return false;

                if (__instance.unit.radar is Radar radar && radar != null && radar.IsJammed())
                {
                    if (__instance.image.sprite == GameAssets.i.targetUnitSpriteJammed)
                        return false;
                    __instance.image.sprite = GameAssets.i.targetUnitSpriteJammed;
                }
                else
                {
                    if (__instance.image.sprite != GameAssets.i.targetUnitSpriteJammed)
                        return false;
                    __instance.image.sprite = DynamicMap.GetFactionMode(__instance.unit.NetworkHQ) == FactionMode.Friendly
                        ? GameAssets.i.targetUnitSpriteFriendly
                        : Icon(__instance);
                }
            }
            else
            {
                if (!HudMarkerProjection.Place(__instance.image, markerTransform, view, knownWorldPosition))
                    return false;

                if (__instance.fresh)
                {
                    var markerColor = MarkerColor(__instance);
                    var warningColor = ThemeManager.Active.ColorTheme.Warning;
                    var t = Time.timeSinceLevelLoad - TimeCreated(__instance);
                    __instance.image.color = Color.Lerp(markerColor + warningColor, markerColor, t);
                    if (t > 1.0f)
                        __instance.fresh = false;
                }

                if (!Flashing(__instance))
                    return false;
                var flashingColor = MarkerColor(__instance);
                var flashingWarningColor = ThemeManager.Active.ColorTheme.Warning;
                __instance.image.color = Color.Lerp(
                    flashingColor + flashingWarningColor,
                    flashingColor,
                    Mathf.Sin(Time.timeSinceLevelLoad * 20f) + 0.5f);
            }

            return false;
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(global::HUDUnitMarker __instance)
        {
            if (!XRSettings.enabled || __instance == null)
                return;

            HudView view;
            global::CombatHUD? hud;
            if (_pass)
            {
                if (!_passHasView)
                    return;
                view = _passView;
                hud = _passHud;
            }
            else
            {
                if (!HudView.TryCapture(out view))
                    return;
                hud = SceneSingleton<global::CombatHUD>.i;
            }

            var markerTransform = MarkerTransform(__instance);
            if (markerTransform != null)
            {
                var currentRotation = markerTransform.rotation;
                if (!SameRotation(currentRotation, view.HudRotation) &&
                    ((Mathf.Abs(currentRotation.x) < 0.001f && Mathf.Abs(currentRotation.y) < 0.001f) ||
                     Vector3.Dot(currentRotation * Vector3.forward, view.HudRotation * Vector3.forward) < 0.9999f))
                {
                    markerTransform.rotation = view.HudRotation * Quaternion.Euler(0f, 0f, currentRotation.eulerAngles.z);
                }

                if (markerTransform.childCount > 0)
                    BillboardTmpChildren(markerTransform, view.HudRotation);
            }

            if (!_pass && hud != null)
                BillboardTmpChildren(hud.iconLayer, view.HudRotation);
        }



        // Only the selected marker reaches this. Orient the arrow strictly within
        // the HUD tangent plane using PinToScreenEdge's arrowAngle so rear-hemisphere
        // targets never tilt edge-on or flip inward, and update rotation before
        // reading targetArrowTail.position so targetText stays synchronized.
        private static void SetTargetArrow(global::CombatHUD? instance, bool enabled, Vector3 position, float arrowAngle, in HudView view)
        {
            if (instance == null)
                return;
            Behaviour targetArrow = TargetArrow(instance);
            var targetArrowTail = TargetArrowTail(instance);
            Behaviour targetText = TargetText(instance);
            if (targetArrow == null || targetArrowTail == null || targetText == null)
                return;

            targetArrow.enabled = enabled;
            targetText.enabled = enabled;
            targetText.transform.rotation = view.HudRotation;
            if (!enabled)
                return;

            targetArrow.transform.position = position;
            targetArrow.transform.rotation = view.HudRotation * Quaternion.Euler(0.0f, 0.0f, arrowAngle * Mathf.Rad2Deg - 90.0f);
            targetText.transform.position = targetArrowTail.position;
        }
    }

}
