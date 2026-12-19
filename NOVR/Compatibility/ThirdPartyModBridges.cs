using System;
using System.Reflection;
using HarmonyLib;
using NOVR.VrUi.HarmonyPatches;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.Compatibility;

// Optional runtime Harmony bridges for third-party mods whose flat-screen
// assumptions conflict with OpenXR stereo HUD projection. Installed without
// compile-time mod dependencies and isolated per mod so upstream changes
// degrade gracefully without breaking NOVR startup.
internal static class ThirdPartyModBridges
{
    private const string BridgeHarmonyId = "deltawing.novr.mod-bridges";
    private const float ObjectiveDotModeMaxAngleDegrees = 10.0f;
    private const float ObjectiveDotLabelOffsetPixels = 25.0f;
    private const float ObjectiveSizeIndicatorScale = 0.18f;

    private static Harmony? _harmony;
    private static bool _funnelBridged;
    private static bool _noOptBridged;
    private static bool _frameLimiterBridged;

    private static AccessTools.FieldRef<global::HUDUnitMarker, Transform>? _markerTransform;
    private static AccessTools.FieldRef<global::CombatHUD, TextMeshProUGUI>? _targetInfo;
    private static AccessTools.FieldRef<global::ObjectiveOverlay, Image>? _objectivePointer;
    private static AccessTools.FieldRef<global::ObjectiveOverlay, Image>? _objectiveDot;
    private static AccessTools.FieldRef<global::ObjectiveOverlay, Image>? _sizeIndicator;
    private static AccessTools.FieldRef<global::ObjectiveOverlay, TextMeshProUGUI>? _objectiveInfo;
    private static AccessTools.FieldRef<global::ObjectiveOverlay, Transform>? _pointerTail;

    private static bool _fastPassActive;
    private static bool _fastPassHasView;
    private static VrHudProjection.HudView _fastPassView;
    private static FactionHQ? _fastPassHq;

    internal static void Install()
    {
        if (!_funnelBridged)
            TryInstallFunnelGunSightBridge();
        if (!_noOptBridged)
            TryInstallNoOptimisationBridge();
        if (!_frameLimiterBridged)
            TryInstallNoFrameLimiterBridge();
    }

    private static Harmony GetHarmony() => _harmony ??= new Harmony(BridgeHarmonyId);

    private static Type? FindLoadedType(string fullName)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (var i = 0; i < assemblies.Length; i++)
        {
            try
            {
                var type = assemblies[i].GetType(fullName, throwOnError: false);
                if (type != null)
                    return type;
            }
            catch
            {
                // Ignore dynamic or partially loaded assemblies.
            }
        }
        return null;
    }

    private static void TryInstallFunnelGunSightBridge()
    {
        try
        {
            var patchType = FindLoadedType("FunnelGunSight.CombatHUDPatch");
            if (patchType == null)
                return;

            var prefix = new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(SkipWhenVrActivePrefix));
            var patched = 0;
            patched += TryPatchPrefix(patchType, "HideNativePipAfterUpdate", prefix);
            patched += TryPatchPrefix(patchType, "HideMarkerUnderTargetCircle", prefix);
            patched += TryPatchPrefix(patchType, "HideMarkerImage", prefix);

            _funnelBridged = true;
            if (patched > 0)
            {
                Debug.Log("[NOVR] FunnelGunSight detected: retaining 3D VR gun pipper because OnGUI sights render only on the desktop mirror.");
            }
        }
        catch (Exception exception)
        {
            _funnelBridged = true;
            Debug.LogWarning("[NOVR] FunnelGunSight compatibility bridge skipped: " + exception.Message);
        }
    }

    private static void TryInstallNoFrameLimiterBridge()
    {
        try
        {
            var pluginType = FindLoadedType("NOFrameLimiter.Plugin");
            if (pluginType == null)
                return;

            var prefix = new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(SkipWhenVrActivePrefix));
            var patched = TryPatchPrefix(pluginType, "Update", prefix);
            _frameLimiterBridged = true;
            if (patched > 0)
                Debug.Log("[NOVR] NOFrameLimiter detected: bypassing desktop FPS cap while VR is active.");
        }
        catch (Exception exception)
        {
            _frameLimiterBridged = true;
            Debug.LogWarning("[NOVR] NOFrameLimiter compatibility bridge skipped: " + exception.Message);
        }
    }

    private static void TryInstallNoOptimisationBridge()
    {
        try
        {
            var hudOptType = FindLoadedType("NO_OPT.Client.ClientHudOptimisation");
            var objOptType = FindLoadedType("NO_OPT.Client.ClientObjectiveHudOptimisation");
            if (hudOptType == null && objOptType == null)
                return;

            var patched = 0;
            var combatHudPatches = hudOptType?.GetNestedType("CombatHudPatches", BindingFlags.Public | BindingFlags.NonPublic);
            if (combatHudPatches != null)
            {
                _markerTransform ??= AccessTools.FieldRefAccess<global::HUDUnitMarker, Transform>("_transform");
                _targetInfo ??= AccessTools.FieldRefAccess<global::CombatHUD, TextMeshProUGUI>("targetInfo");

                var updateMarkersPrefix = combatHudPatches.GetMethod(
                    "CombatHUDUpdateMarkersPrefix",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (updateMarkersPrefix != null)
                {
                    GetHarmony().Patch(
                        updateMarkersPrefix,
                        prefix: new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(BeginNoOptMarkerPass)),
                        finalizer: new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(EndNoOptMarkerPass)));
                }

                patched += TryPatchPrefix(
                    combatHudPatches,
                    "FastReproject",
                    new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(FastReprojectPrefix)));
            }

            if (objOptType != null)
            {
                _objectivePointer ??= AccessTools.FieldRefAccess<global::ObjectiveOverlay, Image>("objectivePointer");
                _objectiveDot ??= AccessTools.FieldRefAccess<global::ObjectiveOverlay, Image>("objectiveDot");
                _sizeIndicator ??= AccessTools.FieldRefAccess<global::ObjectiveOverlay, Image>("sizeIndicator");
                _objectiveInfo ??= AccessTools.FieldRefAccess<global::ObjectiveOverlay, TextMeshProUGUI>("objectiveInfo");
                _pointerTail ??= AccessTools.FieldRefAccess<global::ObjectiveOverlay, Transform>("pointerTail");

                patched += TryPatchPrefix(
                    objOptType,
                    "FastUpdateObjectiveOverlay",
                    new HarmonyMethod(typeof(ThirdPartyModBridges), nameof(FastUpdateObjectiveOverlayPrefix)));
            }

            _noOptBridged = true;
            if (patched > 0)
            {
                Debug.Log("[NOVR] Apul.NO_Optimisation detected: bridging throttled HUD marker and objective reprojection to 3D VR.");
            }
        }
        catch (Exception exception)
        {
            _noOptBridged = true;
            Debug.LogWarning("[NOVR] Apul.NO_Optimisation compatibility bridge skipped: " + exception.Message);
        }
    }

    private static int TryPatchPrefix(Type owner, string methodName, HarmonyMethod prefix)
    {
        var method = owner.GetMethod(methodName, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null)
            return 0;
        GetHarmony().Patch(method, prefix: prefix);
        return 1;
    }

    private static bool SkipWhenVrActivePrefix() => !XRSettings.enabled;

    private static void BeginNoOptMarkerPass(global::CombatHUD? __0)
    {
        if (!XRSettings.enabled)
        {
            _fastPassActive = false;
            _fastPassHasView = false;
            _fastPassHq = null;
            return;
        }

        _fastPassActive = true;
        _fastPassHasView = VrHudProjection.HudView.TryCapture(out _fastPassView);
        _fastPassHq = __0 != null && __0.aircraft != null ? __0.aircraft.NetworkHQ : null;
        if (_fastPassHasView && __0 != null && _targetInfo != null)
        {
            var targetInfo = _targetInfo(__0);
            if (targetInfo != null)
                targetInfo.transform.rotation = _fastPassView.HudRotation;
        }
    }

    private static void EndNoOptMarkerPass()
    {
        _fastPassActive = false;
        _fastPassHasView = false;
        _fastPassHq = null;
    }

    private static bool FastReprojectPrefix(global::HUDUnitMarker? __0)
    {
        if (!XRSettings.enabled)
            return true;

        VrHudProjection.HudView view;
        if (_fastPassActive)
        {
            if (!_fastPassHasView)
                return true;
            view = _fastPassView;
        }
        else if (!VrHudProjection.HudView.TryCapture(out view))
        {
            return true;
        }

        if (__0 == null || __0.image == null)
            return false;

        var markerTransform = _markerTransform != null ? _markerTransform(__0) : __0.image.transform;
        var hq = _fastPassHq;
        if (__0.outdated && hq == null)
        {
            var hud = SceneSingleton<global::CombatHUD>.i;
            hq = hud != null && hud.aircraft != null ? hud.aircraft.NetworkHQ : null;
        }
        if (markerTransform == null || !HudMarkerProjection.TryResolve(__0, hq, out var knownWorldPosition))
        {
            if (__0.image.enabled)
                __0.image.enabled = false;
            return false;
        }
        markerTransform.rotation = view.HudRotation;
        HudMarkerProjection.Place(__0.image, markerTransform, view, knownWorldPosition);
        return false;
    }

    private static bool FastUpdateObjectiveOverlayPrefix(global::ObjectiveOverlay? __0, global::MissionPosition.PositionResult __1)
    {
        if (!XRSettings.enabled)
            return true;

        var mainCamera = APIBus.MainCamera;
        var cockpitHudCamera = APIBus.CockpitHudCamera;
        if (mainCamera == null || cockpitHudCamera == null)
            return true;
        if (__0 == null || _objectivePointer == null || _objectiveDot == null ||
            _sizeIndicator == null || _objectiveInfo == null || _pointerTail == null)
            return true;

        var objectivePointer = _objectivePointer(__0);
        var objectiveDot = _objectiveDot(__0);
        var sizeIndicator = _sizeIndicator(__0);
        var objectiveInfo = _objectiveInfo(__0);
        var pointerTail = _pointerTail(__0);
        if (objectivePointer == null || objectiveDot == null || sizeIndicator == null ||
            objectiveInfo == null || pointerTail == null)
            return true;

        if (!objectiveInfo.enabled)
            objectiveInfo.enabled = true;

        var vrUiLayer = LayerHelper.GetVrUiLayer();
        if (objectiveInfo.gameObject.layer != (int)vrUiLayer)
        {
            LayerHelper.SetLayerRecursive(__0.transform, vrUiLayer);
            LayerHelper.SetLayerRecursive(objectiveInfo.transform, vrUiLayer);
            var labelScale = objectiveInfo.transform.localScale;
            if (Mathf.Approximately(labelScale.z, 0.0f))
                objectiveInfo.transform.localScale = new Vector3(labelScale.x, labelScale.y, 1.0f);
        }

        var hudRotation = cockpitHudCamera.transform.rotation;
        var worldPosition = __1.Position.ToLocalPosition();
        var offScreen = NavigationHudProjection.PinToEdge(worldPosition, out var hudPosition, out var arrowAngle);

        objectivePointer.transform.position = hudPosition;
        objectivePointer.transform.rotation = hudRotation * Quaternion.Euler(0.0f, 0.0f, arrowAngle * Mathf.Rad2Deg - 90.0f);
        objectiveDot.transform.position = hudPosition;
        objectiveDot.transform.rotation = hudRotation;

        var dotMode = !offScreen && Vector3.Angle(mainCamera.transform.forward, __1.Direction) <= ObjectiveDotModeMaxAngleDegrees;
        if (objectivePointer.enabled == dotMode)
            objectivePointer.enabled = !dotMode;
        if (objectiveDot.enabled != dotMode)
            objectiveDot.enabled = dotMode;

        objectiveInfo.transform.rotation = hudRotation;
        UpdateObjectiveSizeIndicator(sizeIndicator, __1, worldPosition, hudPosition, hudRotation, offScreen, mainCamera);

        objectiveInfo.transform.position = offScreen
            ? NavigationHudProjection.LabelPosition(hudPosition, objectiveInfo)
            : dotMode
                ? hudPosition - cockpitHudCamera.transform.up * VrHudProjection.ReferencePixelsToHudDistance(
                    ObjectiveDotLabelOffsetPixels * ModConfiguration.Instance.MarkerScale.Value)
                : pointerTail.position;
        return false;
    }

    private static void UpdateObjectiveSizeIndicator(
        Image sizeIndicator,
        global::MissionPosition.PositionResult result,
        Vector3 worldPosition,
        Vector3 hudPosition,
        Quaternion hudRotation,
        bool offScreen,
        Camera mainCamera)
    {
        var range = result.Range.GetValueOrDefault();
        var distance = result.Distance == 0.0f ? 0.01f : result.Distance;
        var nativeDiameter = sizeIndicator.rectTransform.rect.height;
        var parent = sizeIndicator.transform.parent;
        var parentScale = parent != null ? parent.lossyScale.y : 1.0f;

        if (offScreen || range <= 0.0f || nativeDiameter <= Mathf.Epsilon || parentScale <= Mathf.Epsilon ||
            !VrHudProjection.TryProjectToCockpitHud(worldPosition + mainCamera.transform.right * range, out var edgeHudPosition))
        {
            if (sizeIndicator.enabled)
                sizeIndicator.enabled = false;
            return;
        }

        var hudRadius = Vector3.Distance(hudPosition, edgeHudPosition);
        if (!sizeIndicator.enabled)
            sizeIndicator.enabled = true;
        sizeIndicator.transform.position = hudPosition;
        sizeIndicator.transform.rotation = hudRotation;
        sizeIndicator.transform.localScale = Vector3.one * (ObjectiveSizeIndicatorScale * 2.0f * hudRadius / (nativeDiameter * parentScale));
        sizeIndicator.color = sizeIndicator.color.WithAlpha(Mathf.Clamp01(range * 20.0f / distance - 0.5f));
    }
}
