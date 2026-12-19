using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

internal readonly struct HudWidgetDefinition
{
    internal readonly string Id;
    internal readonly string Label;
    internal readonly Vector2 Size;
    internal readonly HudWidgetPose DefaultPose;
    internal readonly string Preview;

    internal HudWidgetDefinition(string id, string label, Vector2 size, Vector3 position,
        string preview, float scale = .65f, Vector3 rotation = default, bool visible = true)
    {
        Id = id;
        Label = label;
        Size = size;
        DefaultPose = new HudWidgetPose(position, rotation, scale, visible: visible);
        Preview = preview;
    }
}

// Stable IDs are persisted in aircraft profiles. Add a widget here, then wire
// its native source separately; source ownership/restoration is not UI metadata.
internal static class HudWidgetCatalog
{
    internal const float MetresPerPixel = .0007f;
    // Cockpit-relative metres from the settled head position. Keep a clear
    // forward sight line with the two status panels above the map. The weapons
    // rectangle matches the 0.35 TopRightPanel's original aspect ratio.
    internal static readonly IReadOnlyList<HudWidgetDefinition> All = Array.AsReadOnly(new[]
    {
        new HudWidgetDefinition("map", "Map", new Vector2(300, 300), new Vector3(.25f, -.14f, .36f),
            "Tactical map\nTerrain and units", .85f, new Vector3(18, 35, 0)),
        new HudWidgetDefinition("weapons", "Weapons", new Vector2(460, 225), new Vector3(.23f, .085f, .33f),
            "Selected weapon\nAmmunition · readiness", .70f, new Vector3(-12, 35, 0), visible: false),
        new HudWidgetDefinition("feed", "Kill feed", new Vector2(460, 110), new Vector3(-.23f, .085f, .33f),
            "Kill feed", scale: .65f, rotation: new Vector3(-12, -35, 0))
    });

    private static readonly Dictionary<string, HudWidgetDefinition> ById = Index();
    private static readonly HudWidgetDefinition Unknown = new("", "HUD widget", new Vector2(460, 270),
        new Vector3(0, -.2f, .8f), "HUD widget", scale: 1f);

    private static Dictionary<string, HudWidgetDefinition> Index()
    {
        var result = new Dictionary<string, HudWidgetDefinition>(StringComparer.Ordinal);
        foreach (var definition in All)
            result.Add(definition.Id, definition);
        return result;
    }

    internal static HudWidgetDefinition Get(string id) => ById[id];

    // Keep the historical presentation fallback for callers with an unknown ID.
    // Registered widgets always have a complete definition in All.
    internal static HudWidgetDefinition Presentation(string id) => id != null && ById.TryGetValue(id, out var definition)
        ? definition : Unknown;

    internal static string[] CreateIds()
    {
        var ids = new string[All.Count];
        for (var index = 0; index < ids.Length; index++)
            ids[index] = All[index].Id;
        return ids;
    }

    internal static Dictionary<string, HudWidgetPose> CreateDefaults()
    {
        var result = new Dictionary<string, HudWidgetPose>(StringComparer.Ordinal);
        foreach (var definition in All)
            result.Add(definition.Id, definition.DefaultPose);
        return result;
    }

    internal static string Label(string id) => Presentation(id).Label;
}
