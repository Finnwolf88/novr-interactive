using System.Collections.Generic;
using BepInEx.Configuration;
using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// Coordinates belong to the original cockpit viewpoint, never the recentered
// HMD or adjustable seat. Sources retain their own update and visibility rules.
[DefaultExecutionOrder(-1260)]
internal sealed partial class CockpitHudWidgets : MonoBehaviour
{
    private const float PixelSize = HudWidgetCatalog.MetresPerPixel;
    private sealed class Widget
    {
        internal RectTransform Root = null!, Content = null!;
        internal Canvas Canvas = null!;
        internal CanvasGroup Group = null!, RootGroup = null!;
        internal readonly HudWidgetWristVisibility WristVisibility = new();
        internal bool WristFrozen;
        internal Vector3 WristOrigin;
        internal Quaternion WristRotation;
        internal float WristLastTime;
        internal Image Background = null!;
        internal CockpitWidgetAppearanceEditor Appearance = null!;
        internal readonly Image[] Corners = new Image[4];
        internal readonly Image[] Outline = new Image[4];
        internal Text Caption = null!, Placeholder = null!;
        internal bool HasContent;
        internal (float Opacity, float Background, float Emphasis, bool Content)? FlightStyle;
        internal (HudWidgetAnchor Anchor, bool Visible)? CaptionState;
    }
    private sealed class Drag
    {
        internal readonly ControllerButtonGate Gate = new();
        internal string? Id;
        internal Vector3 LocalAnchor;
        internal Vector3 StartEuler;
        internal Quaternion GripRotation;
        internal Quaternion CornerRotation;
        internal int Corner = -1;
        internal readonly WristDockGesture Dock = new();
    }
    private readonly Dictionary<string, Widget> _widgets = new();
    private readonly Drag[] _hands = { new(), new() };
    private readonly ControllerSample[] _samples = new ControllerSample[2];
    private readonly Vector3[] _points = new Vector3[2];
    private readonly Quaternion[] _handRotations = new Quaternion[2];
    private readonly bool[] _appearanceBusy = new bool[2];
    private string? _menuAppearanceFocus;
    private readonly string?[] _hover = new string?[2];
    private string? _resizing;
    private HudWidgetTwoHandGesture _resizeGesture;
    private ConfigEntry<bool> _snap = null!;
    private Font? _font;
    private Camera? _poseDriverCamera;
    private bool _hasPoseDriver;
    private bool _placedCurrentContext;
    private Transform? _placedGameRoot, _placedUiRoot, _placedEye;
    internal static CockpitHudWidgets? Instance
    {
        get; private set;
    }
    internal static bool IsHandBusy(bool left) => Editing &&
        (Instance!._hands[left ? 0 : 1].Id != null || Instance._appearanceBusy[left ? 0 : 1]);
    internal static bool AppearancePointing(bool left) => Editing &&
        (Instance!._appearanceBusy[left ? 0 : 1] ||
         Instance._hands[left ? 0 : 1].Id == null && Instance._hover[left ? 0 : 1] != null);
    internal static bool TryGetCornerHandPose(bool left, out Vector3 trackingPosition, out Quaternion trackingRotation)
    {
        trackingPosition = default;
        trackingRotation = Quaternion.identity;
        var self = Instance;
        if (self == null || !self._editing || !self.Ready() || !self.Space(out var gameRoot, out _, out var eye))
            return false;
        var drag = self._hands[left ? 0 : 1];
        if (drag.Id == null || drag.Corner < 0 || !drag.Gate.Held || !self._poses.TryGetValue(drag.Id, out var pose))
            return false;
        pose = self.ActivePose(drag.Id);
        if (!self.TryWidgetFrame(drag.Id, out var origin, out var frame))
            return false;
        var half = Size(drag.Id) * (PixelSize * pose.Scale * .5f);
        var corner = new Vector3((drag.Corner & 1) == 0 ? -half.x : half.x, (drag.Corner & 2) == 0 ? -half.y : half.y, 0);
        var rotation = Quaternion.Euler(pose.Euler);
        var space = new CockpitWidgetSpace(eye.position, eye.rotation, gameRoot.position);
        var point = origin + frame * (pose.Position + rotation * corner);
        trackingPosition = gameRoot.InverseTransformVector(space.ToRigVector(point));
        trackingRotation = Quaternion.Inverse(gameRoot.rotation) * eye.rotation * frame * rotation * drag.CornerRotation;
        return true;
    }
    internal string SelectedId { get; private set; } = "map";
    internal bool SnapEnabled
    {
        get => _snap.Value; set => _snap.Value = value;
    }

    private void Awake()
    {
        Instance = this;
        _profiles = new HudWidgetProfiles(ModConfiguration.Instance.Config);
        _snap = ModConfiguration.Instance.Config.Bind("VR HUD Widgets - Defaults", "Edge snapping", true,
            "Align neighboring widget edges when released nearby. Widget angles stay fixed.");
    }
    private void OnEnable()
    {
        _placedCurrentContext = false;
        _placedGameRoot = _placedUiRoot = _placedEye = null;
        _poseDriverCamera = null;
        _hasPoseDriver = false;
        Application.onBeforeRender += Place;
    }
    internal static bool Owns(string id) => Instance != null && Instance._aircraft != null && Instance._widgets.ContainsKey(id);
    internal bool HasVisibleWidgets
    {
        get
        {
            if (_editing)
                return true;
            if (!Available)
                return false;
            foreach (var pair in _poses)
            {
                var pose = pair.Value;
                if (!pose.Visible)
                    continue;
                if (pose.Anchor == HudWidgetAnchor.Cockpit)
                    return true;
                if (_widgets.TryGetValue(pair.Key, out var widget) &&
                    widget.Root != null && widget.RootGroup != null &&
                    widget.RootGroup.alpha > .01f && widget.Root.gameObject.activeSelf)
                    return true;
            }
            return false;
        }
    }
    internal static bool IsVisible(string id) => Owns(id) && Instance!._initialPlacementDone && Instance.Ready() && Instance._poses[id].Visible &&
        (Instance._poses[id].Anchor == HudWidgetAnchor.Cockpit || Instance._widgets[id].RootGroup.alpha > .01f && Instance._widgets[id].Root.gameObject.activeSelf);
    internal static bool TryGetContent(string id, out RectTransform content)
    {
        content = null!;
        if (!Owns(id))
            return false;
        content = Instance!._widgets[id].Content;
        return content != null;
    }
    internal static void SetHasContent(string id, bool visible)
    {
        if (Instance != null && Instance._widgets.TryGetValue(id, out var widget))
            widget.HasContent = visible;
    }
    internal static Vector2 Size(string id)
    {
        var size = BaseSize(id);
        return id == "map" && Instance != null && Instance._poses.TryGetValue(id, out var pose)
            ? HudWidgetShape.Size(size, pose.Aspect) : size;
    }
    private static Vector2 BaseSize(string id) => HudWidgetCatalog.Presentation(id).Size;

    private bool HasPoseDriver(Camera? gameCamera)
    {
        if (gameCamera == null)
        {
            _poseDriverCamera = null;
            _hasPoseDriver = false;
            return false;
        }
        if (!ReferenceEquals(gameCamera, _poseDriverCamera) || !_hasPoseDriver)
        {
            _poseDriverCamera = gameCamera;
            _hasPoseDriver = gameCamera.GetComponent<NOVRPoseDriver>() != null;
        }
        return _hasPoseDriver;
    }

    private bool Ready()
    {
        var cameraState = SceneSingleton<CameraStateManager>.i;
        var gameCamera = APIBus.MainCamera;
        return XRSettings.enabled && _aircraft != null && !CockpitAlerts.LostCockpit(_aircraft) &&
            _aircraft.cockpit != null && !_aircraft.cockpit.IsDetached() && _aircraft.cockpitViewPoint != null &&
            CameraStateManager.cameraMode == CameraMode.cockpit && NOUIManager.I != null &&
            gameCamera != null && APIBus.CockpitHudCamera != null &&
            cameraState != null && cameraState.followingUnit == _aircraft &&
            gameCamera.transform.parent == cameraState.transform && HasPoseDriver(gameCamera) &&
            !PlayerSettings.cinematicMode && !DynamicMap.mapMaximized && !CursorManager.GetFlag(CursorFlags.GameMenu);
    }

    private bool Space(out Transform gameRoot, out Transform uiRoot, out Transform eye)
    {
        gameRoot = uiRoot = eye = null!;
        // Unity's destroyed objects are not CLR null: ?.transform still throws
        // during mission changes. Check their native lifetime before accessing.
        if (_aircraft == null || _aircraft.cockpitViewPoint == null || NOUIManager.I == null)
            return false;
        var gameCamera = APIBus.MainCamera;
        var uiCamera = APIBus.CockpitHudCamera;
        if (gameCamera == null || uiCamera == null)
            return false;
        var cameraState = SceneSingleton<CameraStateManager>.i;
        if (cameraState == null || cameraState.followingUnit != _aircraft ||
            gameCamera.transform.parent != cameraState.transform || !HasPoseDriver(gameCamera))
            return false;
        gameRoot = gameCamera.transform.parent;
        uiRoot = uiCamera.transform.parent;
        eye = _aircraft.cockpitViewPoint;
        return gameRoot != null && uiRoot != null;
    }

    private bool HasWristWidget()
    {
        foreach (var pair in _poses)
            if (pair.Value.Anchor != HudWidgetAnchor.Cockpit)
                return true;
        return false;
    }

    private bool ContextChanged() =>
        !Space(out var gameRoot, out var uiRoot, out var eye) ||
        !ReferenceEquals(gameRoot, _placedGameRoot) ||
        !ReferenceEquals(uiRoot, _placedUiRoot) ||
        !ReferenceEquals(eye, _placedEye);

    private void Update()
    {
        RefreshContext();
        CancelUntrackedWristEdits();
        if (!_initialPlacementDone)
            InitializeDefaults();
        if (!_placedCurrentContext || _editing || HasWristWidget() || ContextChanged())
            Place();
        if (!CanUpdateEdit())
            return;
        for (var i = 0; i < 2; i++)
            _samples[i] = TrackedControllers.Read(i == 0);
        for (var i = 0; i < 2; i++)
        {
            UpdateAppearance(i, _samples[i]);
            UpdateHand(i, _samples[i]);
        }
        MoveHeldWidgets();
        UpdateWristDocking();
        ReleaseWristFrames();
    }

    internal void ResetPreview() => ResetPanels(alsoMoveHandles: true);

    internal void ResetPanels(bool alsoMoveHandles = false)
    {
        if (!_editing || !TryGetSeatedHead(out var head))
            return;
        ReleaseHands();
        _poses = HudWidgetDefaultPlacement.AtHead(head, _key, WristsAvailable());
        if (alsoMoveHandles)
            CockpitLayout.Instance?.BringWithinReach();
        Place();
    }
    internal HudWidgetPose GetCockpitPose(string id) => _poses.TryGetValue(id, out var pose) ? pose : HudWidgetProfiles.FactoryDefaults[id];
    internal HudWidgetPose GetPose(string id) => _poses.ContainsKey(id) ? ActivePose(id) : HudWidgetProfiles.FactoryDefaults[id];
    internal static float GetTextScale(string id) => HudWidgetProfiles.SupportsTextSize(id) &&
        Instance is { } self && self._poses.TryGetValue(id, out var pose) ? HudWidgetProfiles.SanitizeTextScale(pose.TextScale) : 1;
    internal void SetPose(string id, HudWidgetPose pose)
    {
        if (!_editing || !_poses.ContainsKey(id))
            return;
        StoreActivePose(id, pose);
        Place();
    }
    internal void Select(string id)
    {
        if (_widgets.ContainsKey(id))
            SelectedId = id;
    }
    internal void FocusAppearance(string? id) => _menuAppearanceFocus = id != null && _poses.ContainsKey(id) ? id : null;
    internal void SetAngles(string id, Vector2 angles)
    {
        if (!_editing || !_poses.ContainsKey(id))
            return;
        ReleaseHands();
        var pose = ActivePose(id);
        pose.Euler = new Vector3(angles.x, angles.y, pose.Anchor == HudWidgetAnchor.Cockpit ? 0 : pose.Euler.z);
        SetPose(id, pose);
    }

    internal void SetAppearance(string id, HudWidgetPose value)
    {
        if (!_poses.ContainsKey(id))
            return;
        var pose = ActivePose(id);
        pose.Scale = value.Scale;
        pose.Opacity = value.Opacity;
        pose.Background = value.Background;
        pose.TextScale = value.TextScale;
        pose.Visible = value.Visible;
        if (_editing)
            SetPose(id, pose);
        else
        {
            StoreActivePose(id, pose);
            if (Available && CanSaveProfile)
                _profiles.Save(_key, _poses, _slot);
            Place();
        }
    }
    internal void BringWithinReach()
    {
        if (!_editing || !TryGetSeatedHead(out var head))
            return;
        var defaults = HudWidgetDefaultPlacement.AtHead(head, _key);
        foreach (var id in HudWidgetProfiles.Ids)
        {
            var pose = _poses[id];
            if (pose.Anchor != HudWidgetAnchor.Cockpit)
                continue;
            var reachable = defaults[id];
            pose.Position = reachable.Position;
            pose.Euler = reachable.Euler;
            pose.Scale = Mathf.Min(pose.Scale, reachable.Scale);
            _poses[id] = HudWidgetProfiles.Sanitize(id, pose);
        }
        CockpitLayout.Instance?.BringWithinReach();
        ReleaseHands();
        Place();
    }
    private bool WristsAvailable() => (_key == "UCAV1" || _key == "UFO") &&
        TrackedControllers.Read(true).Valid && TrackedControllers.Read(false).Valid;

    private void InitializeDefaults()
    {
        var valid = TryGetSeatedHead(out var head);
        InitializePlacement(valid, head, Time.unscaledTime, Time.frameCount);
    }
    private bool TryGetSeatedHead(out Vector3 head)
    {
        head = default;
        if (!Ready() || !Space(out var gameRoot, out _, out var eye) || !TrackedControllers.Available)
            return false;
        var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) || !tracked ||
            device.TryGetFeatureValue(CommonUsages.trackingState, out var state) && (state & InputTrackingState.Position) == 0)
            return false;
        // Read the current center-eye feature directly. NOVRHeadsetData's cached
        // pose is updated later than this component's early input Update.
        if (!device.TryGetFeatureValue(CommonUsages.centerEyePosition, out var position) &&
            !device.TryGetFeatureValue(CommonUsages.devicePosition, out position))
            return false;
        if (!HudWidgetDefaultPlacement.Finite(position))
            return false;
        head = TrackingToCockpit(gameRoot, eye, NOVRHeadsetData.MapTrackingPosition(position) + CockpitProfiles.SeatOffset);
        return HudWidgetDefaultPlacement.Finite(head);
    }

    private bool HandPosition(ControllerSample hand, int index, out Vector3 position)
    {
        position = default;
        if (!hand.Valid || !Space(out var gameRoot, out _, out var eye))
            return false;
        // The same raw tracked index fingertip drives hover, acquisition and
        // movement. A visually snapped corner pinch never feeds back into it.
        position = TrackingToCockpit(gameRoot, eye, PilotHandVisuals.TrackingTouchPoint(index == 0, hand, true));
        _handRotations[index] = Quaternion.Inverse(eye.rotation) * gameRoot.rotation * hand.Rotation;
        return TrackedControllers.Finite(position);
    }
    private void UpdateHand(int index, ControllerSample hand)
    {
        var drag = _hands[index];
        var valid = HandPosition(hand, index, out var point);
        _points[index] = point;
        drag.Gate.Update(valid, hand.Grip);
        // Hovering an edit icon must not disarm the next intentional grip.
        // Appearance contacts yield while squeezing; grip still requires a
        // neutral sample after tracking or menu context changes.
        if (_appearanceBusy[index])
        {
            _hover[index] = null;
            return;
        }
        var hover = valid && CockpitLayout.HeldByHand(index == 0) == CockpitLayout.Element.None
            ? SelectAt(point, index, out _) : null;
        _hover[index] = hover;
        if (!drag.Gate.Held && drag.Id != null)
        {
            if (drag.Gate.Released)
            {
                var changedAnchor = CompleteWristDrop(index);
                if (!changedAnchor && SnapEnabled && _hands[1 - index].Id != drag.Id)
                    Snap(drag.Id);
                InteractionHaptics.Pulse(hand.Device, changedAnchor ? InteractionCue.Grab : InteractionCue.Release);
            }
            drag.Dock.Reset();
            drag.Id = null;
            drag.Corner = -1;
        }
        if (drag.Gate.Pressed)
        {
            if (CockpitLayout.HeldByHand(index == 0) != CockpitLayout.Element.None)
                return;
            var id = SelectAt(point, index, out var corner);
            if (id != null && _hands[1 - index].Id != id &&
                CockpitLayout.GrabDistance(index == 0, hand) < WidgetDistance(point, id))
                return;
            if (id != null)
            {
                FreezeWrist(id);
                drag.Id = id;
                BeginWristDrag(index);
                SelectedId = id;
                drag.Corner = corner;
                RebaseDrag(index);
                if (_hands[1 - index].Id == id && TryPairCorner(point, 1 - index, out _, out var firstCorner))
                {
                    _hands[1 - index].Corner = firstCorner;
                    CaptureCornerRotation(1 - index, _samples[1 - index]);
                    _resizing = null;
                }
                CaptureCornerRotation(index, hand);
                InteractionHaptics.Pulse(hand.Device, InteractionCue.Grab);
            }
        }
    }
    private void CaptureCornerRotation(int index, ControllerSample hand)
    {
        var drag = _hands[index];
        if (drag.Id != null && drag.Corner >= 0 && Space(out var gameRoot, out _, out var eye))
        {
            TryWidgetFrame(drag.Id, out _, out var frame);
            drag.CornerRotation = Quaternion.Inverse(eye.rotation * frame * Quaternion.Euler(ActivePose(drag.Id).Euler)) *
                PilotHandVisuals.FreeHandRotation(index == 0, hand, gameRoot);
        }
    }
    private void UpdateAppearance(int index, ControllerSample hand)
    {
        _appearanceBusy[index] = false;
        var available = hand.Valid && hand.Grip < .65f && _hands[index].Id == null && CockpitLayout.HeldByHand(index == 0) == CockpitLayout.Element.None;
        var tip = Vector3.zero;
        if (available && Space(out var gameRoot, out _, out var eye))
            tip = TrackingToCockpit(gameRoot, eye, PilotHandVisuals.TrackingTouchPoint(index == 0, hand, true));
        else
            available = false;
        Widget? selected = null;
        var nearest = float.PositiveInfinity;
        foreach (var pair in _widgets)
        {
            var editor = pair.Value.Appearance;
            if (!available)
                continue;
            if (editor.IsHandBusy(index))
            {
                selected = pair.Value;
                break;
            }
            var pose = ActivePose(pair.Key);
            var metres = PixelSize * pose.Scale;
            var local = Quaternion.Inverse(Quaternion.Euler(pose.Euler)) * (WidgetPoint(pair.Key, tip) - pose.Position) / metres;
            var distance = Mathf.Abs(local.z) * metres;
            if (TryWidgetFrame(pair.Key, out _, out _) && editor.HitTest(local, metres) && distance < nearest)
            {
                selected = pair.Value;
                nearest = distance;
            }
        }
        foreach (var pair in _widgets)
        {
            var pose = ActivePose(pair.Key);
            var metres = PixelSize * pose.Scale;
            var local = Quaternion.Inverse(Quaternion.Euler(pose.Euler)) * (WidgetPoint(pair.Key, tip) - pose.Position) / metres;
            _appearanceBusy[index] |= pair.Value.Appearance.UpdateHand(index, local, available && pair.Value == selected && TryWidgetFrame(pair.Key, out _, out _), metres, hand.Device);
        }
    }
    private void RebaseDrag(int index)
    {
        var drag = _hands[index];
        if (drag.Id == null)
            return;
        var pose = ActivePose(drag.Id);
        drag.LocalAnchor = Quaternion.Inverse(Quaternion.Euler(pose.Euler)) * (WidgetPoint(drag.Id, _points[index]) - pose.Position);
        drag.StartEuler = pose.Euler;
        drag.GripRotation = WidgetRotation(drag.Id, _handRotations[index]);
    }
    private float WidgetDistance(Vector3 point, string id)
    {
        var pose = ActivePose(id);
        var local = Quaternion.Inverse(Quaternion.Euler(pose.Euler)) * (WidgetPoint(id, point) - pose.Position);
        var half = Size(id) * (PixelSize * pose.Scale * .5f);
        return new Vector3(Mathf.Max(0, Mathf.Abs(local.x) - half.x), Mathf.Max(0, Mathf.Abs(local.y) - half.y), local.z).magnitude;
    }
    private void MoveHeldWidgets()
    {
        var both = _hands[0].Id != null && _hands[0].Id == _hands[1].Id;
        if (both)
        {
            var id = _hands[0].Id!;
            var pose = ActivePose(id);
            if (_resizing != id)
            {
                _resizing = id;
                _resizeGesture = new HudWidgetTwoHandGesture(pose, WidgetPoint(id, _points[0]), WidgetPoint(id, _points[1]),
                    WidgetRotation(id, _handRotations[0]), WidgetRotation(id, _handRotations[1]), id == "map");
            }
            pose = _resizeGesture.Move(pose, WidgetPoint(id, _points[0]), WidgetPoint(id, _points[1]),
                WidgetRotation(id, _handRotations[0]), WidgetRotation(id, _handRotations[1]));
            MovePose(id, pose);
            return;
        }
        if (_resizing != null)
        {
            for (var i = 0; i < 2; i++)
                if (_hands[i].Id == _resizing)
                    RebaseDrag(i);
            _resizing = null;
        }
        for (var i = 0; i < 2; i++)
        {
            var drag = _hands[i];
            if (drag.Id == null || !drag.Gate.Held)
                continue;
            var pose = ActivePose(drag.Id);
            pose.Euler = HudWidgetRotationMath.Drag(drag.StartEuler, drag.GripRotation, WidgetRotation(drag.Id, _handRotations[i]), pose.Euler, pose.Anchor != HudWidgetAnchor.Cockpit);
            pose.Position = WidgetPoint(drag.Id, _points[i]) - Quaternion.Euler(pose.Euler) * drag.LocalAnchor;
            MovePose(drag.Id, pose);
        }
    }
    private void MovePose(string id, HudWidgetPose target)
    {
        var current = ActivePose(id);
        var blend = HudWidgetMotionMath.Blend(Time.unscaledDeltaTime);
        target.Position = Vector3.Lerp(current.Position, target.Position, blend);
        target.Euler = new Vector3(target.Anchor == HudWidgetAnchor.Cockpit ? Mathf.Lerp(current.Euler.x, target.Euler.x, blend)
                : HudWidgetMotionMath.Angle(current.Euler.x, target.Euler.x, blend),
            HudWidgetMotionMath.Angle(current.Euler.y, target.Euler.y, blend), target.Anchor == HudWidgetAnchor.Cockpit ? 0 : current.Euler.z);
        target.Scale = Mathf.Lerp(current.Scale, target.Scale, blend);
        target.Aspect = Mathf.Lerp(current.Aspect, target.Aspect, blend);
        SetPose(id, target);
    }
    private string? SelectAt(Vector3 point, int hand, out int corner)
    {
        string? result = null;
        var closest = float.PositiveInfinity;
        corner = -1;
        // A second grip on the opposite corner belongs to the held widget even
        // when a neighboring panel overlaps that corner in a compact layout.
        var other = _hands[1 - hand];
        if (TryPairCorner(point, 1 - hand, out var pairCorner, out _))
        {
            corner = pairCorner;
            return other.Id;
        }
        foreach (var pair in _poses)
        {
            if (!TryWidgetFrame(pair.Key, out _, out _))
                continue;
            var pose = ActivePose(pair.Key);
            var local = Quaternion.Inverse(Quaternion.Euler(pose.Euler)) * (WidgetPoint(pair.Key, point) - pose.Position);
            var half = Size(pair.Key) * (PixelSize * pose.Scale * .5f);
            var atCorner = HudWidgetGestureMath.Corner(local.x, local.y, local.z, half.x, half.y);
            if (other.Id == pair.Key)
                continue; // Same-widget pairing uses the assisted path above.
            if (atCorner < 0 && (Mathf.Abs(local.x) > half.x + .025f || Mathf.Abs(local.y) > half.y + .025f || Mathf.Abs(local.z) > .075f))
                continue;
            var distance = WidgetDistance(point, pair.Key);
            if (distance < closest)
            {
                closest = distance;
                result = pair.Key;
                corner = atCorner;
            }
        }
        return result;
    }
    private bool TryPairCorner(Vector3 point, int heldHand, out int corner, out int firstCorner)
    {
        corner = firstCorner = -1;
        var other = _hands[heldHand];
        if (other.Id == null || !other.Gate.Held || !_poses.TryGetValue(other.Id, out var held))
            return false;
        held = ActivePose(other.Id);
        var inverse = Quaternion.Inverse(Quaternion.Euler(held.Euler));
        var local = inverse * (WidgetPoint(other.Id, point) - held.Position);
        var first = inverse * (WidgetPoint(other.Id, _points[heldHand]) - held.Position);
        var half = Size(other.Id) * (PixelSize * held.Scale * .5f);
        corner = HudWidgetGestureMath.PairCorner(other.Corner, first.x, first.y, first.z,
            local.x, local.y, local.z, half.x, half.y, out firstCorner);
        return corner >= 0;
    }
    private void Snap(string id)
    {
        var pose = _poses[id];
        if (pose.Anchor != HudWidgetAnchor.Cockpit)
            return;
        foreach (var other in _poses)
        {
            if (other.Value.Anchor != HudWidgetAnchor.Cockpit || other.Key == id || _hands[0].Id == other.Key || _hands[1].Id == other.Key)
                continue;
            var basis = Quaternion.Euler(other.Value.Euler);
            if (Quaternion.Angle(Quaternion.Euler(pose.Euler), basis) > .1f)
                continue;
            var delta = Quaternion.Inverse(basis) * (pose.Position - other.Value.Position);
            if (Mathf.Abs(delta.z) > .025f)
                continue;
            var size = Size(id) * (PixelSize * pose.Scale);
            var otherSize = Size(other.Key) * (PixelSize * other.Value.Scale);
            var edgeX = (size.x + otherSize.x) * .5f + .012f;
            var edgeY = (size.y + otherSize.y) * .5f + .012f;
            var horizontal = Mathf.Abs(Mathf.Abs(delta.x) - edgeX) < .025f && Mathf.Abs(delta.y) < .025f;
            var vertical = Mathf.Abs(Mathf.Abs(delta.y) - edgeY) < .025f && Mathf.Abs(delta.x) < .025f;
            if (!horizontal && !vertical)
                continue;
            delta = horizontal ? new Vector3(Mathf.Sign(delta.x) * edgeX, 0, 0) : new Vector3(0, Mathf.Sign(delta.y) * edgeY, 0);
            pose.Position = other.Value.Position + basis * delta;
            SetPose(id, pose);
            break;
        }
    }

    private void CreateWidget(string id)
    {
        var root = new GameObject("NOVR HUD " + id, typeof(RectTransform), typeof(Canvas));
        root.transform.SetParent(transform, false);
        root.SetActive(false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = APIBus.CockpitHudCamera;
        var widget = new Widget { Root = (RectTransform)root.transform, Canvas = canvas };
        widget.RootGroup = root.AddComponent<CanvasGroup>();
        widget.RootGroup.blocksRaycasts = widget.RootGroup.interactable = false;
        widget.Root.sizeDelta = Size(id);
        widget.Background = Plate("Optional contrast", widget.Root, new Color(.015f, .025f, .03f, 0));
        widget.Content = Rect("Native content", widget.Root, Size(id));
        widget.Group = widget.Content.gameObject.AddComponent<CanvasGroup>();
        widget.Group.blocksRaycasts = widget.Group.interactable = false;
        var size = Size(id);
        for (var i = 0; i < 4; i++)
        {
            var corner = Rect("Resize corner", widget.Root, new Vector2(20, 20));
            corner.anchoredPosition = new Vector2((i & 1) == 0 ? -size.x * .5f : size.x * .5f, (i & 2) == 0 ? -size.y * .5f : size.y * .5f);
            widget.Corners[i] = corner.gameObject.AddComponent<Image>();
            widget.Corners[i].raycastTarget = false;
            var edge = Rect("Edit outline", widget.Root, i < 2 ? new Vector2(size.x, 2.5f) : new Vector2(2.5f, size.y));
            edge.anchoredPosition = i < 2 ? new Vector2(0, (i == 0 ? -1 : 1) * size.y * .5f) : new Vector2((i == 2 ? -1 : 1) * size.x * .5f, 0);
            widget.Outline[i] = edge.gameObject.AddComponent<Image>();
            widget.Outline[i].raycastTarget = false;
        }
        widget.Caption = Label(widget.Root, HudWidgetProfiles.Label(id), new Vector2(0, Size(id).y * .5f + 18), new Vector2(Size(id).x + 50, 32), 20);
        widget.Placeholder = Label(widget.Root, Preview(id), Vector2.zero, Size(id) - new Vector2(12, 12), 20);
        widget.Appearance = new CockpitWidgetAppearanceEditor(widget.Root, Size(id), value =>
        {
            if (!_editing)
                return;
            var pose = GetPose(id);
            pose.Background = value;
            Select(id);
            SetAppearance(id, pose);
        }, visible =>
        {
            if (!_editing)
                return;
            var pose = GetPose(id);
            pose.Visible = visible;
            Select(id);
            SetAppearance(id, pose);
        }, HudWidgetProfiles.SupportsTextSize(id) ? value =>
        {
            if (!_editing)
                return;
            var pose = GetPose(id);
            pose.TextScale = value;
            Select(id);
            SetAppearance(id, pose);
        }
        : null);
        LayerHelper.SetLayerRecursive(root.transform, LayerHelper.GetVrUiLayer());
        _widgets.Add(id, widget);
        _placedCurrentContext = false;
        _placedGameRoot = _placedUiRoot = _placedEye = null;
    }
    private static RectTransform Rect(string name, Transform parent, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = size;
        return rect;
    }
    private static void ResizeWidget(Widget widget, Vector2 size)
    {
        if (widget.Root.sizeDelta == size)
            return;
        widget.Root.sizeDelta = size;
        widget.Content.sizeDelta = size;
        widget.Background.rectTransform.sizeDelta = size;
        for (var i = 0; i < 4; i++)
        {
            widget.Corners[i].rectTransform.anchoredPosition = new Vector2((i & 1) == 0 ? -size.x * .5f : size.x * .5f,
                (i & 2) == 0 ? -size.y * .5f : size.y * .5f);
            var edge = widget.Outline[i].rectTransform;
            edge.sizeDelta = i < 2 ? new Vector2(size.x, 2.5f) : new Vector2(2.5f, size.y);
            edge.anchoredPosition = i < 2 ? new Vector2(0, (i == 0 ? -1 : 1) * size.y * .5f) : new Vector2((i == 2 ? -1 : 1) * size.x * .5f, 0);
        }
        widget.Caption.rectTransform.anchoredPosition = new Vector2(0, size.y * .5f + 18);
        widget.Caption.rectTransform.sizeDelta = new Vector2(size.x + 50, 32);
        widget.Placeholder.rectTransform.sizeDelta = size - new Vector2(12, 12);
        widget.Appearance.SetSize(size);
    }
    private static Image Plate(string name, RectTransform parent, Color color)
    {
        var rect = Rect(name, parent, parent.sizeDelta);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
    private Text Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
    {
        _font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var rect = Rect("Layout label", parent, size);
        rect.anchoredPosition = position;
        var label = rect.gameObject.AddComponent<Text>();
        label.font = _font;
        label.text = value;
        label.fontSize = fontSize;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        return label;
    }
    private static string Preview(string id) => HudWidgetCatalog.Presentation(id).Preview;
    private static void PlacePanel(RectTransform root, Vector3 position, Quaternion rotation, float scale,
        Transform gameRoot, Transform uiRoot, in CockpitWidgetSpace space)
    {
        var local = gameRoot.InverseTransformVector(space.ToRigVector(position));
        root.SetPositionAndRotation(uiRoot.TransformPoint(local),
            uiRoot.rotation * Quaternion.Inverse(gameRoot.rotation) * space.EyeRotation * rotation);
        var target = Vector3.one * (PixelSize * scale);
        if (root.localScale.x != target.x)
            root.localScale = target;
    }

    private void Place()
    {
        var hasSpace = Space(out var gameRoot, out var uiRoot, out var eye);
        var ready = _initialPlacementDone && hasSpace && Ready();
        var space = ready ? new CockpitWidgetSpace(eye.position, eye.rotation, gameRoot.position) : default;
        string? focused = WristMenu.IsOpen ? _menuAppearanceFocus : null;
        if (_editing && focused == null)
            foreach (var pair in _widgets)
                if (pair.Value.Appearance.IsOpen)
                {
                    focused = pair.Key;
                    break;
                }
        foreach (var pair in _widgets)
        {
            var widget = pair.Value;
            if (widget.Root == null)
                continue;
            var pose = ActivePose(pair.Key);
            ResizeWidget(widget, Size(pair.Key));
            var frameReady = TryWidgetFrame(pair.Key, out var frameOrigin, out var frameRotation);
            var position = frameOrigin + frameRotation * pose.Position;
            var rotation = frameRotation * Quaternion.Euler(pose.Euler);
            var wristAlpha = WristAlpha(pair.Key, widget, position, rotation);
            if (!_editing) wristAlpha *= VrHudStartup.PanelAlpha(pair.Key);
            var show = ready && frameReady && wristAlpha > .001f && (pose.Visible || _editing);
            if (widget.RootGroup.alpha != wristAlpha)
                widget.RootGroup.alpha = wristAlpha;
            var emphasis = focused == null || focused == pair.Key ? 1f : .22f;
            widget.Appearance.SetState(_editing && show, pose.Visible, pose.Background, emphasis, pose.TextScale);
            if (widget.Root.gameObject.activeSelf != show)
                widget.Root.gameObject.SetActive(show);
            if (!show || gameRoot == null || uiRoot == null || eye == null)
                continue;
            if (widget.Canvas.worldCamera != APIBus.CockpitHudCamera)
                widget.Canvas.worldCamera = APIBus.CockpitHudCamera;
            PlacePanel(widget.Root, position, rotation, pose.Scale, gameRoot, uiRoot, space);

            // Always use the latest tracked pose. Static UI properties only
            // need rewriting after a content, presentation or editor change.
            var style = (pose.Opacity, pose.Background, emphasis, widget.HasContent);
            if (!_editing && widget.FlightStyle == style)
                continue;
            widget.FlightStyle = _editing ? null : style;
            widget.Group.alpha = pose.Visible ? pose.Opacity * emphasis : 0;
            widget.Background.color = new Color(.015f, .025f, .03f, pose.Visible && (widget.HasContent || _editing) ? pose.Background * emphasis : 0);
            var held = _hands[0].Id == pair.Key || _hands[1].Id == pair.Key;
            var hovered = _hover[0] == pair.Key || _hover[1] == pair.Key;
            var color = held ? new Color(.3f, 1f, .8f, 1) : hovered ? new Color(.6f, 1f, 1f, .9f) : new Color(.65f, .85f, .9f, .55f);
            if (WristDropReady(pair.Key))
                color = Color.white;
            color.a *= emphasis;
            foreach (var edge in widget.Outline)
            {
                edge.enabled = _editing;
                edge.color = color;
            }
            foreach (var corner in widget.Corners)
            {
                corner.enabled = _editing;
                corner.color = color;
            }
            widget.Caption.enabled = _editing;
            widget.Caption.color = new Color(1, 1, 1, emphasis);
            if (_editing && widget.CaptionState != (pose.Anchor, pose.Visible))
            {
                widget.CaptionState = (pose.Anchor, pose.Visible);
                var caption = HudWidgetProfiles.Label(pair.Key) + (pose.Anchor == HudWidgetAnchor.Cockpit ? "" :
                    pose.Anchor == HudWidgetAnchor.LeftWrist ? " · LEFT WRIST" : " · RIGHT WRIST") + (pose.Visible ? "" : " · HIDDEN");
                if (widget.Caption.text != caption)
                    widget.Caption.text = caption;
            }
            widget.Placeholder.enabled = _editing && (!widget.HasContent || !pose.Visible);
            if (widget.Placeholder.enabled)
            {
                var previewSize = HudWidgetProfiles.SupportsTextSize(pair.Key) ? Mathf.RoundToInt(20 * pose.TextScale) : 20;
                if (widget.Placeholder.fontSize != previewSize)
                    widget.Placeholder.fontSize = previewSize;
                var text = Preview(pair.Key);
                if (widget.Placeholder.text != text)
                    widget.Placeholder.text = text;
                widget.Placeholder.color = new Color(1, 1, 1, emphasis);
            }
        }
        PlaceWristDockPreviews(ready, gameRoot, uiRoot, space);
        if (ready && _widgets.Count > 0)
        {
            _placedCurrentContext = true;
            _placedGameRoot = gameRoot;
            _placedUiRoot = uiRoot;
            _placedEye = eye;
        }
        else
        {
            _placedCurrentContext = false;
            _placedGameRoot = _placedUiRoot = _placedEye = null;
        }
    }
    private void OnDestroy()
    {
        _placedCurrentContext = false;
        _placedGameRoot = _placedUiRoot = _placedEye = null;
        _poseDriverCamera = null;
        _hasPoseDriver = false;
        if (Instance == this)
            Instance = null;
    }
}
