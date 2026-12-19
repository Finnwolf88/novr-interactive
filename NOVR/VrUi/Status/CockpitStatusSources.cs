using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// In 0.35 the weapon station, countermeasures and capacitor share one authored
// panel. Borrow it intact so the game still owns layout and visibility within
// the box, including the safety overlay, cargo icons and reload animation.
[DefaultExecutionOrder(110)]
internal sealed class CockpitStatusSources : MonoBehaviour
{
    private const string Id = "weapons";
    private const string PanelName = "TopRightPanel";

    private sealed class Lease
    {
        internal readonly RectTransform Panel, Slot;
        private readonly Transform _parent;
        private readonly int _index;
        private readonly Vector3 _position, _scale;
        private readonly Quaternion _rotation;
        private readonly Vector2 _anchorMin, _anchorMax, _anchoredPosition, _size;
        private readonly BorrowedLayers _layers = new();
        private readonly List<Transform> _nodes = new();
        private HudCanvasGroupLease? _visibility;
        private GameObject? _layoutAnchor;

        internal Lease(RectTransform panel, RectTransform slot)
        {
            Panel = panel;
            Slot = slot;
            _parent = panel.parent;
            _index = panel.GetSiblingIndex();
            _position = panel.localPosition;
            _rotation = panel.localRotation;
            _scale = panel.localScale;
            _anchorMin = panel.anchorMin;
            _anchorMax = panel.anchorMax;
            _anchoredPosition = panel.anchoredPosition;
            _size = panel.sizeDelta;
        }

        internal bool Valid => Panel != null && Slot != null && _parent != null && Panel.parent == Slot;
        internal bool HasContent => Valid && PlayerSettings.hudWeapons == 1 && _parent.gameObject.activeInHierarchy && Panel.gameObject.activeSelf;

        internal void Attach()
        {
            var dimensions = Panel.rect.size;
            _visibility = new HudCanvasGroupLease(Panel.gameObject);
            Panel.SetParent(Slot, false);
            Panel.anchorMin = Panel.anchorMax = new Vector2(.5f, .5f);
            Panel.sizeDelta = dimensions;
            Panel.localRotation = Quaternion.identity;

            // RWR add-ons such as NOX read the HMD's direct TopRightPanel
            // rectangle. Leave a layout reference without any duplicate UI.
            _layoutAnchor = new GameObject(PanelName, typeof(RectTransform));
            _layoutAnchor.SetActive(false);
            _layoutAnchor.layer = Panel.gameObject.layer;
            var anchor = (RectTransform)_layoutAnchor.transform;
            anchor.pivot = Panel.pivot;
            RestoreLayout(anchor);
        }

        internal void Fit(bool refreshLayers)
        {
            if (!Valid)
                return;
            if (refreshLayers)
            {
                _nodes.Clear();
                Panel.GetComponentsInChildren(true, _nodes);
                _layers.Apply(_nodes, Slot.gameObject.layer);
                _nodes.Clear();
            }
            _visibility?.Apply(HasContent ? 1 : 0);
            // Anchor to the fixed panel rectangle. Native children can appear,
            // disappear and animate without changing the fit of the box.
            var panel = Panel.rect;
            var slot = Slot.rect;
            if (panel.width <= 0 || panel.height <= 0)
                return;
            var factor = Mathf.Min(slot.width / panel.width, slot.height / panel.height);
            if (factor <= 0 || float.IsNaN(factor) || float.IsInfinity(factor))
                return;
            var scale = Vector3.one * factor;
            var position = (Vector3)slot.center - (Vector3)panel.center * factor;
            if (Panel.localScale != scale)
                Panel.localScale = scale;
            if (Panel.localPosition != position)
                Panel.localPosition = position;
        }

        internal void Restore()
        {
            _layers.Restore();
            _visibility?.Release();
            if (_layoutAnchor != null)
            {
                // A slot change can reattach the panel before deferred destruction.
                _layoutAnchor.transform.SetParent(null, false);
                Destroy(_layoutAnchor);
            }
            if (Panel == null || Panel.parent != Slot)
                return;
            if (_parent == null)
            {
                // Its scene owner has gone away. Never keep a dead aircraft's
                // native components alive inside the persistent widget rig.
                Panel.gameObject.SetActive(false);
                Destroy(Panel.gameObject);
                return;
            }
            RestoreLayout(Panel);
        }

        private void RestoreLayout(RectTransform rect)
        {
            rect.SetParent(_parent, false);
            rect.SetSiblingIndex(_index);
            rect.anchorMin = _anchorMin;
            rect.anchorMax = _anchorMax;
            rect.sizeDelta = _size;
            rect.localPosition = _position;
            rect.anchoredPosition = _anchoredPosition;
            rect.localRotation = _rotation;
            rect.localScale = _scale;
        }
    }

    private static CockpitStatusSources? _instance;
    private readonly LegacyWeaponIndicators _indicators = new();
    private Lease? _lease;
    private FlightHud? _hud;
    private Aircraft? _aircraft;
    private float _nextFind;
    private bool _failed;

    private void Awake() => _instance = this;

    private void LateUpdate()
    {
        GameManager.GetLocalAircraft(out var aircraft);
        var hud = SceneSingleton<FlightHud>.i;
        if (!XRSettings.enabled || aircraft == null || hud == null || CockpitHudWidgets.CurrentAircraft != aircraft ||
            !CockpitHudWidgets.TryGetContent(Id, out var slot))
        {
            Release();
            return;
        }
        if (_aircraft != aircraft || _hud != hud || _lease != null && (!_lease.Valid || _lease.Slot != slot))
        {
            Release();
            _aircraft = aircraft;
            _hud = hud;
        }
        if (_failed)
            return;
        var discover = Time.unscaledTime >= _nextFind;
        if (discover)
            _nextFind = Time.unscaledTime + .5f;
        if (_lease == null && discover)
        {
            // Check the actual 0.35 HMD anchor. Debug windows and compatibility
            // placeholders may share the name but have no live WeaponStatus.
            var center = hud.HMDCenter;
            if (center == null || center.Find(PanelName) is not RectTransform panel ||
                panel.Find("weaponPanel")?.GetComponent<WeaponStatus>() == null)
                return;
            _lease = new Lease(panel, slot);
            try
            {
                _lease.Attach();
            }
            catch (Exception error)
            {
                _lease.Restore();
                _lease = null;
                _failed = true;
                Debug.LogWarning("[NOVR] Keeping native weapon panel after attachment failed: " + error.Message);
                return;
            }
        }
        _lease?.Fit(discover);
        CockpitHudWidgets.SetHasContent(Id, _lease?.HasContent == true);
        var widgets = CockpitHudWidgets.Instance;
        if (_lease?.Valid == true && widgets != null && widgets.Available)
            _indicators.Update(hud, aircraft, widgets.GetPose(Id).Visible);
        else
            _indicators.Release();
    }

    internal static void ReleaseAll() => _instance?.Release();

    private void Release()
    {
        _indicators.Release();
        _lease?.Restore();
        _lease = null;
        _failed = false;
        _aircraft = null;
        _hud = null;
        _nextFind = 0;
        CockpitHudWidgets.SetHasContent(Id, false);
    }

    private void OnDisable() => Release();
    private void OnDestroy()
    {
        Release();
        if (_instance == this)
            _instance = null;
    }
}
