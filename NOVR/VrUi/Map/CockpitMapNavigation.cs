using System;
using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

// The live native map still creates and updates terrain, sensors and icons.
// The cockpit display always follows ownship, including during layout edits.
internal sealed class CockpitMapNavigation : IDisposable
{
    private readonly struct Pose
    {
        private readonly Transform? _transform, _parent;
        private readonly Vector3 _position, _scale;
        private readonly Quaternion _rotation;
        internal Pose(Transform? transform)
        {
            _transform = transform;
            _parent = transform != null ? transform.parent : null;
            _position = transform != null ? transform.localPosition : Vector3.zero;
            _scale = transform != null ? transform.localScale : Vector3.one;
            _rotation = transform != null ? transform.localRotation : Quaternion.identity;
        }
        internal void Restore()
        {
            if (_transform == null || _transform.parent != _parent)
                return;
            _transform.localPosition = _position;
            _transform.localScale = _scale;
            _transform.localRotation = _rotation;
        }
    }

    private static CockpitMapNavigation? _owner;
    private readonly DynamicMap _map;
    private readonly RectTransform _viewport;
    private readonly Transform _image;
    private readonly Pose _imagePose, _zoomPose, _proxyPose;
    private bool _disposed;

    internal CockpitMapNavigation(DynamicMap map, RectTransform viewport)
    {
        _owner?.Dispose();
        _map = map;
        _viewport = viewport;
        _image = map.mapImage.transform;
        _imagePose = new Pose(_image);
        _zoomPose = new Pose(map.mapScaleCenter);
        _proxyPose = new Pose(map.mapScaleProxy);
        _owner = this;
    }

    private bool Valid => !_disposed && _map != null && _image != null && _viewport != null &&
        _map.mapScaleCenter != null && _map.transform.parent == _viewport && !DynamicMap.mapMaximized;
    private Vector3 CenterWorld => _viewport.TransformPoint(_viewport.rect.center);

    internal void Tick()
    {
        if (!Valid)
            return;
        if (!GameManager.GetLocalAircraft(out var aircraft) || aircraft == null)
            return;
        var position = aircraft.GlobalPosition().AsVector3() * _map.mapDisplayFactor;
        if (!Finite(position.x) || !Finite(position.z))
            return;
        var center = new Vector3(position.x, position.z, 0);
        var forward = aircraft.transform.forward;
        forward.y = 0;
        if (Finite(forward.x) && Finite(forward.z) && forward.sqrMagnitude > .000001f)
        {
            var yaw = Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y;
            // Heading belongs to the panel plane, even after moving/tilting the
            // widget or inheriting a rotated native map/background transform.
            _image.rotation = _viewport.rotation * Quaternion.Euler(0, 0, yaw);
        }
        _image.position += CenterWorld - _image.TransformPoint(center);
        UpdateViewIndicator();
    }

    private void UpdateViewIndicator()
    {
        var camera = SceneSingleton<CameraStateManager>.i;
        if (camera == null || _map.viewIndicator == null)
            return;
        var position = camera.transform.position.ToGlobalPosition().AsVector3() * _map.mapDisplayFactor;
        var forward = APIBus.MainCamera != null ? APIBus.MainCamera.transform.forward : camera.transform.forward;
        forward.y = 0;
        var indicator = _map.viewIndicator.transform;
        indicator.localPosition = new Vector3(position.x, position.z, 0);
        if (forward.sqrMagnitude > .000001f)
        {
            var yaw = Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y;
            indicator.rotation = _image.rotation * Quaternion.Euler(0, 0, -yaw);
        }
    }

    internal static bool TryCenter(DynamicMap map)
    {
        if (_owner == null || _owner._map != map || !_owner.Valid)
            return false;
        _owner.Tick();
        return true;
    }

    // Only native zoom changes reach the borrowed display. Keep their
    // pivot on ownship and leave the full-screen map to its own controls.
    internal static bool TrySetZoom(DynamicMap map, float zoom)
    {
        if (_owner == null || _owner._map != map || !_owner.Valid)
            return false;
        _owner.SetZoom(zoom);
        return true;
    }

    private void SetZoom(float zoom)
    {
        var previous = _map.GetZoomLevel();
        if (!Finite(zoom) || !Finite(previous) || previous <= 0)
            return;
        var bounded = Mathf.Clamp(zoom, 1, 12);
        _image.localScale *= bounded / previous;
        _map.mapScaleCenter.localScale = Vector3.one * bounded;
        Tick();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_owner == this)
            _owner = null;
        _imagePose.Restore();
        _zoomPose.Restore();
        _proxyPose.Restore();
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
