using System;
using NOVR.MotionControls;
using NOVR.Rendering;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi;

internal sealed partial class WristMenu
{
    private GameObject? _foveationPage, _targetCameraPage;

    private GameObject BuildHomePage()
    {
        _homePage = Page("QUICK VIEW");
        var parent = _homePage.transform;
        var config = ModConfiguration.Instance;
        var motion = config.MotionControls;
        Shortcut(parent, "Recenter view", WristMenuNavigation.Recenter, () =>
        {
            NOVRHeadsetData.CalibrateTranslation();
            NOVRHeadsetData.CalibrateRotation();
            Close();
        }, ViewMenuIcon.Symbol.Recenter, true);
        var edit = Shortcut(parent, "Edit layout", WristMenuNavigation.EditLayout,
            StartOrResumeLayout, ViewMenuIcon.Symbol.Layout, false);
        _cockpitButtons.Add(edit.transform.parent.GetComponent<Button>());
        _liveLabels.Add((edit, () => CockpitHudWidgets.Editing ? "Resume edit" : "Edit layout"));
        Section(parent, "In flight", 98);
        Setting(parent, "Motion controls", motion.Enabled, 0, 51);
        Setting(parent, "Follow View hand", motion.ViewMenuFollowsHand, 1, 51);
        Setting(parent, "Show gloves", motion.RiggedGloves, 0, -2);
        Setting(parent, "Show sleeves", motion.PilotArms, 1, -2);
        Setting(parent, "Instrument brightness", config.InstrumentBrightness, -73, Percent, .01f);
        Section(parent, "Shortcuts", -137);
        var panels = ActionButton(parent, "Cockpit panels  ›", 0, -193, OpenWidgetAppearance);
        _cockpitButtons.Add(panels.transform.parent.GetComponent<Button>());
        ActionButton(parent, "Bindings  ›", 1, -193, () => ShowPage(_bindingsPage!));
        return _homePage;
    }

    private void BuildGuidePage()
    {
        _helpPage = Page("GUIDE");
        var parent = _helpPage.transform;
        _bindingHelp = Label(_helpPage.transform, "", new Vector2(-132, 12), new Vector2(248, 390), 18);
        _throttleHelp = Label(_helpPage.transform, "", new Vector2(132, 12), new Vector2(248, 390), 18);
        _helpFooter = Label(_helpPage.transform, "", new Vector2(0, -217), new Vector2(510, 77), 16);
    }

    private void BuildPerformancePage()
    {
        _performancePage = Page("VR PERFORMANCE");
        var parent = _performancePage.transform;
        var performanceInfo = Label(parent, "", new Vector2(0, 62), new Vector2(600, 316), 18);
        _liveLabels.Add((performanceInfo, () => PcVrCapabilities.Report));
        _graphicsPage = BuildGameGraphicsPage();
        _imagePage = BuildImageQualityPage();
#if NOVR_UNITY6
        _foveationPage = BuildFixedCenterPage();
        ActionButton(parent, "Foveated rendering  ›", 0, -121, () => ShowPage(_foveationPage));
#else
        _foveationPage = BuildFixedFoveationPage();
        ActionButton(parent, "Foveated rendering  ›", 0, -211, () => ShowPage(_foveationPage));
        Setting(parent, "Share eye shadows", () => Rendering.SharedEyeShadows.Enabled,
            Rendering.SharedEyeShadows.SetEnabled, 0, -121);
#endif
        Setting(parent, "Half-rate screens", () => Rendering.CockpitScreenCadence.Enabled,
            Rendering.CockpitScreenCadence.SetEnabled, 1, -121);
        _targetCameraPage = BuildTargetCameraPage();
        ActionButton(parent, "Target camera  ›", 0, -166, () => ShowPage(_targetCameraPage));
    }

    private GameObject BuildTargetCameraPage()
    {
        var page = Page("TARGET CAMERA");
        var parent = page.transform;
        var config = ModConfiguration.Instance;
        Section(parent, "Targeting and landing screen", 214);
        Setting(parent, "Target camera", config.TargetCamera, 0, 168);
        Setting(parent, "Half-rate screens", () => Rendering.CockpitScreenCadence.Enabled,
            Rendering.CockpitScreenCadence.SetEnabled, 1, 168);
        Setting(parent, "Resolution", config.TargetCameraResolution, 94, Percent, .05f);
        Choice(parent, "Update rate", new[] { "1/2 of frames", "1/3 of frames", "1/4 of frames" },
            () => Rendering.CockpitScreenCadence.TargetInterval - 2, value => config.TargetCameraInterval.Value = value + 2, 17);
        var status = ViewMenuControls.Text(parent, _font!, "", new Vector2(0, -62), new Vector2(608, 52), 18);
        status.color = ViewMenuControls.Mint;
        _liveLabels.Add((status, () =>
            !config.TargetCamera.Value ? "Off. The target and landing screens stay blank in VR." :
            !config.LightTargetCamera.Value ? "Resolution has no effect: Light Target Camera is off in the settings file." :
            !Rendering.CockpitScreenCadence.Enabled ? "Half-rate screens is off, so the camera draws every frame." : ""));
        Note(parent, "The camera only runs while a target is selected or the\nlanding view is up. Turning it off also hides the text on\nits screen. Selecting and locking targets still works.", -140, 84);
        return page;
    }

    private void BuildFeedbackPage()
    {
        _feedbackPage = Page("SOUND & HAPTICS");
        var parent = _feedbackPage.transform;
        var motion = ModConfiguration.Instance.MotionControls;
        Section(parent, "Interaction feedback", 214);
        Setting(parent, "Sound volume", motion.InteractionVolume, 159, Percent, .01f);
        Setting(parent, "Haptic strength", motion.HapticStrength, 89, Percent, .01f);
        Section(parent, "Try a sample", 17);
        AddFeedbackPreview(parent, "Touch", 0, 3, InteractionCue.Touch);
        AddFeedbackPreview(parent, "Grab", 1, 3, InteractionCue.Grab);
        AddFeedbackPreview(parent, "Switch", 0, 4, InteractionCue.Switch);
        AddFeedbackPreview(parent, "MIL detent", 1, 4, InteractionCue.Detent);
        Note(parent, "Point and press the trigger for a sample in that hand.\nSamples never operate aircraft controls.\nZero disables sound or haptics independently.", -159, 100);
    }
}
