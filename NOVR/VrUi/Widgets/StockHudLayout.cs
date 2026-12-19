using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

// Seated sight lines in 0.35 (build 27462665), measured in the local pilot's
// cockpit frame. Eye-to-panel distance in cm, yaw right, pitch down. The map
// sits below the instrument stack. Preserve a separate space for a pilot who
// switches the optional box back on. Check both eyes during small seated
// leans as well as at center. Never write into a saved layout.
internal static class StockHudLayout
{
    private static readonly Dictionary<string, (Panel map, Panel feed, Panel weapons)> Presets = new(StringComparer.Ordinal)
    {
        // Aircraft                 Map                        Kill feed                  Optional weapons
        ["AttackHelo1"]   = (new( -4, 48, 56, 0.71f), new(-62, 34, 56, 0.61f), new( 12, 64, 52, 0.57f)), // SAH-46
        ["CAS1"]          = (new( -8, 54, 52, 0.68f), new(-50, 28, 52, 0.59f), new( 24, 52, 56, 0.49f)), // A-19
        ["COIN"]          = (new( -6, 50, 52, 0.68f), new( 32, 58, 56, 0.61f), new(-16, 66, 56, 0.59f)), // CI-22
        ["CargoJet1"]     = (new( -6, 50, 52, 0.68f), new(-61, 38, 56, 0.61f), new(-12, 66, 56, 0.59f)), // C-75
        ["Darkreach"]     = (new(  8, 44, 52, 0.68f), new( -6, 58, 52, 0.59f), new( 60, 32, 52, 0.57f)), // SFB-81
        ["EW1"]           = (new(-21, 62, 56, 0.71f), new(25.5f, 62, 56, 0.61f), new(-38.5f, 38, 54, 0.43f)), // EW-25
        ["FastBomber1"]   = (new( -4, 40, 52, 0.68f), new( -6, 54, 52, 0.59f), new(-58, 30, 52, 0.57f)), // AB-4
        ["Fighter1"]      = (new(  2, 50, 56, 0.71f), new(-62, 34, 52, 0.59f), new( 62, 34, 52, 0.57f)), // FS-12
        ["Multirole1"]    = (new( -8, 56, 52, 0.68f), new( 32, 58, 56, 0.61f), new(-42, 54, 56, 0.53f)), // KR-67
        ["QuadVTOL1"]     = (new( -2, 51, 52, 0.68f), new(-40, 56, 56, 0.61f), new( 28, 66, 52, 0.57f)), // VL-49
        ["SmallFighter1"] = (new(  0, 58, 52, 0.68f), new(-60, 36, 56, 0.61f), new(58.5f, 36.5f, 55, 0.53f)), // FS-20
        ["UtilityHelo1"]  = (new(-10, 56, 56, 0.71f), new(  2, 40, 52, 0.59f), new(-48, 56, 56, 0.53f)), // UH-90
        ["VTOLTrainer1"]  = (new( 20, 63.5f, 56, 0.57f), new( 51, 28.5f, 45, 0.53f), new(-30, 60, 56, 0.59f)), // VT-7
        ["trainer"]       = (new( -4, 50, 52, 0.68f), new(-52, 30.5f, 56, 0.61f), new( 62, 34, 52, 0.57f)), // T/A-30
    };

    internal static void Apply(string? aircraft, Dictionary<string, HudWidgetPose> poses, bool wristsAvailable)
    {
        if (aircraft == null)
            return;
        if (Presets.TryGetValue(aircraft, out var layout))
        {
            poses["map"] = layout.map.Pose();
            poses["feed"] = layout.feed.Pose();
            poses["weapons"] = layout.weapons.Pose(visible: false);
        }
        else if (aircraft is "UCAV1" or "UFO")
        {
            // No cockpit surfaces behind the camera. Put the two readouts on
            // glance-activated wrist docks. Their undocked positions stay low.
            var map = new Panel(-18, 52, 52, .68f).Pose();
            var feed = new Panel(24, 52, 52, .59f).Pose();
            if (wristsAvailable)
            {
                map.Anchor = HudWidgetAnchor.LeftWrist;
                feed.Anchor = HudWidgetAnchor.RightWrist;
            }
            poses["map"] = map;
            poses["feed"] = feed;
            poses["weapons"] = new Panel(0, 33, 52, .57f).Pose(visible: false);
        }
    }

    private readonly struct Panel
    {
        private readonly float _yaw, _pitch, _distance, _scale;
        internal Panel(float yaw, float pitch, float distanceCm, float scale)
        {
            _yaw = yaw;
            _pitch = pitch;
            _distance = distanceCm * .01f;
            _scale = scale;
        }

        internal HudWidgetPose Pose(bool visible = true)
        {
            var angles = new Vector3(_pitch, _yaw, 0);
            var offset = Quaternion.Euler(angles) * new Vector3(0, 0, _distance);
            return new HudWidgetPose(offset, angles, _scale, visible: visible);
        }
    }
}
