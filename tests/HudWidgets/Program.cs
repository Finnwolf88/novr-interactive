using System.Globalization;
using BepInEx.Configuration;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

var count = 0;
var directory = Path.Combine(Path.GetTempPath(), "novr-hud-widgets-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var previousCulture = CultureInfo.CurrentCulture;
try
{
    var path = Path.Combine(directory, "hud.cfg");
    var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
    var profiles = new HudWidgetProfiles(config);
    True(HudWidgetProfiles.Ids.SequenceEqual(new[]
    {
        "map", "weapons", "feed"
    }), "Only the three live IDs appear, in editor order");
    foreach (var definition in HudWidgetCatalog.All)
    {
        True(definition.Size.x > 0 && definition.Size.y > 0 &&
            !string.IsNullOrWhiteSpace(definition.Label) && !string.IsNullOrWhiteSpace(definition.Preview),
            "Every registered widget has explicit presentation metadata: " + definition.Id);
        Same(profiles.Load(null)[definition.Id], definition.DefaultPose,
            "Widget presentation and profile initialization use the same default: " + definition.Id);
    }
    True(HudWidgetCatalog.All.Select(d => d.Label).SequenceEqual(new[] { "Map", "Weapons", "Kill feed" }),
        "The editor labels follow the active ID order");
    Equal(HudWidgetCatalog.Get("weapons").Size.x, 460f, "Weapon panel matches the authored width");
    Equal(HudWidgetCatalog.Get("weapons").Size.y, 225f, "Weapon panel matches the authored height");
    Equal(HudWidgetCatalog.Get("feed").Size.x, 460f, "Kill feed matches the authored width");
    Equal(HudWidgetCatalog.Get("feed").Size.y, 110f, "Kill feed excludes mission notifications");
    Equal(HudWidgetCatalog.Get("map").Size.x, 300f, "Map retains its aspect-ratio base width");
    Equal(HudWidgetCatalog.Get("map").Size.y, 300f, "Map retains its aspect-ratio base height");
    Equal(HudWidgetCatalog.Get("feed").Preview, "Kill feed", "Edit mode identifies the feed even before a kill");
    Equal(HudWidgetCatalog.Presentation("unknown").Size.y, 270f, "Unknown widget presentation retains the historical feed fallback");
    Equal(HudWidgetCatalog.Label("unknown"), "HUD widget", "Unknown widget labels retain their fallback");
    foreach (var id in new[] { "SmallFighter1", "Multirole1", "modauthor/FS-3_Ternion", "other-author/custom-plane" })
    {
        var all = profiles.Load(id, 2);
        True(all.Count == 3 && HudWidgetProfiles.Ids.All(all.ContainsKey), "Every stock/custom aircraft receives all three editable widgets");
        True(!all["weapons"].Visible && all["map"].Visible && all["feed"].Visible,
            "A new aircraft slot starts with only the weapons panel hidden");
        var hidden = all["feed"];
        hidden.Visible = false;
        all["feed"] = hidden;
        profiles.Save(id, all, 2);
        var restored = profiles.Load(id, 2);
        True(restored.Count == 3 && !restored["feed"].Visible, "Universal availability preserves saved hide settings");
        True(profiles.Load(id, 1)["feed"].Visible, "Visibility stays independent across aircraft slots");
    }
    True(profiles.Load("").Count == 3 && !profiles.HasSavedLayout(""), "Missing metadata retains editable defaults without a fallback save");
    profiles.Save("", profiles.Load(""));
    True(!profiles.HasSavedLayout(""), "An unresolved aircraft identity never writes a shared profile");
    var factory = HudWidgetProfiles.FactoryDefaults;
    var defaults = profiles.Load(null);
    Equal(defaults.Count, 3, "Three independent widget types");
    True(!profiles.HasOverride(null) && !profiles.HasOverride("FS-20"), "New aircraft inherits defaults");
    foreach (var id in HudWidgetProfiles.Ids)
    {
        Same(defaults[id], factory[id], "Factory " + id);
        Same(profiles.Load("FS-20")[id], factory[id], "Uncustomized aircraft inherits factory " + id);
        True(defaults[id].Scale >= .60f && defaults[id].Scale <= .85f, "Readable compact factory scale " + id);
        Equal(defaults[id].Opacity, 1f, "Factory opacity " + id);
        Equal(defaults[id].Background, 0f, "Factory has no backplate " + id);
        Equal(defaults[id].Visible, id != "weapons", "Factory visibility " + id);
        var p = defaults[id].Position;
        True(Math.Sqrt(p.x * p.x + (p.y + .18f) * (p.y + .18f) + p.z * p.z) <= .55,
            "Default center within 55 cm of nominal shoulder " + id);
        True(Math.Abs(defaults[id].Euler.x) <= 30 && Math.Abs(defaults[id].Euler.y) <= 35 && defaults[id].Euler.z == 0,
            "Default tilts toward seated user without roll " + id);
    }
    var detached = profiles.Load("FS-20");
    detached["weapons"] = Pose(.15f, .7f, .4f, false);
    Same(profiles.Load("FS-20")["weapons"], factory["weapons"], "Unsaved preview/cancel cannot mutate saved config");
    factory["weapons"] = detached["weapons"];
    Same(HudWidgetProfiles.FactoryDefaults["weapons"], defaults["weapons"], "Caller cannot mutate factory defaults");

    var slotTwo = profiles.Load("FS-20", 2);
    slotTwo["weapons"] = Pose(.2f, .8f, .1f, true);
    profiles.Save("FS-20", slotTwo, 2);
    Same(profiles.Load("FS-20")["weapons"], defaults["weapons"], "Saving slot2 cannot replace slot1");
    Same(profiles.Load("VT-7", 2)["weapons"], defaults["weapons"], "A different aircraft's slot2 remains independent");
    var customized = profiles.Load("FS-20");
    customized["weapons"] = Pose(.45f, .6f, .4f, false);
    profiles.Save("FS-20", customized);
    True(profiles.HasOverride("FS-20"), "Saving creates an aircraft override");
    var slotThree = profiles.Load("FS-20", 3);
    slotThree["weapons"] = Pose(.9f, .5f, .8f, true);
    slotThree["map"] = Pose(-.3f, .8f, .2f, true);
    profiles.Save("FS-20", slotThree, 3);
    Same(profiles.Load("FS-20")["weapons"], customized["weapons"], "Slot3 save preserves slot1");
    Same(profiles.Load("FS-20")["map"], customized["map"], "Full slot1 layout stays stable when another slot changes");
    Same(profiles.Load("VT-7")["weapons"], defaults["weapons"], "Other aircraft never inherits another aircraft's customized layout");

    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
    var precise = new HudWidgetPose(new Vector3(.12345679f, -.8765432f, 1.2345679f), new Vector3(-32.1f, 67.23f, 0), 1.37f, .59f, .31f, false);
    profiles.Save("FS-20", new Dictionary<string, HudWidgetPose> { ["weapons"] = precise, ["unknown widget"] = precise });
    Same(profiles.Load("FS-20")["map"], customized["map"], "Partial save preserves other widgets");
    Equal(profiles.Load("FS-20").Count, 3, "Unknown widgets do not create new slots");
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
    var reloadedConfig = new ConfigFile(path, false) { SaveOnConfigSet = false };
    var reloaded = new HudWidgetProfiles(reloadedConfig);
    Same(reloaded.Load("FS-20")["weapons"], precise, "Positions/rotation/appearance persist across locales and process reload");
    Same(reloaded.Load("FS-20", 2)["weapons"], slotTwo["weapons"], "Slot2 persists across reload");
    Same(reloaded.Load("FS-20", 3)["weapons"], slotThree["weapons"], "Slot3 persists across reload");
    Same(reloaded.Load("VT-7")["weapons"], defaults["weapons"], "New aircraft remains factory after reload");
    reloaded.ResetAircraft("FS-20");
    True(!reloaded.HasOverride("FS-20"), "Reset removes aircraft override");
    Same(reloaded.Load("FS-20")["weapons"], defaults["weapons"], "Reset returns only the requested slot to factory");
    var resetReload = new HudWidgetProfiles(new ConfigFile(path, false) { SaveOnConfigSet = false });
    Same(resetReload.Load("FS-20")["weapons"], defaults["weapons"], "Reset override flag persists");
    Same(resetReload.Load("FS-20", 2)["weapons"], slotTwo["weapons"], "Resetting slot1 leaves slot2 intact");
    Same(resetReload.Load("FS-20", 3)["map"], slotThree["map"], "Resetting slot1 leaves slot3 intact");

    foreach (var id in HudWidgetProfiles.Ids)
    {
        var invalid = new HudWidgetPose(new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
            new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity), float.NaN, float.PositiveInfinity, float.NegativeInfinity, false);
        var safe = HudWidgetProfiles.Sanitize(id, invalid);
        var expected = HudWidgetProfiles.FactoryDefaults[id];
        expected.Visible = false;
        Same(safe, expected, "Nonfinite fields fall back safely " + id);
        var bounds = HudWidgetProfiles.Sanitize(id, new HudWidgetPose(new Vector3(-100, 100, -100), new Vector3(720, -450, 1080), -10, -1, 50));
        True(bounds.Position.x == -3 && bounds.Position.y == 3 && bounds.Position.z == -.5f, "Position clamps " + id);
        True(bounds.Euler.x == 0 && bounds.Euler.y == -90 && bounds.Euler.z == 0, "Angles normalize " + id);
        True(bounds.Scale == HudWidgetProfiles.MinScale && bounds.Opacity == HudWidgetProfiles.MinOpacity && bounds.Background == 1, "Appearance clamps " + id);
        var upper = HudWidgetProfiles.Sanitize(id, new HudWidgetPose(new Vector3(100, -100, 100), new Vector3(float.MaxValue, 0, 0), 20, 20, -20));
        True(upper.Position.x == 3 && upper.Position.y == -3 && upper.Position.z == 5, "Upper position clamps " + id);
        True(Math.Abs(upper.Euler.x) <= 180 && float.IsFinite(upper.Euler.x), "Extreme finite angle remains valid " + id);
        True(upper.Scale == HudWidgetProfiles.MaxScale && upper.Opacity == 1 && upper.Background == 0, "Upper appearance clamps " + id);
    }

    var malformed = new ConfigFile(Path.Combine(directory, "malformed.cfg"), false) { SaveOnConfigSet = false };
    var malformedProfiles = new HudWidgetProfiles(malformed);
    var section = "VR HUD Widgets " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("malformed"))).Substring(0, 32);
    malformed.Bind(section, "Use aircraft layout", true).Value = true;
    foreach (var value in new[] { "", "1|2|3", "a|b|c|0|0|0|1|1|0|1", "0|0|1|0|0|0|1|1|0|maybe" })
    {
        malformed.Bind(section, "map", "").Value = value;
        Same(malformedProfiles.Load("malformed")["map"], HudWidgetProfiles.FactoryDefaults["map"], "Malformed config recovers");
    }
    malformed.Bind(section, "map", "").Value = "NaN|Infinity|-Infinity|NaN|Infinity|-Infinity|NaN|Infinity|-Infinity|0";
    var malformedSafe = malformedProfiles.Load("malformed")["map"];
    True(float.IsFinite(malformedSafe.Position.x) && float.IsFinite(malformedSafe.Scale) && !malformedSafe.Visible, "Nonfinite persisted values sanitized on read");
    var specialKey = "modded/aircraft[variant]\nwith=characters";
    malformedProfiles.Save(specialKey, new Dictionary<string, HudWidgetPose> { ["feed"] = precise });
    Same(malformedProfiles.Load(specialKey)["feed"], precise, "Arbitrary modded aircraft IDs round-trip through hash");
    True(malformed.Keys.All(k => !k.Section.Contains("aircraft[") && !k.Section.Contains('\n')), "Aircraft identity never becomes a config section verbatim");
    malformedProfiles.Save("fs-20", new Dictionary<string, HudWidgetPose> { ["weapons"] = precise });
    Same(malformedProfiles.Load("FS-20")["weapons"], HudWidgetProfiles.FactoryDefaults["weapons"], "Distinct case-sensitive aircraft IDs remain separate");
    malformedProfiles.Save("", new Dictionary<string, HudWidgetPose> { ["weapons"] = precise });
    Same(malformedProfiles.Load(null)["weapons"], HudWidgetProfiles.FactoryDefaults["weapons"], "Empty aircraft key cannot accidentally replace defaults");

    HudWidgetTextSizeChecks.Run(directory, True);
    Console.WriteLine("HUD text-size persistence checks passed (legacy records, wrist attachments, aircraft slots, and validation).");
    HudWidgetGestureChecks.Run(True);
    HudWidgetCornerAcquireChecks.Run(True);
    CockpitWidgetSpaceChecks.Run(True);
    WristMenuMotionChecks.Run(True);
    HudWidgetLayoutPersistenceChecks.Run(directory, True);
    HudWidgetDefaultPlacementChecks.Run(directory, True);
    HudWidgetSightLineChecks.Run(True);
    StockHudLayoutChecks.Run(True);
    HudWidgetLegacyProfileChecks.Run(directory, True);
    HudWidgetAngleChecks.Run(True);
    HudWidgetMotionChecks.Run(True);
    HudWidgetTwoHandChecks.Run(True);
    HudWidgetMapShapeChecks.Run(True);
    HudWidgetAspectPersistenceChecks.Run(directory, True);
    Console.WriteLine($"HUD widget checks passed: {count} assertions (real config persistence, gesture math, and meter-space conversion).");
}
finally { CultureInfo.CurrentCulture = previousCulture; Directory.Delete(directory, true); }

HudWidgetPose Pose(float x, float opacity, float background, bool visible) => new(new Vector3(x, -.25f, .9f), new Vector3(0, 8, 0), 1.2f, opacity, background, visible);
void Same(HudWidgetPose a, HudWidgetPose b, string label) => True(a.Position.x == b.Position.x && a.Position.y == b.Position.y && a.Position.z == b.Position.z &&
    a.Euler.x == b.Euler.x && a.Euler.y == b.Euler.y && a.Euler.z == b.Euler.z && a.Scale == b.Scale && a.Aspect == b.Aspect && a.TextScale == b.TextScale && a.Opacity == b.Opacity && a.Background == b.Background && a.Visible == b.Visible, label);
void Equal<T>(T a, T b, string label) => True(EqualityComparer<T>.Default.Equals(a, b), label);
void True(bool value, string label) { if (!value) throw new Exception(label); count++; }
