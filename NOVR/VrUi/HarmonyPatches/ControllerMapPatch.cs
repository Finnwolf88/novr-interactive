using HarmonyLib;
using NOVR.MotionControls;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

namespace NOVR.VrUi.HarmonyPatches;

internal static class ControllerMapPatch
{
    private static readonly MaximizedMapCommandInput CommandInput = new();
    private static bool _inMapControls;
    private static bool _inIconClick;
    private static bool _issueOrder;
    private static DynamicMap? _sampledMap;

    private static bool Commandable(MapIcon? selected) =>
        selected is UnitMapIcon icon && icon != null && icon.unit != null && !icon.unit.disabled &&
        icon.unit is ICommandable commandable && commandable.UnitCommand != null &&
        DynamicMap.GetFactionMode(icon.unit.NetworkHQ) == FactionMode.Friendly;

    // Native 0.35 starts an order only if the first icon is commandable.
    internal static bool CanCommand(DynamicMap? map) =>
        map != null && GameManager.gameState != GameState.Editor &&
        map.selectedIcons != null && map.selectedIcons.Count > 0 && Commandable(map.selectedIcons[0]);

    // Native Target Cancel can clear every icon in a mixed list, even if
    // the first item is a weapon target. Protect the entire selection.
    internal static bool HasCommandSelection(DynamicMap? map)
    {
        if (map != null && map.selectedIcons != null)
            foreach (var icon in map.selectedIcons)
                if (Commandable(icon))
                    return true;
        return false;
    }

    private static bool ValidDestination(DynamicMap map, VrUiCursor cursor)
    {
        // The map backing extends into empty space around the terrain. Native
        // right-click clears the route before checking the selected unit.
        if (map.mapImage == null || map.mapBackground == null ||
            map.mapImage.transform is not RectTransform image)
            return false;
        var bounds = map.mapBackground.rectTransform;
        var point = cursor.CursorPosition;
        return bounds.rect.Contains(bounds.InverseTransformPoint(point)) &&
            image.rect.Contains(image.InverseTransformPoint(point));
    }

    private static void SampleMaximizedMapInput(VrUiCursor? cursor, out ControllerSample pointerHand, out ControllerSample otherHand)
    {
        var pointerLeft = cursor?.PointerHandLeft == true;
        pointerHand = TrackedControllers.Read(pointerLeft);
        otherHand = TrackedControllers.Read(!pointerLeft);
        var map = SceneSingleton<DynamicMap>.i;
        if (_sampledMap != map)
        {
            CommandInput.Reset();
            _sampledMap = map;
        }
        var bindings = ModConfiguration.Instance.ControllerBindings;
        if (!CommandInput.BeginFrame(Time.frameCount, pointerLeft, bindings.ChangeVersion))
            return;

        const CursorFlags mapFlags = CursorFlags.Map | CursorFlags.CameraControlUI | CursorFlags.SelectionMenu;
        var mapReady = DynamicMap.mapMaximized && cursor?.ControllerOverMap == true &&
            (CursorManager.GetFlags() & ~mapFlags) == CursorFlags.None &&
            !cursor.ControllerOverSelectable && !WristMenu.IsOpen && !GameplayUI.GameIsPaused &&
            ControllerActions.MapAccessAvailable && TrackedControllers.Available;
        var pointerAvailable = mapReady && pointerHand.Valid && !NativeHandOptionWheel.OwnsHand(pointerLeft);
        var otherAvailable = mapReady && otherHand.Valid && !NativeHandOptionWheel.OwnsHand(!pointerLeft);
        var selecting = cursor?.ControllerTriggerCapture == true;
        CommandInput.Update(mapReady, cursor?.ControllerOverSelectable == true, pointerAvailable,
            pointerHand.Grip, pointerHand.Primary, otherAvailable, otherHand.Grip, bindings.AllowPrimaryOrder, selecting);
        CommandInput.UpdateSticks(pointerAvailable && pointerHand.HasAxis && !selecting, pointerHand.Axis.x, pointerHand.Axis.y,
            otherAvailable && otherHand.HasAxis && !selecting, otherHand.Axis.x, otherHand.Axis.y);
    }

    [HarmonyPatch(typeof(DynamicMap), "MapControls")]
    private static class MapControls
    {
        [HarmonyPrefix]
        private static void Prefix(DynamicMap __instance, ref Vector2 ___positionOffset, System.Action? ___onMapChanged)
        {
            var cursor = VrUiCursor.I;
            SampleMaximizedMapInput(cursor, out var pointerHand, out var otherHand);
            _inMapControls = DynamicMap.mapMaximized && cursor?.ControllerOverMap == true;
            if (!_inMapControls)
                return;
            _issueOrder = CommandInput.CommandPressed && CanCommand(__instance) && ValidDestination(__instance, cursor!);
            if (_issueOrder)
                InteractionHaptics.Pulse(pointerHand.Device, .20f, .025f);
            if (CommandInput.ZoomReady)
            {
                var zoom = PointerGeometry.Zoom(__instance.GetZoomLevel(), pointerHand.Axis.y, Time.unscaledDeltaTime);
                if (!Mathf.Approximately(zoom, __instance.GetZoomLevel()))
                    __instance.SetZoomLevel(zoom);
            }
            if (CommandInput.PanReady)
            {
                var pan = new Vector2(FlightControlMath.Axis(otherHand.Axis.x, 0.2f, 1), FlightControlMath.Axis(otherHand.Axis.y, 0.2f, 1));
                ___positionOffset += pan * (300f * Mathf.Min(Time.unscaledDeltaTime, 0.05f) / Mathf.Max(1, __instance.GetZoomLevel()));
                if (pan.sqrMagnitude > 0)
                    ___onMapChanged?.Invoke();
            }
        }

        [HarmonyFinalizer]
        private static void Finalizer() => _inMapControls = _issueOrder = false;
    }

    [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
    private static class IconClickModifier
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            var cursor = VrUiCursor.I;
            if (!DynamicMap.mapMaximized || cursor?.ControllerOverMap != true)
                return;
            SampleMaximizedMapInput(cursor, out _, out _);
            _inIconClick = true;
        }

        [HarmonyFinalizer]
        private static void Finalizer() => _inIconClick = false;
    }

    [HarmonyPatch(typeof(Input), nameof(Input.GetMouseButtonDown), new[] { typeof(int) })]
    private static class MapRightClickOrderPatch
    {
        [HarmonyPostfix]
        private static void Postfix(int __0, ref bool __result)
        {
            if (_inMapControls && __0 == 1 && _issueOrder)
            {
                _issueOrder = false;
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(Input), nameof(Input.GetKey), new[] { typeof(KeyCode) })]
    private static class MapShiftChainPatch
    {
        [HarmonyPostfix]
        private static void Postfix(KeyCode __0, ref bool __result)
        {
            if ((_inMapControls || _inIconClick) && __0 == KeyCode.LeftShift && CommandInput.AppendHeld)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(DynamicMap), "SetZoomLevel")]
    private static class Zoom
    {
        [HarmonyPrefix]
        private static bool Prefix(DynamicMap __instance, float __0, ref Vector2 ___positionOffset, Vector2 ___stationaryOffset, System.Action? ___onMapChanged)
        {
            // 0.35 stores onMapChanged on each map instance. Notify the
            // injected delegate once for each accepted VR zoom.
            if (!UnityEngine.XR.XRSettings.enabled)
                return true;
            if (!FlightControlMath.IsFinite(__0))
                return false;
            // Cockpit zoom stays centered on the aircraft.
            if (CockpitMapNavigation.TrySetZoom(__instance, __0))
            {
                ___onMapChanged?.Invoke();
                return false;
            }
            if (!DynamicMap.mapMaximized && CockpitMapWidget.Owns(__instance.transform))
            {
                var previous = __instance.GetZoomLevel();
                if (previous <= 0 || !FlightControlMath.IsFinite(previous))
                    return false;
                var zoom = Mathf.Clamp(__0, 1, 12);
                __instance.mapImage.transform.localScale *= zoom / previous;
                __instance.mapScaleCenter.localScale = Vector3.one * zoom;
                ___onMapChanged?.Invoke();
                return false;
            }
            var cursor = VrUiCursor.I;
            if (cursor?.ControllerOverMap != true)
                return true;
            var oldScale = __instance.GetZoomLevel();
            if (oldScale <= 0 || !FlightControlMath.IsFinite(oldScale))
                return false;
            var image = __instance.mapImage.transform;
            var anchor = cursor.CursorPosition;
            var localAnchor = image.InverseTransformPoint(anchor);
            var newScale = Mathf.Clamp(__0, 1, 40);
            image.localScale *= newScale / oldScale;
            image.position += anchor - image.TransformPoint(localAnchor);
            __instance.mapScaleCenter.localScale = Vector3.one * newScale;
            // Preserve the point under the laser when native MapControls lays out the map.
            ___positionOffset = -___stationaryOffset - (Vector2)image.localPosition / image.localScale.x;
            ___onMapChanged?.Invoke();
            return false;
        }
    }
}
