using NOVR;
using NOVR.Rendering;
using NOVR.VrUi;

internal static class FoveationMenuChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Existing saved indices must retain their meanings when the page moves
        // from four buttons to a six-position slider, even on unsupported PCs.
        var labels = new[] { "Off", "Mild", "Balanced", "Strong", "Extreme", "Maximum" };
        CheckFixedCenter(check, labels);
        CheckWindowsPage(check, labels);
        foreach (var available in new[] { false, true })
        foreach (var level in Enumerable.Range(0, labels.Length))
        {
            FixedFoveationRuntime.Reset(available);
            var settings = ModConfiguration.Instance.FixedFoveation;
            settings.Level.Value = (FixedFoveationLevel)level;
            settings.Level.Writes = 0;
            var menu = new WristMenu();
            var page = menu.BuildFoveation();
            menu.Refresh();
            var slider = menu.Scalars.Single().Value;
            check(page.Name == "FOVEATED RENDERING" && menu.Choices.Count == 0 &&
                  slider.Min == 0 && slider.Max == 5 && slider.Step == 1,
                "Foveation uses one six-position strength slider, including Off.");
            check(slider.Read() == level && slider.Format(slider.Read()) == labels[level] &&
                  settings.Level.Writes == 0 && settings.UseEyeTracking.Writes == 0 &&
                  settings.MeasureGpuCost.Writes == 0 && FixedFoveationRuntime.Calls.Count == 0,
                "Building/refreshing preserves saved level and independent options: " + labels[level]);
            check(slider.Slider.interactable == (available || level != 0),
                "Unsupported setups can turn an existing selection Off but cannot opt in from Off.");
        }

        FixedFoveationRuntime.Reset(true);
        var supported = new WristMenu();
        var supportedPage = supported.BuildFoveation();
        supported.Refresh();
        var strength = supported.Scalars.Single().Value;
        foreach (var level in Enumerable.Range(0, labels.Length))
        {
            strength.Write(level);
            check(FixedFoveationRuntime.Calls[^1] == "level:" + level &&
                  ModConfiguration.Instance.FixedFoveation.RequestedLevel == (FixedFoveationLevel)level,
                "Each discrete page value reaches the runtime setter with its unchanged numeric ID.");
        }
        var eyes = supportedPage.transform.Checks["Follow eye tracking"];
        var measure = supportedPage.transform.Checks["Measure GPU cost"];
        eyes.Write(true);
        check(ModConfiguration.Instance.FixedFoveation.UseEyeTracking.Value &&
              ModConfiguration.Instance.FixedFoveation.RequestedLevel == FixedFoveationLevel.Maximum &&
              !ModConfiguration.Instance.FixedFoveation.MeasureGpuCost.Value,
            "Eye tracking is independently selectable and does not change strength or measurements.");
        strength.Write(1);
        check(ModConfiguration.Instance.FixedFoveation.UseEyeTracking.Value,
            "Strength changes retain the user's independent eye-tracking preference.");
        measure.Write(true);
        check(ModConfiguration.Instance.FixedFoveation.UseEyeTracking.Value &&
              ModConfiguration.Instance.FixedFoveation.RequestedLevel == FixedFoveationLevel.Mild &&
              ModConfiguration.Instance.FixedFoveation.MeasureGpuCost.Value,
            "GPU diagnostics remain independently selectable.");

        FixedFoveationRuntime.IsAvailable = false;
        FixedFoveationRuntime.Status = "Unavailable on Linux/Proton.";
        FixedFoveationRuntime.EyeTrackingStatus = "Eye tracking inactive on this setup.";
        supported.Refresh();
        check(strength.Slider.interactable && eyes.Toggle.interactable && measure.Toggle.interactable &&
              supported.LiveText.SequenceEqual(new[] { FixedFoveationRuntime.EyeTrackingStatus, FixedFoveationRuntime.Status }),
            "Losing support displays runtime reasons and retains the ability to disable every saved option.");
        strength.Write(0);
        eyes.Write(false);
        measure.Write(false);
        supported.Refresh();
        check(ModConfiguration.Instance.FixedFoveation.RequestedLevel == FixedFoveationLevel.Off &&
              !strength.Slider.interactable && !eyes.Toggle.interactable && !measure.Toggle.interactable,
            "Explicit Off reaches the runtime; unsupported controls disable after saved options are cleared.");
        FixedFoveationRuntime.IsAvailable = true;
        supported.Refresh();
        check(strength.Slider.interactable && eyes.Toggle.interactable && measure.Toggle.interactable,
            "Controls become available again without changing saved settings.");

        var widgets = supportedPage.transform.Widgets;
        check(widgets.Count == 8 && widgets.All(w => w.Left >= -310 && w.Right <= 310 && w.Top <= 232 && w.Bottom >= -244),
            "Actual page positions keep all eight rows inside the shared menu header/footer and side bounds.");
        var rows = widgets.OrderByDescending(w => w.Y).ToArray();
        check(rows.Zip(rows.Skip(1)).All(pair => pair.First.Bottom - pair.Second.Top >= 4),
            "Foveation controls, live labels and notes have at least four pixels of vertical separation.");
        check(widgets.Where(w => w.Label == "Live text").Select(w => w.Height).SequenceEqual(new[] { 32f, 94f }),
            "The page reserves distinct gaze text and a four-line runtime status area.");
        check(supported.Notes.Any(note => note.Contains("test levels")) &&
              supported.Notes.Any(note => note.Contains("4×4") && note.Contains("MSAA off") && note.Contains("2×2")) &&
              supported.Notes.Any(note => note.Contains("world opaques") && note.Contains("whole-frame line")),
            "Visible notes identify the aggressive test levels, MSAA rate cap and measurement scope.");
    }

    private static void CheckFixedCenter(Action<bool, string> check, string[] labels)
    {
        FixedFoveationRuntime.Reset(false);
        var settings = ModConfiguration.Instance.FixedFoveation;
        settings.CenterScale.Value = 1.127f;
        settings.CenterScale.Writes = 0;
        var menu = new WristMenu();
        var page = menu.BuildFixedCenter();
        menu.Refresh();
        var strength = menu.Scalars["Strength"];
        var size = menu.Scalars["Clear center size"];
        check(page.Name == "FOVEATED RENDERING" && page.transform.Checks.Count == 0 &&
              page.transform.Widgets.Any(w => w.Label.Contains("Vulkan")) &&
              strength.Min == 0 && strength.Max == 5 && strength.Step == 1 && strength.Read() == 0 &&
              size.Min == .6f && size.Max == 1.4f && size.Step == .05f && size.Read() == 1.127f &&
              settings.Level.Writes == 0 && settings.CenterScale.Writes == 0,
            "The fixed-center page exposes only preset and size sliders and preserves a custom size on refresh.");
        size.Write(.75f);
        check(size.Format(size.Read()) == "75%" && settings.RequestedLevel == FixedFoveationLevel.Off,
            "Sizing the center while Off cannot silently opt in.");
        for (var i = 0; i < labels.Length; i++)
        {
            strength.Write(i);
            check(settings.RequestedLevel == (FixedFoveationLevel)i && strength.Format(strength.Read()) == labels[i] &&
                  settings.RequestedCenterScale == .75f, "Each preset retains the custom center size.");
        }
        LinuxGazeShading.FixedStatus = "Unavailable on this renderer.";
        menu.Refresh();
        check(menu.Status == LinuxGazeShading.FixedStatus && strength.Read() == 5,
            "A saved strength is distinct from the renderer's reported state.");
        menu.Actions["Reset size to 100%"]();
        check(size.Read() == 1 && strength.Read() == 5, "Reset restores the current preset size only.");
        size.Write(1.35f);
        menu.Actions["Turn off"]();
        LinuxGazeShading.FixedStatus = "Off";
        menu.Refresh();
        check(menu.Status == "Off" && strength.Read() == 0 && size.Read() == 1.35f &&
              settings.MeasureGpuCost.Writes == 0 && settings.UseEyeTracking.Writes == 0 &&
              settings.GazeClouds.Writes == 0 && FixedFoveationRuntime.Calls.Count == 0,
            "One tap turns off the saved level and leaves legacy controls alone.");
        var widgets = page.transform.Widgets;
        check(widgets.Count == 8 && widgets.All(w => w.Left >= -310 && w.Right <= 310 && w.Top <= 232 && w.Bottom >= -244) &&
              widgets.All(a => widgets.All(b => a == b || a.Left - b.Right >= 4 || b.Left - a.Right >= 4 ||
                  a.Bottom - b.Top >= 4 || b.Bottom - a.Top >= 4)),
            "Fixed-center menu controls and runtime status fit inside the shared page with no overlapping rows.");
    }

    private static void CheckWindowsPage(Action<bool, string> check, string[] labels)
    {
        FixedFoveationRuntime.Reset(false, windows: true);
        var settings = ModConfiguration.Instance.FixedFoveation;
        var menu = new WristMenu();
        var page = menu.BuildFixedCenter();
        var controls = page.transform.Checks;
        var strength = menu.Scalars["Strength"];
        var size = menu.Scalars["Clear center size"];
        var eyes = controls["Eye tracking"];
        var measure = controls["Measure GPU cost"];
        var clouds = controls["Clouds · solo"];
        check(controls.Count == 3 && !menu.Actions.ContainsKey("Reset size to 100%") &&
              page.transform.Widgets.Single(w => w.Label == "Clouds · solo") is { X: 160, Y: -28, Width: 300 },
            "The solo cloud checkbox occupies the Vulkan-only size reset row on Windows.");
        check(page.Name == "FOVEATED RENDERING" && page.transform.Widgets.Any(w => w.Label.Contains("NVIDIA")) &&
              FixedFoveationRuntime.Calls.Count == 0, "Building the Windows page does not probe during startup.");
        menu.Refresh();
        check(!clouds.Toggle.interactable && !clouds.Toggle.isOn && settings.GazeClouds.Writes == 0,
            "Opening the page cannot opt into cloud shading.");
        check(FixedFoveationRuntime.Calls.SequenceEqual(new[] { "probe" }) &&
              !strength.Slider.interactable && !size.Slider.interactable && !eyes.Toggle.interactable &&
              !measure.Toggle.interactable && settings.Level.Writes == 0 && settings.UseEyeTracking.Writes == 0,
            "Opening the Windows page requests detection without implicitly enabling an option.");
        strength.Write(4);
        eyes.Write(true);
        measure.Write(true);
        check(strength.Read() == 0 && !settings.UseEyeTracking.Value && !settings.MeasureGpuCost.Value,
            "Late input cannot bypass the unsupported Windows renderer.");
        FixedFoveationRuntime.IsAvailable = true;
        menu.Refresh();
        check(strength.Slider.interactable && size.Slider.interactable && eyes.Toggle.interactable &&
              measure.Toggle.interactable && !eyes.Toggle.isOn && !measure.Toggle.isOn && !clouds.Toggle.interactable,
            "An available renderer unlocks the controls without changing saved options.");
        FixedFoveationRuntime.Calls.Clear();
        eyes.Write(true);
        menu.Refresh();
        check(FixedFoveationRuntime.Calls[0] == "follow:True" && strength.Format(strength.Read()) == "Balanced" &&
              eyes.Toggle.isOn && !measure.Toggle.isOn,
            "Eye tracking uses the FollowEyes callback and displays Balanced when enabling from Off.");
        check(clouds.Toggle.interactable && !clouds.Toggle.isOn && settings.GazeClouds.Writes == 0,
            "Enabling eye tracking unlocks the solo experiment without selecting it.");
        clouds.Write(true);
        menu.Refresh();
        check(clouds.Toggle.isOn && settings.GazeClouds.Value && settings.GazeClouds.Writes == 1 &&
              strength.Read() == 2 && eyes.Toggle.isOn && !measure.Toggle.isOn,
            "Clouds has its own persistent opt-in independent of strength and GPU diagnostics.");
        size.Write(1.15f);
        measure.Write(true);
        for (int i = 1; i < labels.Length; i++)
        {
            strength.Write(i);
            check(FixedFoveationRuntime.Calls[^1] == "level:" + i && strength.Format(strength.Read()) == labels[i] &&
                  settings.UseEyeTracking.Value && settings.MeasureGpuCost.Value && size.Read() == 1.15f,
                "Windows preset changes go through runtime gating and retain independent options.");
        }
        eyes.Write(false);
        menu.Refresh();
        check(clouds.Toggle.isOn && clouds.Toggle.interactable,
            "The user can withdraw a previous cloud opt-in after switching to fixed center.");
        clouds.Write(false);
        menu.Refresh();
        check(!clouds.Toggle.interactable && !clouds.Toggle.isOn && strength.Read() == 5,
            "A nonzero fixed strength alone cannot opt into gaze-driven clouds.");
        eyes.Write(true);
        check(strength.Read() == 5, "Enabling tracking preserves an existing nonzero strength.");
        FixedFoveationRuntime.TrackingLine = "Gaze detected · Waiting for both eye draws";
        FixedFoveationRuntime.Status = "Waiting for a flight.";
        menu.Refresh();
        check(menu.LiveText.SequenceEqual(new[] { FixedFoveationRuntime.TrackingLine, FixedFoveationRuntime.Status }),
            "The Windows page separates tracking confidence from shading status.");
        strength.Write(0);
        menu.Refresh();
        check(!eyes.Toggle.isOn && settings.UseEyeTracking.Value && !clouds.Toggle.interactable,
            "A saved preference alone does not display active tracking at strength Off.");
        strength.Write(3);
        menu.Refresh();
        check(clouds.Toggle.interactable, "Restoring the tracked strength exposes the cloud option again.");
        clouds.Write(true);
        FixedFoveationRuntime.IsAvailable = false;
        menu.Refresh();
        check(eyes.Toggle.interactable && strength.Slider.interactable && measure.Toggle.interactable &&
              !size.Slider.interactable, "Users can opt out after a lost renderer.");
        menu.Actions["Turn off"]();
        menu.Refresh();
        check(!settings.UseEyeTracking.Value && !eyes.Toggle.isOn && !strength.Slider.interactable &&
              strength.Read() == 0 && size.Read() == 1.15f && measure.Toggle.isOn,
            "Turn off clears strength and tracking without changing the center or diagnostics.");
        check(clouds.Toggle.interactable && clouds.Toggle.isOn, "Cloud preference can be cleared after loss of support.");
        clouds.Write(false);
        measure.Write(false);
        menu.Refresh();
        check(!measure.Toggle.interactable && !measure.Toggle.isOn && !clouds.Toggle.interactable && !clouds.Toggle.isOn,
            "Disabled diagnostic and cloud options stay unavailable on unsupported hardware.");
        var widgets = page.transform.Widgets;
        check(widgets.All(w => w.Left >= -310 && w.Right <= 310 && w.Top <= 232 && w.Bottom >= -244) &&
              widgets.Select((a, i) => widgets.Skip(i + 1).All(b => a.Left - b.Right >= 2 || b.Left - a.Right >= 2 ||
                  a.Bottom - b.Top >= 2 || b.Bottom - a.Top >= 2)).All(fits => fits),
            "Windows controls and live readouts fit inside the menu without overlapping.");
    }
}
