using NOVR.Rendering;
using UnityEngine;

namespace NOVR.VrUi;

internal sealed partial class WristMenu
{
    private GameObject BuildFixedCenterPage()
    {
        var page = Page("FOVEATED RENDERING");
        var parent = page.transform;
        var settings = ModConfiguration.Instance.FixedFoveation;
        bool windows = FixedFoveationRuntime.WindowsRenderer;
        Section(parent, windows ? "World detail · NVIDIA Direct3D 11" : "World detail · Vulkan", 214);
        var strength = Setting(parent, "Strength", 159, 0, (int)FixedFoveationLevel.Maximum,
            () => (int)settings.RequestedLevel, value =>
            {
                if (windows) FixedFoveationRuntime.SetLevel((int)value);
                else settings.SetLevel((int)value);
            }, value => FixedFoveationPolicy.Normalize((int)value).ToString(), 1);
        var size = Setting(parent, "Clear center size", 89, FixedFoveationSettings.MinCenterScale, FixedFoveationSettings.MaxCenterScale,
            () => settings.RequestedCenterScale, settings.SetCenterScale, Percent, .05f);
        if (windows)
        {
            var eyes = ViewMenuControls.Checkbox(parent, _font!, "Eye tracking", new Vector2(-160, 26), 300,
                () => settings.UseEyeTracking.Value && settings.RequestedLevel != FixedFoveationLevel.Off,
                FixedFoveationRuntime.FollowEyes);
            var measure = ViewMenuControls.Checkbox(parent, _font!, "Measure GPU cost", new Vector2(160, 26), 300,
                () => settings.MeasureGpuCost.Value, FixedFoveationRuntime.SetDiagnostics);
            _settingRefresh.Add((page, () =>
            {
                FixedFoveationRuntime.RequestProbe();
                var available = FixedFoveationRuntime.IsAvailable;
                strength.Slider.interactable = available || settings.RequestedLevel != FixedFoveationLevel.Off;
                size.Slider.interactable = available;
                eyes.Toggle.interactable = available || settings.UseEyeTracking.Value;
                measure.Toggle.interactable = available || settings.MeasureGpuCost.Value;
                eyes.Refresh();
                measure.Refresh();
            }));
            ActionButton(parent, "Turn off", 0, -28, () =>
            {
                FixedFoveationRuntime.SetLevel(0);
                FixedFoveationRuntime.SetEyeTracking(false);
            });
            var clouds = ViewMenuControls.Checkbox(parent, _font!, "Clouds · solo", new Vector2(160, -28), 300,
                () => settings.GazeClouds.Value, value => settings.GazeClouds.Value = value);
            _settingRefresh.Add((page, () =>
            {
                clouds.Toggle.interactable = settings.GazeClouds.Value ||
                    (FixedFoveationRuntime.IsAvailable && settings.UseEyeTracking.Value &&
                        settings.RequestedLevel != FixedFoveationLevel.Off);
                clouds.Refresh();
            }));
            var tracking = ViewMenuControls.Text(parent, _font!, "", new Vector2(0, -80), new Vector2(608, 34), 19);
            tracking.color = ViewMenuControls.Mint;
            _liveLabels.Add((tracking, () => FixedFoveationRuntime.TrackingLine));
            var readout = ViewMenuControls.Text(parent, _font!, "", new Vector2(0, -168), new Vector2(608, 138), 17);
            _liveLabels.Add((readout, () => FixedFoveationRuntime.Status));
        }
        else
        {
            ActionButton(parent, "Turn off", 0, 26, () => settings.SetLevel((int)FixedFoveationLevel.Off));
            ActionButton(parent, "Reset size to 100%", 1, 26, () => settings.SetCenterScale(FixedFoveationSettings.DefaultCenterScale));
            Note(parent, "Higher strength reduces edge detail. Increase the\n" +
                         "center size to keep more detail when looking to\n" +
                         "the side. Fixed shading stays centered.", -46, 76);
            Section(parent, "Runtime status", -108);
            var status = ViewMenuControls.Text(parent, _font!, "", new Vector2(0, -182), new Vector2(608, 108), 18);
            _liveLabels.Add((status, () => LinuxGazeShading.FixedStatus));
        }
        return page;
    }
}
