using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

// Persisted coordinates use the original pilot viewpoint. Factory offsets are
// first centered on the tracked seated user; the result is then aircraft-fixed.
// Later seat adjustments and recentering never translate a saved layout.
internal enum HudWidgetAnchor
{
    Cockpit, LeftWrist, RightWrist
}

internal struct HudWidgetPose
{
    internal Vector3 Position, Euler;
    internal float Scale, Opacity, Background, Aspect, TextScale;
    internal bool Visible;
    internal HudWidgetAnchor Anchor;
    internal Vector3 WristPosition, WristEuler;
    internal float WristScale;
    internal HudWidgetPose(Vector3 position, Vector3 euler, float scale = 1, float opacity = 1, float background = 0, bool visible = true, float aspect = 1, float textScale = 1)
    {
        Position = position;
        Euler = euler;
        Scale = scale;
        Opacity = opacity;
        Background = background;
        Visible = visible;
        Aspect = aspect;
        TextScale = textScale;
        Anchor = HudWidgetAnchor.Cockpit;
        WristPosition = WristEuler = Vector3.zero;
        WristScale = .6f;
    }
}

internal sealed class HudWidgetProfiles
{
    internal const float MinScale = .35f, MaxScale = 3f, MinOpacity = .25f;
    internal const float MinTextScale = .65f, MaxTextScale = 1.5f;
    internal static bool SupportsTextSize(string id) => id == "feed";
    internal static float SanitizeTextScale(float value) => Bound(value, MinTextScale, MaxTextScale, 1);
    internal static readonly string[] Ids = HudWidgetCatalog.CreateIds();
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private readonly ConfigFile _config;
    private readonly Dictionary<(string key, int slot), AircraftProfile> _aircraft = new();
    private sealed class AircraftProfile
    {
        internal ConfigEntry<bool> Override = null!;
        internal Dictionary<string, ConfigEntry<string>> Poses = null!;
    }

    internal HudWidgetProfiles(ConfigFile config)
    {
        _config = config;
    }
    private static readonly Dictionary<string, HudWidgetPose> Factory = HudWidgetCatalog.CreateDefaults();
    internal static Dictionary<string, HudWidgetPose> FactoryDefaults => new(Factory, StringComparer.Ordinal);
    internal static string Label(string id) => HudWidgetCatalog.Label(id);
    internal Dictionary<string, HudWidgetPose> Load(string? aircraftKey, int slot = 1)
    {
        ValidateSlot(slot);
        if (string.IsNullOrEmpty(aircraftKey))
            return FactoryDefaults;
        var aircraft = Aircraft(aircraftKey!, slot);
        return aircraft.Override.Value ? Read(aircraft.Poses, FactoryDefaults) : FactoryDefaults;
    }
    internal bool HasOverride(string? aircraftKey, int slot = 1)
    {
        ValidateSlot(slot);
        return !string.IsNullOrEmpty(aircraftKey) && Aircraft(aircraftKey!, slot).Override.Value;
    }
    internal bool HasSavedLayout(string? aircraftKey, int slot = 1) => HasOverride(aircraftKey, slot);
    internal void Save(string aircraftKey, Dictionary<string, HudWidgetPose> poses, int slot = 1)
    {
        ValidateSlot(slot);
        if (string.IsNullOrEmpty(aircraftKey))
            return;
        var snapshot = Merge(Load(aircraftKey, slot), poses);
        var aircraft = Aircraft(aircraftKey, slot);
        Store(aircraft.Poses, snapshot);
        aircraft.Override.Value = true;
        _config.Save();
    }
    internal void ResetAircraft(string aircraftKey, int slot = 1)
    {
        ValidateSlot(slot);
        if (string.IsNullOrEmpty(aircraftKey))
            return;
        var profile = Aircraft(aircraftKey, slot);
        Store(profile.Poses, FactoryDefaults);
        profile.Override.Value = false;
        _config.Save();
    }
    private AircraftProfile Aircraft(string key, int slot)
    {
        if (_aircraft.TryGetValue((key, slot), out var profile))
            return profile;
        // Slot1 deliberately keeps the pre-slot per-aircraft section. Shared
        // defaults are not read or imported into any aircraft/slot.
        var section = Section(key) + (slot == 1 ? "" : " Slot " + slot);
        profile = new AircraftProfile
        {
            Override = _config.Bind(section, "Use aircraft layout", false,
                "Saved HUD layout for " + key + ", slot " + slot + ". False initializes reachable defaults around the tracked seated user for this slot only."),
            Poses = BindPoses(section)
        };
        _aircraft.Add((key, slot), profile);
        return profile;
    }
    private static void ValidateSlot(int slot)
    {
        if (slot < 1 || slot > 3)
            throw new ArgumentOutOfRangeException(nameof(slot), "Layout slot must be 1, 2 or 3.");
    }
    private Dictionary<string, ConfigEntry<string>> BindPoses(string section)
    {
        var entries = new Dictionary<string, ConfigEntry<string>>(StringComparer.Ordinal);
        // Bind only the three live IDs. BepInEx preserves the rest as orphan
        // entries. Never reinterpret a saved slot as an untouched default.
        foreach (var id in Ids)
            entries.Add(id, _config.Bind(section, id, Encode(Factory[id]),
                Label(id) + ": original cockpit x/y/z, pitch/yaw/roll, scale, opacity, background, visible; optional map aspect ratio, anchor, wrist-local x/y/z, pitch/yaw/roll, wrist scale and text size. Managed by View > Edit layout."));
        return entries;
    }
    private static Dictionary<string, HudWidgetPose> Read(Dictionary<string, ConfigEntry<string>> entries, Dictionary<string, HudWidgetPose> fallback)
    {
        var result = new Dictionary<string, HudWidgetPose>(StringComparer.Ordinal);
        foreach (var id in Ids)
            result.Add(id, Decode(id, entries[id].Value, fallback[id]));
        return result;
    }
    private static Dictionary<string, HudWidgetPose> Merge(Dictionary<string, HudWidgetPose> current, Dictionary<string, HudWidgetPose> changed)
    {
        foreach (var id in Ids)
            if (changed.TryGetValue(id, out var pose))
                current[id] = Sanitize(id, pose);
        return current;
    }
    private static void Store(Dictionary<string, ConfigEntry<string>> entries, Dictionary<string, HudWidgetPose> poses)
    {
        foreach (var id in Ids)
            entries[id].Value = Encode(Sanitize(id, poses[id]));
    }
    internal static HudWidgetPose Sanitize(string id, HudWidgetPose pose)
    {
        var fallback = Factory.TryGetValue(id, out var factory) ? factory : new HudWidgetPose(new Vector3(0, -.2f, .8f), Vector3.zero);
        pose.Position = new Vector3(Bound(pose.Position.x, -3, 3, fallback.Position.x),
            Bound(pose.Position.y, -3, 3, fallback.Position.y), Bound(pose.Position.z, -.5f, 5, fallback.Position.z));
        pose.Euler = new Vector3(HudWidgetAngleMath.Pitch(Angle(pose.Euler.x, fallback.Euler.x)),
            HudWidgetAngleMath.Yaw(pose.Euler.y, fallback.Euler.y), 0);
        pose.Scale = Bound(pose.Scale, MinScale, MaxScale, fallback.Scale);
        pose.Aspect = id == "map" ? HudWidgetShape.Aspect(pose.Aspect) : 1;
        HudWidgetShape.Normalize(ref pose.Scale, ref pose.Aspect, fallback.Scale);
        pose.Opacity = Bound(pose.Opacity, MinOpacity, 1, fallback.Opacity);
        pose.Background = Bound(pose.Background, 0, 1, fallback.Background);
        pose.TextScale = SupportsTextSize(id) ? SanitizeTextScale(pose.TextScale) : 1;
        if (pose.Anchor < HudWidgetAnchor.Cockpit || pose.Anchor > HudWidgetAnchor.RightWrist)
            pose.Anchor = HudWidgetAnchor.Cockpit;
        pose.WristPosition = new Vector3(Bound(pose.WristPosition.x, -.6f, .6f, 0),
            Bound(pose.WristPosition.y, -.6f, .6f, 0), Bound(pose.WristPosition.z, -.6f, .6f, 0));
        pose.WristEuler = new Vector3(Angle(pose.WristEuler.x, 0), Angle(pose.WristEuler.y, 0), Angle(pose.WristEuler.z, 0));
        pose.WristScale = Bound(pose.WristScale, MinScale, MaxScale, .6f);
        return pose;
    }
    private static float Bound(float value, float min, float max, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));
    private static float Angle(float value, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : (float)Math.IEEERemainder(value, 360);
    private static string Encode(HudWidgetPose p) => string.Join("|", new[] {
        p.Position.x.ToString("R", Invariant), p.Position.y.ToString("R", Invariant), p.Position.z.ToString("R", Invariant),
        p.Euler.x.ToString("R", Invariant), p.Euler.y.ToString("R", Invariant), p.Euler.z.ToString("R", Invariant),
        p.Scale.ToString("R", Invariant), p.Opacity.ToString("R", Invariant), p.Background.ToString("R", Invariant), p.Visible ? "1" : "0" }) +
        (p.TextScale == 1 && p.Anchor == HudWidgetAnchor.Cockpit && p.WristPosition.Equals(Vector3.zero) && p.WristEuler.Equals(Vector3.zero) && p.WristScale == .6f
            ? p.Aspect == 1 ? "" : "|" + p.Aspect.ToString("R", Invariant)
            : "|" + string.Join("|", new[] { p.Aspect.ToString("R", Invariant), ((int)p.Anchor).ToString(Invariant),
                p.WristPosition.x.ToString("R", Invariant), p.WristPosition.y.ToString("R", Invariant), p.WristPosition.z.ToString("R", Invariant),
                p.WristEuler.x.ToString("R", Invariant), p.WristEuler.y.ToString("R", Invariant), p.WristEuler.z.ToString("R", Invariant),
                p.WristScale.ToString("R", Invariant) })) +
        (p.TextScale == 1 ? "" : "|" + p.TextScale.ToString("R", Invariant));
    private static HudWidgetPose Decode(string id, string text, HudWidgetPose fallback)
    {
        var parts = (text ?? "").Split('|');
        if (parts.Length != 10 && parts.Length != 11 && parts.Length != 19 && parts.Length != 20)
            return fallback;
        var values = new float[9];
        for (var i = 0; i < values.Length; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, Invariant, out values[i]))
                return fallback;
        if (parts[9] != "0" && parts[9] != "1")
            return fallback;
        var aspect = 1f;
        if (parts.Length >= 11 && !float.TryParse(parts[10], NumberStyles.Float, Invariant, out aspect))
            aspect = 1;
        var pose = new HudWidgetPose(new Vector3(values[0], values[1], values[2]), new Vector3(values[3], values[4], values[5]),
            values[6], values[7], values[8], parts[9] == "1", aspect);
        if (parts.Length >= 19)
        {
            // A malformed attachment never discards the older cockpit pose.
            var wrist = new float[7];
            var valid = int.TryParse(parts[11], NumberStyles.Integer, Invariant, out var anchor) && anchor >= 0 && anchor <= 2;
            for (var i = 0; i < wrist.Length; i++)
                valid &= float.TryParse(parts[12 + i], NumberStyles.Float, Invariant, out wrist[i]);
            if (valid)
            {
                pose.Anchor = (HudWidgetAnchor)anchor;
                pose.WristPosition = new Vector3(wrist[0], wrist[1], wrist[2]);
                pose.WristEuler = new Vector3(wrist[3], wrist[4], wrist[5]);
                pose.WristScale = wrist[6];
            }
        }
        // Appending text size keeps every older cockpit/wrist field in place.
        // A bad text value must never discard a valid saved placement.
        if (parts.Length == 20 && float.TryParse(parts[19], NumberStyles.Float, Invariant, out var textScale))
            pose.TextScale = textScale;
        return Sanitize(id, pose);
    }
    private static string Section(string key)
    {
        using var hash = SHA256.Create();
        return "VR HUD Widgets " + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 32);
    }
}
