using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// The legacy VR canvas has no startup coroutine. Use the aircraft's own
// throttle/boot marker and physical instrument layout, without activating a
// second HUD or changing BootHandler's controls, timers or cockpit screens.
internal sealed class VrHudStartup
{
    private static VrHudStartup? _current;
    internal static bool Running => _current != null;
    private readonly BootHandler _boot;
    private readonly Aircraft _aircraft;
    private readonly HudStartupTiming _timing;
    private readonly List<(Type Type, string Name)> _order = new();
    private readonly List<(Transform Target, int Slot)> _instruments = new();
    private Transform? _root, _ladder, _tape, _index, _waterline, _status;
    private HUDAppManager? _manager;
    private HudStartupReadout? _readout;
    private readonly List<(Transform Target, Vector3 Scale, Vector3 Applied)> _scaled = new();
    private float _map, _weapons, _feed;

    [HarmonyPatch(typeof(BootHandler), "Start")]
    private static class Prepare
    {
        [HarmonyPostfix]
        private static void Postfix(BootHandler __instance, Aircraft ___aircraft)
        {
            if (!BootHandler.IsBooting || ___aircraft == null || !UseCanvas()) return;
            _current?.End();
            _current = new VrHudStartup(__instance, ___aircraft);
        }
    }

    [HarmonyPatch(typeof(BootHandler), "TryStartHUD")]
    private static class StartHud
    {
        [HarmonyPostfix]
        private static void Postfix(BootHandler __instance)
        {
            if (_current != null && _current._boot == __instance)
                _current._timing.Start(Time.time);
        }
    }

    [HarmonyPatch(typeof(BootHandler), "OnDestroy")]
    private static class Leave
    {
        [HarmonyPrefix]
        private static void Prefix(BootHandler __instance)
        {
            if (_current != null && _current._boot == __instance)
                _current.End();
        }
    }

    private static bool UseCanvas() => XRSettings.enabled &&
        SceneSingleton<HUDModeManager>.i?.CurrentMode == HUDMode.LegacyCanvas;

    private VrHudStartup(BootHandler boot, Aircraft aircraft)
    {
        _boot = boot;
        _aircraft = aircraft;
        var physical = SceneSingleton<PhysicalHUDRoot>.i;
        var loader = physical != null ? physical.LoadingScreen : null;
        if (physical == null || loader == null)
        {
            _timing = new HudStartupTiming();
            return;
        }

        // Serialized durations differ from the script defaults. Read once per
        // cockpit, including the fuel/throttle priority list for this variant.
        float Seconds(string name, float fallback) =>
            AccessTools.Field(typeof(PhysicalLoadingScreen), name)?.GetValue(loader) is float value &&
            value >= 0 && value <= 5 ? value : fallback;
        _timing = new HudStartupTiming(Seconds("initialDelaySeconds", .5f), Seconds("ladderUnfoldDuration", .3f),
            Seconds("tapeUnfoldDuration", .2f), Seconds("indexPopDuration", .1f), Seconds("screenZoomDuration", .2f),
            Seconds("appAnimDuration", .1f), Seconds("endHoldSeconds", .25f));

        var first = new HashSet<Type>();
        if (AccessTools.Field(typeof(PhysicalLoadingScreen), "appsToShowFirst")?.GetValue(loader)
            is List<PhysicalHUDApp> priority)
            foreach (var app in priority)
                if (app != null) first.Add(app.GetType());

        var apps = new List<(PhysicalHUDApp App, float Angle)>();
        var manager = SceneSingleton<PhysicalHUDAppManager>.i;
        var physicalApps = manager != null ? manager.Apps : null;
        if (physicalApps == null || physicalApps.Length == 0)
            physicalApps = loader.transform.parent.GetComponentsInChildren<PhysicalHUDApp>(true);
        foreach (var app in physicalApps)
        {
            if (app == null || app == loader || app.LegacyAppType == null) continue;
            var p = physical.HMDCenter.InverseTransformPoint(app.transform.position);
            var angle = Mathf.Repeat(Mathf.Atan2(p.x, p.y) + Mathf.PI / 2f, 2f * Mathf.PI);
            apps.Add((app, first.Contains(app.GetType()) ? -1 - apps.Count : angle));
        }
        apps.Sort((a, b) => a.Angle.CompareTo(b.Angle));
        foreach (var (app, _) in apps)
            Slot(app.LegacyAppType, app.name);
    }

    private int Slot(Type type, string name)
    {
        for (var i = 0; i < _order.Count; i++)
            if (type == _order[i].Type) return i;
        _order.Add((type, name));
        return _order.Count - 1;
    }

    private void Bind(Transform root, HUDAppManager manager)
    {
        _readout?.Release();
        _readout = null;
        _root = root;
        _manager = manager;
        var center = root.Find("HUDCenter");
        _tape = center?.Find("compass");
        _index = _tape?.Find("compassPoint");
        _waterline = center?.Find("waterline");
        _status = root.Find("LowerRightPanel")?.GetComponentInChildren<StatusDisplay>(true)?.transform;
        _instruments.Clear();
        foreach (var app in manager.GetComponentsInChildren<HUDApp>(true))
        {
            // Keep warnings and off-axis targeting live. HMD duplicates share
            // an instrument's slot, and never turn on unless the game asks.
            if (app is VRSWarning) continue;
            _instruments.Add((app.transform, Slot(app.GetType(), app.name)));
        }
        var hmd = root.Find("HMDCenter");
        if (hmd != null)
            foreach (var app in hmd.GetComponentsInChildren<HUDApp>(true))
                _instruments.Add((app.transform, app is ArtificialHorizon ? -1 : Slot(app.GetType(), app.name)));
        if (center != null && _order.Count > 0)
            _readout = new HudStartupReadout(center, manager, _order);
    }

    internal static float PanelAlpha(string id) => _current == null ? 1f : id switch
    {
        "map" => _current._map, "weapons" => _current._weapons, "feed" => _current._feed, _ => 1f
    };

    internal static void Render(Transform root) => _current?.Draw(root);
    internal static void Suspend(Transform root)
    {
        if (_current?._root == root) _current?.Restore();
    }

    private void Draw(Transform root)
    {
        Restore();
        if (_boot == null || !UseCanvas() || !GameManager.GetLocalAircraft(out var aircraft) ||
            aircraft != _aircraft || _timing.Waiting && !BootHandler.IsBooting)
        {
            End();
            return;
        }

        var t = _timing.Elapsed(Time.time);
        var manager = SceneSingleton<HUDAppManager>.i;
        if (manager != null && (_manager != manager || _root != root))
            Bind(root, manager);
        var count = _order.Count;
        if (_timing.Done(t, count))
        {
            End();
            return;
        }
        if (_ladder == null || _ladder.parent != root)
            _ladder = root.Find("NOVR_PitchCompassSlices");
        var unfold = _timing.Ladder(t);
        Scale(_ladder, 1, unfold);
        Scale(_waterline, unfold, unfold);
        Scale(_tape, _timing.Tape(t), 1);
        var index = _timing.Index(t);
        Scale(_index, index, index);
        foreach (var (target, slot) in _instruments)
        {
            var k = slot < 0 ? unfold : _timing.App(t, slot);
            Scale(target, k, k);
        }
        var status = _timing.App(t, count);
        Scale(_status, status, status);
        _map = _timing.App(t, count - 2);
        _weapons = _timing.App(t, count - 1);
        _feed = status;
        _readout?.Display(_timing.Screen(t), _timing.Progress(t, count));
    }

    // Restore only our own writes. Native gauges, visibility, focused scale
    // and the user's widget layout remain authoritative throughout boot.
    private void Scale(Transform? target, float x, float y)
    {
        if (target == null || x >= 1 && y >= 1) return;
        var s = target.localScale;
        var applied = new Vector3(s.x * x, s.y * y, s.z);
        _scaled.Add((target, s, applied));
        target.localScale = applied;
    }

    private void Restore()
    {
        foreach (var (target, scale, applied) in _scaled)
            if (target != null && target.localScale.Equals(applied)) target.localScale = scale;
        _scaled.Clear();
    }

    private void End()
    {
        Restore();
        _readout?.Release();
        _current = null;
    }
}
