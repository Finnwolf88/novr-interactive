using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// The full-screen map is moved with one thumbstick and zoomed with the other,
// which nothing on the map itself says. While the laser is on the map, a small
// label sits above each thumbstick naming what it does. It uses the quick
// wheel's controller pose, so it needs nothing from the map's own layout.
internal sealed class MapStickHints : MonoBehaviour
{
    private readonly GameObject?[] _views = new GameObject?[2];
    private readonly Canvas?[] _canvases = new Canvas?[2];
    private readonly Text?[] _labels = new Text?[2];

    private readonly (bool pointer, bool frame, ControllerButton close, ControllerButton cancel, bool order, bool primary)?[] _keys =
        new (bool, bool, ControllerButton, ControllerButton, bool, bool)?[2];

    private void LateUpdate()
    {
        var camera = APIBus.CockpitHudCamera;
        var cursor = VrUiCursor.I;
        var show = XRSettings.enabled && DynamicMap.mapMaximized && camera != null && TrackedControllers.Available &&
            cursor?.ControllerOverMap == true && !WristMenu.IsOpen && !GameplayUI.GameIsPaused && ControllerActions.MapAccessAvailable;
        for (var side = 0; side < 2; side++)
        {
            var left = side == 0;
            var hand = show ? TrackedControllers.Read(left) : default;
            // A raised controller shows its own labels, the thumbstick's among them.
            if (!show || !hand.Valid || !hand.HasAxis || NativeHandOptionWheel.OwnsHand(left) || Controllers.MenuControllerModels.LabelsVisible(left))
            {
                if (_views[side] != null && _views[side]!.activeSelf)
                    _views[side]!.SetActive(false);
                continue;
            }
            Ensure(side);
            var pointer = cursor!.PointerHandLeft == left;
            var hints = Controllers.MenuControllerModels.MapHints(left, hand.NativeFrame);
            var key = (pointer, hand.NativeFrame, hints.Close, hints.Cancel, hints.CanOrder, hints.PrimaryOrder);
            if (_keys[side] != key)
            {
                _keys[side] = key;
                var label = _labels[side]!;
                label.text = hints.Caption(left, hand.NativeFrame, pointer);
                var lines = 1;
                foreach (var c in label.text)
                    if (c == '\n')
                        lines++;
                label.rectTransform.sizeDelta = new Vector2(252, lines * 22 + 6);
                ((RectTransform)label.transform.parent).sizeDelta = new Vector2(264, lines * 22 + 12);
            }
            var trackingRoot = camera!.transform.parent;
            var origin = trackingRoot != null ? trackingRoot.position : Vector3.zero;
            var basis = trackingRoot != null ? trackingRoot.rotation : Quaternion.identity;
            var gripRotation = basis * hand.Rotation;
            HandOptionWheelPose.Get(left, hand.NativeFrame, out var offset, out var normal, out var forward);
            _views[side]!.transform.SetPositionAndRotation(origin + basis * hand.Position + gripRotation * offset,
                gripRotation * Quaternion.LookRotation(-normal, forward));
            _canvases[side]!.worldCamera = camera;
            if (!_views[side]!.activeSelf)
                _views[side]!.SetActive(true);
        }
    }

    private void Ensure(int side)
    {
        if (_views[side] != null)
            return;
        _keys[side] = null;
        var view = new GameObject("NOVR Map Stick Hint", typeof(RectTransform), typeof(Canvas));
        view.transform.localScale = Vector3.one * .00065f;
        ((RectTransform)view.transform).sizeDelta = new Vector2(230, 70);
        view.layer = (int)LayerHelper.GetVrUiLayer();
        var canvas = view.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 470;
        var backing = new GameObject("Backing", typeof(RectTransform), typeof(Image));
        backing.transform.SetParent(view.transform, false);
        backing.layer = view.layer;
        ((RectTransform)backing.transform).sizeDelta = new Vector2(230, 70);
        var image = backing.GetComponent<Image>();
        image.color = new Color(.03f, .05f, .07f, .82f);
        image.raycastTarget = false;
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
        label.transform.SetParent(backing.transform, false);
        label.layer = view.layer;
        var text = label.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 17;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        text.rectTransform.sizeDelta = new Vector2(220, 64);
        view.SetActive(false);
        _views[side] = view;
        _canvases[side] = canvas;
        _labels[side] = text;
    }

    private void OnDisable()
    {
        foreach (var view in _views)
            if (view != null)
                view.SetActive(false);
    }

    private void OnDestroy()
    {
        foreach (var view in _views)
            if (view != null)
                Destroy(view);
    }
}
