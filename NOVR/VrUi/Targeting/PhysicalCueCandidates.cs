using System;
using System.Reflection;
using NOVR.VrUi;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace NOVR.MotionControls;

// Physical HUD markers are the completed GPU draw list, not legacy Images.
// worldPos is already subject to fog of war, stale-contact and sensor rules.
// Never substitute a live unit transform or search the tracking database.
internal static class PhysicalCueCandidates
{
    private delegate float Assess(CombatHUD hud, Unit unit, Vector3 designatorPos, Vector2 screenPos);
    private static readonly Assess? NativeScore = ScoreMethod();

    private static Assess? ScoreMethod()
    {
        var method = typeof(CombatHUD).GetMethod("AssessUnitPriority", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(Unit), typeof(Vector3), typeof(Vector2) }, null);
        return method == null ? null : (Assess?)Delegate.CreateDelegate(typeof(Assess), method, false);
    }

    internal static PhysicalHUDRoot? Root(CombatHUD hud)
    {
        var root = PhysicalHudStereo.Current;
        return !hud.drawUnitMarkers && root != null && root.CurrentAircraft == hud.aircraft ? root : null;
    }

    // Native paint and scoring compare screen pixels with a z=0 designator.
    // Only the hidden legacy designator is written, never the weapon sight.
    internal static Vector3 ScreenPoint(Camera main)
    {
        var pose = main.transform;
        var screen = main.WorldToScreenPoint(pose.position + GazeCueRay.Direction(pose) * 100f, Camera.MonoOrStereoscopicEye.Mono);
        return new Vector3(screen.x, screen.y, 0);
    }

    internal static Unit? Find(CombatHUD hud, PhysicalHUDRoot root, bool rank, out string reason)
    {
        reason = "physical markers unavailable";
        var camera = APIBus.MainCamera;
        var manager = root.MarkerManager;
        var aircraft = hud.aircraft;
        var exclusions = SceneSingleton<TargetListSelector>.i;
        if (BootHandler.IsBooting || !hud.isActiveAndEnabled || aircraft == null || aircraft.disabled ||
            camera == null || manager == null || !manager.isActiveAndEnabled || exclusions == null ||
            aircraft.weaponManager == null || root.CurrentAircraft != aircraft)
            return null;

        var selected = aircraft.weaponManager.GetTargetList();
        if (selected == null)
            return null;
        var settings = ModConfiguration.Instance.LookCue;
        var priority = settings.CurrentLockPriority;
        var game = rank && priority == GazeLockPriority.Game && NativeScore != null;
        var designator = game ? ScreenPoint(camera) : default;
        var forward = GazeCueRay.Direction(camera.transform);
        var origin = camera.transform.position;
        var bestAlignment = TargetCueCandidates.MinimumAlignment;
        var bestTier = int.MaxValue;
        var bestScore = float.NegativeInfinity;
        Unit? best = null, scored = null;
        var inCone = 0;
        var friendly = 0;
        var count = manager.ActiveMarkerCount;
        var markers = manager.ActiveMarkers;
        for (var index = 0; index < count; index++)
        {
            var marker = markers[index];
            var delta = marker.worldPos - origin;
            var alignment = Vector3.Dot(delta.normalized, forward);
            if (!(alignment > TargetCueCandidates.MinimumAlignment))
                continue;
            var unit = manager.GetUnit(index);
            if (unit == null || unit == aircraft || unit.disabled || selected.Contains(unit) || exclusions.CheckExclusions(unit))
                continue;
            inCone++;
            if (!TargetCuePriority.Eligible(settings.FriendlyUnits.Value, DynamicMap.GetFactionMode(unit.NetworkHQ) == FactionMode.Friendly))
            {
                friendly++;
                continue;
            }
            if (!rank)
                return unit;
            if (game)
            {
                var score = NativeScore!(hud, unit, designator, marker.screenPos);
                if (score > bestScore)
                {
                    bestScore = score;
                    scored = unit;
                }
            }
            var tier = TargetCuePriority.Tier(priority, unit is Aircraft, unit is Missile);
            if (tier > bestTier || tier == bestTier && alignment <= bestAlignment)
                continue;
            best = unit;
            bestTier = tier;
            bestAlignment = alignment;
        }
        if (rank)
            reason = best != null ? "physical marker submitted to CombatHUD" :
                $"no eligible physical contact (active={count}, unselectedInCone={inCone}, excludedFriendly={friendly})";
        return scored ?? best;
    }
}
