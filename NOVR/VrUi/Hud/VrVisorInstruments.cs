using System;
using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// PhysicalHUDAppManager sleeps in LegacyCanvas mode. Read the aircraft's
// docking flags from its physical apps, but move the live canvas equivalents.
// Never reparent an app or move the forward ladder, targets or aim cues.
internal sealed class VrVisorInstruments
{
    private sealed class Instrument
    {
        private readonly Transform _app;
        private readonly Vector3 _position;
        private readonly Quaternion _rotation;
        private readonly Transform? _duplicate;
        private readonly Vector3 _duplicateScale;

        internal Instrument(Transform app, Transform? duplicate)
        {
            _app = app;
            _position = app.localPosition;
            _rotation = app.localRotation;
            _duplicate = duplicate;
            if (duplicate != null) _duplicateScale = duplicate.localScale;
        }

        internal void Place(Vector3 origin, Quaternion rotation, Vector3 offset)
        {
            if (_app == null || _app.parent == null) return;
            var parent = _app.parent;
            _app.SetPositionAndRotation(offset + rotation * (parent.TransformPoint(_position) - origin),
                rotation * parent.rotation * _rotation);
            // The legacy HMD can also enable a second speed/altitude readout.
            // Suppress only its draw size while its main instrument travels.
            if (_duplicate != null)
                _duplicate.localScale = _app.gameObject.activeInHierarchy ? Vector3.zero : _duplicateScale;
        }

        internal void Restore()
        {
            if (_app != null)
            {
                _app.localPosition = _position;
                _app.localRotation = _rotation;
            }
            if (_duplicate != null) _duplicate.localScale = _duplicateScale;
        }
    }

    private readonly List<Instrument> _apps = new();
    private HUDAppManager? _manager;
    private PhysicalHUDRoot? _rig;
    private PhysicalLoadingScreen? _loader;
    private PhysicalHUDAppManager? _manager3D;
    private PhysicalHUDApp[]? _sources;
    private Transform? _center;
    private VisorMotion _motion;
    private bool _tracking;
    private float _blend;

    private void Bind(Transform root, HUDAppManager manager, PhysicalHUDRoot? rig)
    {
        Release();
        _manager = manager;
        _rig = rig;
        _loader = rig != null ? rig.LoadingScreen : null;
        // The physical manager unregisters its singleton when LegacyCanvas
        // deactivates it. Resolve its dormant instance once per aircraft.
        _manager3D = rig != null ? rig.GetComponentInChildren<PhysicalHUDAppManager>(true) : null;
        _sources = _manager3D != null ? _manager3D.Apps : null;
        var sources = _sources;
        if ((sources == null || sources.Length == 0) && _loader != null && _loader.transform.parent != null)
            sources = _loader.transform.parent.GetComponentsInChildren<PhysicalHUDApp>(true);
        _center = manager.transform.parent;
        var dockable = new HashSet<Type>();
        if (sources != null)
            foreach (var source in sources)
            {
                if (source == null || !source.DockToVisorWhenOffBoresight) continue;
                if (source.LegacyAppType != null) dockable.Add(source.LegacyAppType);
                if (source.SupportedLegacyTypes != null)
                    foreach (var type in source.SupportedLegacyTypes)
                        if (type != null) dockable.Add(type);
            }
        // Aircraft without physical extras can still use NOVR's two native
        // canvas indicators. Do not override explicit per-aircraft opt-outs.
        if (sources == null || sources.Length == 0)
        {
            dockable.Add(typeof(WeaponIndicator));
            dockable.Add(typeof(CountermeasureIndicator));
        }
        var hmd = root.Find("HMDCenter");
        foreach (var app in manager.GetComponentsInChildren<HUDApp>(true))
        {
            var type = app.GetType();
            if (!dockable.Contains(type)) continue;
            var duplicate = hmd != null ? hmd.GetComponentInChildren(type, true) : null;
            _apps.Add(new Instrument(app.transform, duplicate != null ? duplicate.transform : null));
        }
    }

    internal void Update(Transform root)
    {
        var camera = APIBus.CockpitHudCamera;
        var mode = SceneSingleton<HUDModeManager>.i;
        var manager = SceneSingleton<HUDAppManager>.i;
        if (!XRSettings.enabled || camera == null || mode == null || mode.CurrentMode != HUDMode.LegacyCanvas ||
            manager == null || !manager.isActiveAndEnabled || !manager.transform.IsChildOf(root) ||
            CameraStateManager.cameraMode != CameraMode.cockpit || VrHudStartup.Running || CockpitAlerts.InRecovery)
        {
            Release();
            return;
        }

        var rig = SceneSingleton<PhysicalHUDRoot>.i;
        var loader = rig != null ? rig.LoadingScreen : null;
        if (manager != _manager || rig != _rig || !ReferenceEquals(loader, _loader) ||
            _manager3D != null && !ReferenceEquals(_manager3D.Apps, _sources))
            Bind(root, manager, rig);
        if (_center == null || _apps.Count == 0) return;

        var dock = rig != null ? rig.DockThreshold : PlayerSettings.hmdDockAngle;
        var undock = rig != null ? rig.UndockThreshold : PlayerSettings.HmdUndockAngle(dock);
        var angle = Vector3.Angle(_center.forward, camera.transform.forward);
        _blend = _motion.Advance(angle, dock, undock, Time.deltaTime);
        if (_blend <= 0)
        {
            StopTracking();
            return;
        }
        if (!_tracking)
        {
            Application.onBeforeRender += Place;
            _tracking = true;
        }
        Place();
    }

    // Re-sample the headset after the pose driver. A late pose must not
    // advance the animation twice or apply the previous offset a second time.
    [BeforeRenderOrder(100)]
    private void Place()
    {
        var camera = APIBus.CockpitHudCamera;
        if (camera == null || _center == null) return;
        var head = camera.transform;
        var origin = _center.position - _center.forward * 1000f;
        var offset = Vector3.Lerp(origin, head.position, _blend);
        var rotation = Quaternion.Slerp(Quaternion.identity, head.rotation * Quaternion.Inverse(_center.rotation), _blend);
        foreach (var app in _apps)
            app.Place(origin, rotation, offset);
    }

    private void StopTracking()
    {
        if (!_tracking) return;
        Application.onBeforeRender -= Place;
        _tracking = false;
        foreach (var app in _apps) app.Restore();
    }

    internal void Release()
    {
        StopTracking();
        _motion = default;
        _manager = null;
        _rig = null;
        _loader = null;
        _manager3D = null;
        _sources = null;
        _center = null;
        _apps.Clear();
    }
}
