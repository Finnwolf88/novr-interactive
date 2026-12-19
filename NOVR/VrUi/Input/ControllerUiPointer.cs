using NOVR.MotionControls;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOVR.VrUi;

// Uses the controller ray itself, not a ray reconstructed from the centre eye.
// Standard UGUI pointer events keep buttons, dropdowns, scrolling and dragging working.
internal sealed class ControllerUiPointer
{
    private readonly PointerHandSelection _hands = new();
    private bool _mapOpen, _ordering;
    private ControllerButtonGate Trigger => _hands.Trigger;
    private PointerEventData? _event;
    private EventSystem? _system;
    private GameObject? _lastPress;
    private Transform? _dragSurface;
    private Camera? _dragCamera;
    private Vector3 _dragPointLocal;
    private readonly bool[] _hasPose = new bool[2];
    private readonly Vector3[] _positions = new Vector3[2];
    private readonly Quaternion[] _rotations = new Quaternion[2];
    internal Ray Ray
    {
        get; private set;
    }
    internal Vector3 HitPosition
    {
        get; private set;
    }
    internal bool Held => Trigger.Held;
    internal bool Pressed => Trigger.Pressed;
    internal bool InputPressed => _hands.InputPressed;
    internal bool LeftHand => _hands.Left;
    internal bool TriggerCapture => Trigger.Held || Trigger.Released;
    internal bool Capturing => TriggerCapture || _ordering;
    internal Vector2 Scroll
    {
        get; private set;
    }
    internal bool OverInteractive
    {
        get; private set;
    }
    internal bool OverSelectable
    {
        get; private set;
    }
    internal bool OverMap
    {
        get; private set;
    }

    internal bool Update(Camera camera)
    {
        if (!Prepare(camera))
            return false;
        Dispatch(camera);
        return true;
    }

    // Observe button edges even while the mouse owns the UI. Dispatch only
    // after ownership is decided, so a takeover click is neither lost nor sent twice.
    internal bool Prepare(Camera camera, bool inputAllowed = true, bool blockHandoff = false)
    {
        var settings = ModConfiguration.Instance;
        var leftHand = TrackedControllers.Read(true);
        var rightHand = TrackedControllers.Read(false);
        // A dropped trigger path cancels the gesture. Its fallback value of
        // zero must never click the previously pressed control on release.
        static bool Available(ControllerSample hand, bool left) =>
            hand.Valid && (hand.UnavailableButtons & (1 << (int)ControllerButton.Trigger)) == 0 &&
            !HelmetNightVision.OwnsHand(left) && !NativeHandOptionWheel.OwnsHand(left);
        var leftAvailable = Available(leftHand, true);
        var rightAvailable = Available(rightHand, false);
        if (!inputAllowed || !settings.ControllerBindings.PointerEnabled.Value || (!leftAvailable && !rightAvailable) || EventSystem.current == null)
        {
            Cancel();
            return false;
        }
        if (_mapOpen != DynamicMap.mapMaximized)
        {
            Cancel();
            _mapOpen = DynamicMap.mapMaximized;
        }
        if (_system != EventSystem.current)
        {
            Cancel();
            _system = EventSystem.current;
            _event = new PointerEventData(_system) { pointerId = -101, button = PointerEventData.InputButton.Left };
        }
        // Another menu can remain open when a page or dragged setting is
        // hidden. Cancel its capture now so holding the trigger cannot resume
        // the old drag if that page is shown again before the trigger releases.
        if (Unavailable(_event!.pointerPress) || Unavailable(_event.pointerDrag) ||
            _dragSurface is not null && (_dragSurface == null || _dragCamera == null))
            Cancel();
        if (!leftAvailable)
            _hasPose[0] = false;
        if (!rightAvailable)
            _hasPose[1] = false;
        var leftRay = leftAvailable ? HandRay(camera, leftHand, 0) : default;
        var rightRay = rightAvailable ? HandRay(camera, rightHand, 1) : default;
        var previousLeft = _hands.Left;
        // A grip may be issuing a move or appending a waypoint. Resolve this
        // before switching lasers, including a simultaneous trigger and grip.
        var ordering = _mapOpen && (leftAvailable && leftHand.Grip > .35f || rightAvailable && rightHand.Grip > .35f ||
            settings.ControllerBindings.AllowPrimaryOrder &&
            (previousLeft ? leftAvailable && leftHand.Primary : rightAvailable && rightHand.Primary));
        _hands.Update(leftAvailable, leftHand.Trigger, rightAvailable, rightHand.Trigger,
            blockHandoff || ordering || _ordering);
        _ordering = ordering;
        if (previousLeft != _hands.Left)
        {
            Release(true);
            SetHover(null);
        }
        if (!(_hands.Left ? leftAvailable : rightAvailable))
        {
            // Keep observing the other hand's edges while the selected hand is
            // unavailable. Hover or restored tracking alone cannot take over.
            Release(true);
            SetHover(null);
            OverMap = OverInteractive = OverSelectable = false;
            Scroll = Vector2.zero;
            return false;
        }
        Ray = _hands.Left ? leftRay : rightRay;
        return true;
    }

    internal void Dispatch(Camera camera)
    {
        var hand = TrackedControllers.Read(_hands.Left);
        var hit = Raycast(Ray, camera);
        HitPosition = hit.gameObject != null ? hit.worldPosition : Ray.GetPoint(5);
        var eventCamera = hit.module != null ? hit.module.eventCamera ?? camera : camera;
        var screen = (Vector2)eventCamera.WorldToScreenPoint(HitPosition, Camera.MonoOrStereoscopicEye.Mono);
        if (_dragSurface != null && _dragCamera != null)
        {
            // A centre-eye projection of a different-depth hit (or the 5 m
            // no-hit fallback) is not the controller ray's slider position.
            // Keep the press surface, even outside its bounds; UGUI clamps the
            // value. Store the last local point for parallel/backward rays and
            // follow the surface if a menu is repositioned while dragging.
            var plane = new Plane(_dragSurface.forward, _dragSurface.position);
            if (plane.Raycast(Ray, out var distance) && FlightControlMath.IsFinite(distance) && distance >= .02f && distance <= 20f)
                _dragPointLocal = _dragSurface.InverseTransformPoint(Ray.GetPoint(distance));
            HitPosition = _dragSurface.TransformPoint(_dragPointLocal);
            screen = (Vector2)_dragCamera.WorldToScreenPoint(HitPosition, Camera.MonoOrStereoscopicEye.Mono);
        }
        var data = _event!;
        data.delta = screen - data.position;
        data.position = screen;
        data.pointerCurrentRaycast = hit;
        OverInteractive = Interactive(hit.gameObject);
        OverSelectable = SelectableWidget(hit.gameObject);
        OverMap = IsMap(hit.gameObject);
        SetHover(hit.gameObject);
        // UGUI scroll is in wheel steps. Use elapsed time, not frame count.
        Scroll = new Vector2(0, FlightControlMath.Axis(hand.Axis.y, 0.2f, 1) * 12f * Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        data.scrollDelta = Scroll;
        // UGUI still finds handlers on a disabled Selectable. Sending Down
        // would play a click and capture a drag for an unavailable control.
        if (Trigger.Pressed && !Unavailable(hit.gameObject))
        {
            Press(camera);
            var preview = data.pointerPress != null ? data.pointerPress.GetComponent<FeedbackPreviewButton>() : null;
            if (preview != null)
                preview.Arm(_hands.Left, hand.Device);
            else if (data.pointerPress != null || data.pointerDrag != null)
                InteractionHaptics.Pulse(hand.Device, InteractionCue.Click);
        }
        if (Trigger.Held)
            Drag();
        if (Trigger.Released)
            Release(false);
        if (Scroll.sqrMagnitude > 0 && !OverMap && hit.gameObject != null && !data.dragging)
            ExecuteEvents.ExecuteHierarchy(hit.gameObject, data, ExecuteEvents.scrollHandler);
    }

    private static bool SelectableWidget(GameObject? target)
    {
        if (target == null)
            return false;
        // Disabled widgets also block map orders through their bounds.
        return target.GetComponentInParent<Selectable>() != null;
    }
    // The projected mouse and the hand ray should indicate the same targets.
    internal static bool Interactive(GameObject? target)
    {
        if (target == null || !target.activeInHierarchy)
            return false;
        var selectable = target.GetComponentInParent<Selectable>();
        if (selectable != null)
            return selectable.isActiveAndEnabled && selectable.IsInteractable();
        return ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) != null ||
            ExecuteEvents.GetEventHandler<IPointerDownHandler>(target) != null ||
            ExecuteEvents.GetEventHandler<IDragHandler>(target) != null || ExecuteEvents.GetEventHandler<IScrollHandler>(target) != null;
    }
    private static bool Unavailable(GameObject? target)
    {
        // A destroyed Unity object still has a managed reference.
        if (target is null)
            return false;
        if (target == null || !target.activeInHierarchy)
            return true;
        var selectable = target.GetComponentInParent<Selectable>();
        return selectable != null && (!selectable.isActiveAndEnabled || !selectable.IsInteractable());
    }
    private static bool IsMap(GameObject? target)
    {
        var map = SceneSingleton<DynamicMap>.i;
        if (!DynamicMap.mapMaximized || target == null || map == null)
            return false;
        // The map canvas may also contain UI. Only terrain, its backing and
        // native icons are map input surfaces.
        return target == map.mapBackground?.gameObject || target == map.mapImage ||
            target.transform.IsChildOf(map.transform) && target.GetComponentInParent<MapIcon>() != null;
    }

    private static bool MapPanelHit(GameObject? target) =>
        DynamicMap.mapMaximized && target != null && !IsMap(target) &&
        (target.GetComponentInParent<MFDScreen>() != null || SelectableWidget(target) || Interactive(target));

    private Ray HandRay(Camera camera, ControllerSample hand, int index)
    {
        var root = camera.transform.parent;
        var position = hand.AimPosition;
        var rotation = hand.AimRotation;
        if (root != null)
        {
            position = root.TransformPoint(position);
            rotation = root.rotation * rotation;
        }
        var response = ModConfiguration.Instance.ControllerBindings.PointerResponse.Value;
        var blend = !_hasPose[index] || response <= 0 ? 1 : FlightControlMath.SmoothingWeight(Time.unscaledDeltaTime, response);
        _positions[index] = Vector3.Lerp(_positions[index], position, blend);
        _rotations[index] = Quaternion.Slerp(_rotations[index], rotation, blend);
        _hasPose[index] = true;
        return new Ray(_positions[index], _rotations[index] * Vector3.forward);
    }

    private void SetHover(GameObject? target)
    {
        var data = _event;
        if (data == null || ReferenceEquals(data.pointerEnter, target))
            return;
        // Keep the common parent hovered when crossing a button's child
        // graphics. Replaying Exit/Enter on the button would reset its press.
        Transform? common = null;
        var exited = 0;
        foreach (var hovered in data.hovered)
        {
            if (hovered != null && target != null && target.transform.IsChildOf(hovered.transform))
            {
                common = hovered.transform;
                break;
            }
            if (hovered != null)
                ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerExitHandler);
            exited++;
        }
        data.hovered.RemoveRange(0, exited);
        data.pointerEnter = target;
        var index = 0;
        for (var current = target != null ? target.transform : null; current != null && current != common; current = current.parent)
        {
            ExecuteEvents.Execute(current.gameObject, data, ExecuteEvents.pointerEnterHandler);
            data.hovered.Insert(index++, current.gameObject);
        }
    }

    private void Press(Camera camera)
    {
        var data = _event!;
        var target = data.pointerCurrentRaycast.gameObject;
        Debug.Log($"[NOVR] Controller UI press: {(target != null ? target.name : "no target")}.");
        data.eligibleForClick = true;
        data.dragging = false;
        data.useDragThreshold = true;
        data.pressPosition = data.position;
        data.pointerPressRaycast = data.pointerCurrentRaycast;
        var selected = ExecuteEvents.GetEventHandler<ISelectHandler>(target);
        if (_system!.currentSelectedGameObject != selected)
            _system.SetSelectedGameObject(null, data);
        var pressed = ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerDownHandler) ??
                      ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
        var now = Time.unscaledTime;
        // Track the previous press before assigning data.pointerPress: Unity's
        // setter overwrites data.lastPress with the old pointerPress (null).
        data.clickCount = pressed != null && _lastPress == pressed && now - data.clickTime < 0.3f ? data.clickCount + 1 : 1;
        data.clickTime = now;
        data.pointerPress = pressed;
        data.rawPointerPress = target;
        data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(target);
        if (data.pointerDrag != null)
            ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.initializePotentialDrag);
        if (data.pointerDrag != null && data.pointerDrag.transform is RectTransform && !IsMap(data.pointerDrag))
        {
            _dragSurface = data.pointerDrag.transform;
            _dragCamera = data.pressEventCamera ?? camera;
            _dragPointLocal = _dragSurface.InverseTransformPoint(data.pointerPressRaycast.worldPosition);
        }
    }

    private void Drag()
    {
        var data = _event!;
        if (data.pointerDrag == null)
            return;
        var threshold = _system!.pixelDragThreshold;
        if (!data.dragging && (!data.useDragThreshold || (data.position - data.pressPosition).sqrMagnitude >= threshold * threshold))
        {
            // A trigger squeeze can move the ray past Unity's pixel threshold
            // while still pointing at the same weapon. Keep that row's click
            // until the ray leaves it. Crossing rows starts the normal drag.
            if (data.useDragThreshold && data.eligibleForClick && data.pointerPress != null &&
                data.pointerPress.GetComponent<Toggle>() != null && data.pointerDrag.GetComponent<ScrollRect>() != null &&
                data.pointerPress.GetComponentInParent<TMPro.TMP_Dropdown>() != null &&
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(data.pointerCurrentRaycast.gameObject) == data.pointerPress)
                return;
            ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.beginDragHandler);
            data.dragging = true;
        }
        if (!data.dragging)
            return;
        if (data.pointerPress != data.pointerDrag)
        {
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            if (data.pointerPress != null)
                data.pointerPress.GetComponent<FeedbackPreviewButton>()?.Cancel();
            data.eligibleForClick = false;
            data.pointerPress = null;
            data.rawPointerPress = null;
        }
        ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
    }

    private void Release(bool cancel)
    {
        var data = _event;
        if (data == null)
            return;
        ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
        if (!cancel)
        {
            var target = data.pointerCurrentRaycast.gameObject;
            var click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
            if (data.pointerPress == click && data.eligibleForClick)
                ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerClickHandler);
            else if (data.dragging)
                ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.dropHandler);
        }
        if (data.dragging)
            ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
        if (data.pointerPress != null)
            data.pointerPress.GetComponent<FeedbackPreviewButton>()?.Cancel();
        _lastPress = cancel ? null : data.pointerPress;
        data.eligibleForClick = data.dragging = false;
        data.pointerPress = data.rawPointerPress = data.pointerDrag = null;
        _dragSurface = null;
        _dragCamera = null;
        _dragPointLocal = default;
    }

    internal void Cancel()
    {
        Suspend();
        _hands.Reset();
        _ordering = false;
        _hasPose[0] = _hasPose[1] = false;
    }

    internal void Suspend()
    {
        Release(true);
        SetHover(null);
        OverMap = OverInteractive = OverSelectable = false;
        Scroll = Vector2.zero;
    }

    private static RaycastResult Raycast(Ray ray, Camera camera)
    {
        var best = default(RaycastResult);
        var vrUiLayer = (int)LayerHelper.GetVrUiLayer();
        foreach (var caster in RaycasterManager.GetRaycasters())
        {
            if (caster is not GraphicRaycaster graphics || !graphics.isActiveAndEnabled)
                continue;
            var canvas = graphics.GetComponent<Canvas>();
            if (canvas == null || canvas.gameObject.layer != vrUiLayer)
                continue;
            var rootCanvas = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            if (rootCanvas.renderMode != RenderMode.WorldSpace || rootCanvas.gameObject.layer != vrUiLayer)
                continue;
            var eventCamera = graphics.eventCamera ?? camera;
            var sortingLayer = canvas.overrideSorting ? canvas.sortingLayerID : rootCanvas.sortingLayerID;
            var sortingOrder = canvas.overrideSorting ? canvas.sortingOrder : rootCanvas.sortingOrder;
            // Unity's IndexedSet implements IList but deliberately throws from
            // GetEnumerator. Match GraphicRaycaster's indexed traversal.
            var registeredGraphics = GraphicRegistry.GetGraphicsForCanvas(canvas);
            for (var i = 0; i < registeredGraphics.Count; i++)
            {
                var graphic = registeredGraphics[i];
                if (graphic == null || !graphic.isActiveAndEnabled || !graphic.raycastTarget || graphic.depth < 0 || graphic.canvasRenderer.cull)
                    continue;
                if (graphics.ignoreReversedGraphics && Vector3.Dot(ray.direction, graphic.transform.forward) <= 0)
                    continue;
                if (!HitRect(ray, graphic.rectTransform, out var distance, out var point))
                    continue;
                var screen = (Vector2)eventCamera.WorldToScreenPoint(point, Camera.MonoOrStereoscopicEye.Mono);
                if (!graphic.Raycast(screen, eventCamera))
                    continue;
                var candidate = new RaycastResult
                {
                    gameObject = graphic.gameObject,
                    module = graphics,
                    distance = distance,
                    worldPosition = point,
                    worldNormal = -graphic.transform.forward,
                    screenPosition = screen,
                    depth = graphic.depth,
                    sortingLayer = sortingLayer,
                    sortingOrder = sortingOrder
                };
                if (InFront(candidate, best))
                    best = candidate;
            }
        }
        var map = SceneSingleton<DynamicMap>.i;
        if (DynamicMap.mapMaximized && map?.mapBackground != null && map.mapBackground.gameObject.activeInHierarchy &&
            HitRect(ray, map.mapBackground.rectTransform, out var mapDistance, out var mapPoint) &&
            !MapPanelHit(best.gameObject) && (best.gameObject == null || mapDistance < best.distance - 0.005f))
            best = new RaycastResult { gameObject = map.mapBackground.gameObject, distance = mapDistance, worldPosition = mapPoint };
        return best;
    }

    private static bool InFront(RaycastResult candidate, RaycastResult current)
    {
        // A TGT row or modal may be slightly behind the map plane in VR.
        // Prefer its actual UI hit over terrain regardless of traversal order.
        if (DynamicMap.mapMaximized && current.gameObject != null)
        {
            if (IsMap(current.gameObject) && MapPanelHit(candidate.gameObject))
                return true;
            if (IsMap(candidate.gameObject) && MapPanelHit(current.gameObject))
                return false;
        }
        if (current.gameObject == null || candidate.distance < current.distance - 0.005f)
            return true;
        if (candidate.distance > current.distance + 0.005f)
            return false;
        var candidateLayer = SortingLayer.GetLayerValueFromID(candidate.sortingLayer);
        var currentLayer = SortingLayer.GetLayerValueFromID(current.sortingLayer);
        if (candidateLayer != currentLayer)
            return candidateLayer > currentLayer;
        if (candidate.sortingOrder != current.sortingOrder)
            return candidate.sortingOrder > current.sortingOrder;
        return candidate.depth > current.depth;
    }

    internal static bool HitRect(Ray ray, RectTransform rect, out float distance, out Vector3 point)
    {
        var origin = rect.InverseTransformPoint(ray.origin);
        var direction = rect.InverseTransformVector(ray.direction);
        var bounds = rect.rect;
        var hit = PointerGeometry.IntersectRect(origin.x, origin.y, origin.z, direction.x, direction.y, direction.z,
            bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax, out distance);
        point = hit ? ray.GetPoint(distance) : default;
        return hit;
    }
}
