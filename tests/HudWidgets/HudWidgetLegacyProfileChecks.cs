using BepInEx.Configuration;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

internal static class HudWidgetLegacyProfileChecks
{
    internal static void Run(string directory, Action<bool, string> check)
    {
        var path = Path.Combine(directory, "ten-widget-layout.cfg");
        var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
        var retired = new[] { "threats", "ew", "countermeasures", "objectives", "auxiliary", "power", "damage" };
        var keys = new[] { "FS-20", "mod-author/wing-sweep" };
        var originals = new Dictionary<(string section, string id), string>();
        const string marker = "Compact reachable defaults applied";
        const string shared = "VR HUD Widgets - Defaults";
        const string sharedFeed = "0.285|-0.12|0.85|0|12|0|1|1|0|1";
        config.Bind(shared, "feed", sharedFeed);
        originals[(shared, "feed")] = sharedFeed;
        foreach (var key in keys)
            for (var slot = 1; slot <= 3; slot++)
            {
                var section = Section(key, slot);
                config.Bind(section, "Use aircraft layout", true).Value = true;
                if (slot != 1)
                    config.Bind(section, marker, true).Value = true;
                // Include a historical factory value as well as custom positions.
                // A saved slot always wins, even without a migration marker.
                config.Bind(section, "weapons", "0.34|-0.34|0.75|0|12|0|1|1|0|1");
                if (slot != 1 || key != keys[0])
                    config.Bind(section, "map", $"0.{slot}|-0.45|0.55|15|25|0|1|0.75|0|1|1.4");
                config.Bind(section, "feed", "0.23|-0.31|0.84|15|-28|0|1.2|0.61|0.27|0|1|2|0.03|0.02|0.05|35|20|-15|0.53|1.3");
                for (var i = 0; i < retired.Length; i++)
                {
                    // Noncanonical decimals expose accidental decoding and re-encoding.
                    var raw = $"0.{i + 1}00|-0.600|1.{slot}00|-17|23|0|1.200|0.750|0.250|{i % 2}";
                    config.Bind(section, retired[i], raw);
                    originals[(section, retired[i])] = raw;
                }
            }
        config.Save();
        var initial = File.ReadAllText(path);
        config = new ConfigFile(path, false) { SaveOnConfigSet = false };
        var profiles = new HudWidgetProfiles(config);
        check(profiles.Load(null)["feed"].Equals(HudWidgetProfiles.FactoryDefaults["feed"]) &&
            profiles.Load("new-aircraft")["feed"].Equals(HudWidgetProfiles.FactoryDefaults["feed"]),
            "A shared notifications layout cannot override the new kill feed defaults");
        foreach (var key in keys)
            for (var slot = 1; slot <= 3; slot++)
            {
                var layout = profiles.Load(key, slot);
                check(profiles.HasSavedLayout(key, slot) && layout.Count == 3, "Old slots retain exactly the three active panels");
                check(layout["weapons"].Position.Equals(new Vector3(.34f, -.34f, .75f)) && layout["weapons"].Euler.y == 12,
                    "Saved weapons placement survives a change of defaults");
                check(layout["weapons"].Visible, "Previously enabled weapons panels remain visible");
                if (slot == 1 && key == keys[0])
                    check(layout["map"].Equals(HudWidgetProfiles.FactoryDefaults["map"]),
                        "Slots created before the map was introduced get its reachable default");
                else
                    check(layout["map"].Position.x == slot / 10f && layout["map"].Aspect == 1.4f,
                        "Map location and shape are still slot-specific");
                var feed = layout["feed"];
                check(feed.Anchor == HudWidgetAnchor.RightWrist && feed.WristScale == .53f && feed.TextScale == 1.3f &&
                    !feed.Visible && feed.Background == .27f && feed.Opacity == .61f,
                    "A previous notifications panel retains attachment, appearance and visibility");
            }
        check(File.ReadAllText(path) == initial, "Loading older profiles never rewrites saved data");

        var map = profiles.Load(keys[0], 2)["map"];
        map.Visible = false;
        profiles.Save(keys[0], new() { ["map"] = map, ["auxiliary"] = map }, 2);
        profiles.ResetAircraft(keys[1], 3);
        check(config.Keys.All(k => k.Key is "Use aircraft layout" or "map" or "weapons" or "feed"),
            "Load, save and reset bind only active settings");

        config = new ConfigFile(path, false) { SaveOnConfigSet = false };
        profiles = new HudWidgetProfiles(config);
        check(!profiles.Load(keys[0], 2)["map"].Visible && profiles.Load(keys[0], 2)["feed"].TextScale == 1.3f,
            "Editing the map in a legacy slot preserves kill feed text size");
        check(!profiles.HasSavedLayout(keys[1], 3) && profiles.HasSavedLayout(keys[0], 3), "Reset clears only the chosen slot");
        check(!profiles.Load(keys[1], 3)["weapons"].Visible && profiles.Load(keys[0], 2)["weapons"].Visible &&
            profiles.Load(keys[1], 2)["weapons"].Visible, "Reset hides weapons only in the reset slot, even after reopening");
        foreach (var pair in originals)
            check(config.Bind(pair.Key.section, pair.Key.id, "").Value == pair.Value,
                "Retired saved settings survive edits and resets verbatim: " + pair.Key);
        check(config.Bind(Section(keys[1], 3), marker, false).Value, "The original migration marker remains untouched");
    }

    private static string Section(string key, int slot) => "VR HUD Widgets " +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key))).Substring(0, 32) +
        (slot == 1 ? "" : " Slot " + slot);
}
