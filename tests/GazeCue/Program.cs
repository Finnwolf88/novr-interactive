using System.Reflection;
using BepInEx.Configuration;
using NOVR;
using NOVR.MotionControls;
using NuclearOption.UIStyleSystem;
using UnityEngine;

var count = 0;
void Check(bool ok, string message) { count++; if (!ok) throw new Exception(message); }
void Near(float a, float b, string message) => Check(Math.Abs(a - b) < .0001f, message);
var dir = Path.Combine(Path.GetTempPath(), "novr-gaze-cue-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    var file = new ConfigFile(Path.Combine(dir, "cue.cfg"), false) { SaveOnConfigSet = false };
    var config = new ModConfiguration(file);
    var settings = config.LookCue;
    Check(settings.Size.Value == 1 && settings.Opacity.Value == .65f && settings.Shape.Value == GazeCueShape.Diamond && settings.CurrentShape == GazeCueShape.Diamond,
        "The game's own diamond is the default cue; size and opacity defaults are unchanged");
    Check(settings.CurrentLockPriority == GazeLockPriority.Game && !settings.FriendlyUnits.Value,
        "Gaze lock uses the game's own ranking and skips friendly units by default");
    var go = GazeRingGraphic.Create(new GameObject("parent").transform);
    var cue = go.GetComponent<GazeRingGraphic>();
    void Refresh() => typeof(GazeRingGraphic).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(cue, null);
    var original = cue.Mesh();
    Check(cue.rectTransform.sizeDelta == new Vector2(60, 60), "Default remains 60-pixel cue");
    // Default diamond: a dark contrast rim behind the HUD-coloured stroke, each
    // a closed four-edge outline with the game sprite's 2:1 proportions.
    Check(original.Vertices.Count == 20 && original.Triangles.Count == 16, "Diamond draws a rim loop and a stroke loop of four edges");
    Near(original.Vertices[1].p.x, 30, "Diamond rim spans the full cue width");
    Near(original.Vertices[3].p.y, 15, "Diamond is half as tall as it is wide, like the game's designator");
    Near(original.Vertices[11].p.x, 30 * .965f, "Diamond stroke outer corner");
    Near(original.Vertices[10].p.x / original.Vertices[11].p.x, .74f, "Diamond stroke inner edge sits at the game sprite's 74%");
    Near(original.Vertices[13].p.y / original.Vertices[11].p.x, .5f, "Diamond stroke keeps the 2:1 proportions");
    Near(original.Vertices[0].color.a, .65f * .65f, "Diamond contrast rim alpha");
    Near(original.Vertices[10].color.a, .65f, "Diamond stroke uses the configured cue opacity");
    Check(settings.VerticalAngle == -1 && cue.rectTransform.anchoredPosition.x == 0, "Default shifts cue slightly lower without lateral movement");
    Near((float)Math.Atan(cue.rectTransform.anchoredPosition.y * GazeCueSettings.CanvasScale / GazeCueSettings.ViewDepthMeters) * 180 / MathF.PI,
        -1, "Default is exactly one degree below view centre");
    Check(!cue.raycastTarget, "Cue cannot interfere with controller pointers");
    Near(cue.color.a, .65f, "Original base alpha unchanged");
    settings.Shape.Value = GazeCueShape.Circle;
    Refresh();
    var circle = cue.Mesh();
    Check(circle.Vertices.Count == 260 && circle.Triangles.Count == 256, "Original two 64-segment rings preserved");
    Near(circle.Vertices[0].p.x, 30 * .83f, "Original contrast rim inner radius");
    Near(circle.Vertices[1].p.x, 30, "Original contrast rim outer radius");
    Near(circle.Vertices[130].p.x, 30 * .87f, "Original green ring inner radius");
    Near(circle.Vertices[131].p.x, 30 * .97f, "Original green ring outer radius");
    Near(circle.Vertices[0].color.a, .65f * .65f, "Original contrast rim alpha");
    settings.Shape.Value = GazeCueShape.Diamond;
    Refresh();
    settings.Size.Value = -10;
    settings.Opacity.Value = -10;
    Check(settings.Scale == .5f && settings.Alpha == .05f, "Config ranges prevent unusable negative geometry/alpha");
    settings.Size.Value = 100;
    settings.Opacity.Value = 100;
    Check(settings.Scale == 2.5f && settings.Alpha == 1, "Config ranges cap size/opacity");
    settings.Shape.Value = (GazeCueShape)999;
    Check(settings.CurrentShape == GazeCueShape.Diamond, "Invalid shape falls back to the default diamond");
    settings.Size.Value = float.NaN;
    settings.Opacity.Value = float.NaN;
    Check(float.IsFinite(settings.Scale) && settings.Scale >= .5f && settings.Scale <= 2.5f &&
        float.IsFinite(settings.Alpha) && settings.Alpha >= .05f && settings.Alpha <= 1, "Nonfinite config cannot create missing geometry");
    settings.Reset();
    settings.Size.Value = 1.7f;
    Refresh();
    Near(cue.rectTransform.sizeDelta.x, 102, "Size changes cue alone");
    Near(cue.color.a, .65f, "Size does not change opacity");
    settings.Opacity.Value = .35f;
    Refresh();
    Near(cue.rectTransform.sizeDelta.x, 102, "Opacity does not change size");
    Near(cue.color.a, .35f, "Opacity adjustable independently");
    foreach (var angle in new[] { -8f, -2.25f, 0f, .25f, 5f, 8f })
    {
        settings.VerticalDegrees.Value = angle;
        Refresh();
        var actual = (float)Math.Atan(cue.rectTransform.anchoredPosition.y * GazeCueSettings.CanvasScale / GazeCueSettings.ViewDepthMeters) * 180 / MathF.PI;
        Near(actual, angle, "Cue position is an angular offset from view centre");
        Near(cue.rectTransform.sizeDelta.x, 102, "Position does not change cue size");
        Near(cue.color.a, .35f, "Position does not change cue opacity");
        Check(cue.rectTransform.anchoredPosition.x == 0, "Vertical position cannot shift cue laterally");
        Check(settings.PositionLabel.Contains(angle < 0 ? "below" : angle > 0 ? "above" : "Centre"), "Position label states direction clearly");
    }
    settings.VerticalDegrees.Value = -100;
    Check(settings.VerticalAngle == -8, "Downward travel bounded");
    settings.VerticalDegrees.Value = 100;
    Check(settings.VerticalAngle == 8, "Upward travel bounded");
    settings.VerticalDegrees.Value = float.NaN;
    Check(float.IsFinite(settings.VerticalAngle) && float.IsFinite(settings.CanvasOffsetY), "Invalid position cannot hide or corrupt cue");
    config.InstrumentBrightness.Value = .5f;
    Refresh();
    Near(cue.color.a, .175f, "HUD brightness still multiplies configured alpha");
    ThemeManager.Active = new ThemeManager();
    Refresh();
    Near(cue.color.g, .8f, "Cue follows actual native HUD theme");
    foreach (var shape in Enum.GetValues<GazeCueShape>())
    {
        settings.Shape.Value = shape;
        foreach (var size in new[] { .5f, 1f, 2.5f })
        {
            settings.Size.Value = size;
            Refresh();
            var mesh = cue.Mesh();
            var radius = 30f * size;
            Check(mesh.Vertices.Count > 0 && mesh.Triangles.Count > 0, "Each shape produces geometry at min/default/max scale");
            Check(mesh.Vertices.All(v => float.IsFinite(v.p.x) && float.IsFinite(v.p.y) && Math.Abs(v.p.x) <= radius + .001f && Math.Abs(v.p.y) <= radius + .001f), "Geometry stays within bounded cue area");
            Check(mesh.Triangles.All(t => t.a >= 0 && t.b >= 0 && t.c >= 0 && t.a < mesh.Vertices.Count && t.b < mesh.Vertices.Count && t.c < mesh.Vertices.Count), "Mesh has valid triangle indices");
            Check(mesh.Triangles.All(t =>
            {
                var a = mesh.Vertices[t.a].p;
                var b = mesh.Vertices[t.b].p;
                var c = mesh.Vertices[t.c].p;
                return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) < 0;
            }), "Geometry has consistent original clockwise winding without zero-area triangles");
            if (shape != GazeCueShape.Dot)
                Check(mesh.Vertices.All(v => v.p.x * v.p.x + v.p.y * v.p.y >= radius * radius * .07f), "Circle/crosshair/brackets/diamond leave aiming centre open");
            else
                Check(mesh.Vertices.Any(v => v.p == Vector2.zero), "Dot has a filled centre");
        }
    }
    Check(cue.DirtyCount >= 3, "Changing shape invalidates the live mesh");
    settings.Reset();
    config.InstrumentBrightness.Value = 1;
    ThemeManager.Active = null;
    Refresh();
    var reset = cue.Mesh();
    Check(reset.Vertices.SequenceEqual(original.Vertices) && reset.Triangles.SequenceEqual(original.Triangles), "Reset restores the exact default diamond mesh/colors");
    foreach (var mode in Enum.GetValues<TargetCueMode>())
        foreach (var cockpit in new[] { false, true })
            foreach (var target in new[] { false, true })
                foreach (var selecting in new[] { false, true })
                    Check(TargetCueVisibility.Show(mode, cockpit, target, selecting) == (cockpit && mode != TargetCueMode.Off && (mode == TargetCueMode.Always || target)), "Context/Always/Off semantics unchanged, empty Select stays hidden");
    settings.Size.Value = 1.5f;
    settings.Opacity.Value = .4f;
    settings.Shape.Value = GazeCueShape.Brackets;
    settings.VerticalDegrees.Value = -2.25f;
    settings.LockPriority.Value = GazeLockPriority.AircraftFirst;
    settings.FriendlyUnits.Value = true;
    file.Save();
    var reloaded = new GazeCueSettings(new ConfigFile(Path.Combine(dir, "cue.cfg"), false));
    Check(reloaded.Scale == 1.5f && reloaded.Alpha == .4f && reloaded.CurrentShape == GazeCueShape.Brackets, "Custom appearance persists across reload");
    Check(reloaded.VerticalAngle == -2.25f, "Custom angular position persists across reload");
    Check(reloaded.CurrentLockPriority == GazeLockPriority.AircraftFirst && reloaded.FriendlyUnits.Value, "Gaze lock priority and friendly cue persist across reload");
    reloaded.Reset();
    Check(reloaded.VerticalAngle == -1, "Reset restores modest lower default");
    Check(reloaded.CurrentShape == GazeCueShape.Diamond, "Reset restores the game's diamond");
    Check(reloaded.CurrentLockPriority == GazeLockPriority.Game && !reloaded.FriendlyUnits.Value, "Reset restores the default gaze lock rules");
    GazeCueSettings Saved(string? priority, string name, bool applied = false)
    {
        var path = Path.Combine(dir, name + ".cfg");
        if (priority != null)
            File.WriteAllText(path, "[VR HUD]\n\nGaze Lock Priority = " + priority + "\n" + (applied ? "\nGaze Lock Game Default Applied = true\n" : ""));
        return new GazeCueSettings(new ConfigFile(path, false));
    }
    Check(Saved(null, "priority-new").LockPriority.Value == GazeLockPriority.Game, "A new installation starts with the game's ranking");
    Check(Saved("UnitsBeforeMissiles", "priority-stock").LockPriority.Value == GazeLockPriority.Game, "The former stock priority moves to the game's ranking once");
    foreach (var kept in new[] { GazeLockPriority.Nearest, GazeLockPriority.AircraftFirst })
        Check(Saved(kept.ToString(), "priority-kept-" + kept).LockPriority.Value == kept, "A chosen priority is kept: " + kept);
    Saved("UnitsBeforeMissiles", "priority-again").LockPriority.Value = GazeLockPriority.UnitsBeforeMissiles;
    Check(Saved(null, "priority-again").LockPriority.Value == GazeLockPriority.UnitsBeforeMissiles, "Units first picked after the switch stays");
    Check(Saved("UnitsBeforeMissiles", "priority-applied", applied: true).LockPriority.Value == GazeLockPriority.UnitsBeforeMissiles,
        "The move never runs twice");
    Check(Saved("NotAPriority", "priority-invalid").CurrentLockPriority == GazeLockPriority.Game, "An unreadable saved priority falls back to the game's ranking");
    GazeCueSettings Fresh(string? savedShape, string name)
    {
        var path = Path.Combine(dir, name + ".cfg");
        if (savedShape != null)
            File.WriteAllText(path, "[VR HUD]\n\nLook Cue Shape = " + savedShape + "\n");
        return new GazeCueSettings(new ConfigFile(path, false));
    }
    Check(Fresh(null, "new").Shape.Value == GazeCueShape.Diamond, "A new installation starts with the game's diamond");
    Check(Fresh("Circle", "stock").Shape.Value == GazeCueShape.Diamond, "The former stock circle moves to the diamond once");
    foreach (var kept in new[] { GazeCueShape.Dot, GazeCueShape.Crosshair, GazeCueShape.Brackets })
        Check(Fresh(kept.ToString(), "kept-" + kept).Shape.Value == kept, "A chosen non-default shape is kept");
    Fresh("Circle", "again").Shape.Value = GazeCueShape.Circle;
    Check(Fresh(null, "again").Shape.Value == GazeCueShape.Circle, "A circle picked after the switch stays a circle");
    CandidateChecks.Run(Check);
    PhysicalHudCandidateChecks.Run(Check);
    CandidateChecks.ResetContext();
    DynamicMap.GetFactionModeCalls = 0;
    var outSide = CandidateChecks.Marker(new Vector3(200, 0, 1000));
    var outAft = CandidateChecks.Marker(new Vector3(0, 0, -1000));
    var outHud = CandidateChecks.Hud(outSide, outAft);
    Check(!TargetCueCandidates.Nearby(outHud) && TargetCueCandidates.Pick(outHud) == null,
        "out-of-cone markers yield no candidate");
    Check(outSide.image!.canvasRenderer.InheritedAlphaCalls == 0 && outAft.image!.canvasRenderer.InheritedAlphaCalls == 0 &&
        SceneSingleton<TargetListSelector>.i!.CheckExclusionsCalls == 0 && DynamicMap.GetFactionModeCalls == 0,
        "out-of-cone markers skip GetInheritedAlpha, CheckExclusions, and GetFactionMode");
    CandidateChecks.ResetContext();
    DynamicMap.GetFactionModeCalls = 0;
    var firstInCone = CandidateChecks.Marker(new Vector3(30, 0, 1000));
    var secondInCone = CandidateChecks.Marker(new Vector3(0, 0, 1000));
    var earlyHud = CandidateChecks.Hud(firstInCone, secondInCone);
    Check(TargetCueCandidates.Nearby(earlyHud), "Nearby finds first eligible marker in cone");
    Check(firstInCone.image!.canvasRenderer.InheritedAlphaCalls == 1 && secondInCone.image!.canvasRenderer.InheritedAlphaCalls == 0 &&
        SceneSingleton<TargetListSelector>.i!.CheckExclusionsCalls == 1 && DynamicMap.GetFactionModeCalls == 1,
        "Nearby exits early on first eligible marker without checking remaining markers");
    Check(TargetCueCandidates.Pick(earlyHud) == secondInCone, "Pick still ranks all in-cone markers to pick closest alignment");
    SelectionChecks.Run(Check);
    OffsetRayChecks.Run(Check);
    Console.WriteLine($"PASS: {count} gaze-cue settings/default/geometry/candidate checks.");
}
finally { Directory.Delete(dir, true); }
