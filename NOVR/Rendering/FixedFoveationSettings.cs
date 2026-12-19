using BepInEx.Configuration;

namespace NOVR.Rendering;

internal sealed class FixedFoveationSettings
{
    internal const float MinCenterScale = .6f, DefaultCenterScale = 1f, MaxCenterScale = 1.4f;
    internal readonly ConfigEntry<FixedFoveationLevel> Level;
    internal readonly ConfigEntry<float> CenterScale;
    internal readonly ConfigEntry<bool> MeasureGpuCost;
    internal readonly ConfigEntry<bool> UseEyeTracking;
    internal readonly ConfigEntry<bool> FullRateFoliage;
    internal readonly ConfigEntry<bool> GazeClouds;

    internal FixedFoveationSettings(ConfigFile config)
    {
        Level = config.Bind("VR Performance", "Fixed Foveated Rendering", FixedFoveationLevel.Off,
            "Strength for fixed and eye-tracked foveation in VR. Stronger presets reduce detail farther into the view. Unsupported renderers stay inactive. Check Display > Performance > Foveated rendering for live status.");
        CenterScale = config.Bind("VR Performance", "Fixed Foveation Center Scale", DefaultCenterScale,
            new ConfigDescription("Size of the full-detail center relative to the selected preset. 1 uses the preset size. Higher values keep more detail. Adjusting this alone never enables foveation.",
                new AcceptableValueRange<float>(MinCenterScale, MaxCenterScale)));
        MeasureGpuCost = config.Bind("VR Performance", "Measure Foveation GPU Cost", false,
            "Optional asynchronous GPU timing and pixel-shader counters for comparing Off, fixed and eye-tracked modes. Measures the world opaque pass. Disable after testing.");
        UseEyeTracking = config.Bind("VR Performance", "Eye Tracked Foveation", false,
            "Move the protected shading region with valid OpenXR eye gaze on supported Windows/NVIDIA/D3D11 systems. Falls back to the fixed centre if gaze is unavailable, untracked or stale. Extreme/Maximum also use Strong's larger protected region during fallback. Does not change targeting or SteamVR settings. Requires a headset/runtime exposing eye gaze, such as Steam Frame.");
        GazeClouds = config.Bind("VR Performance", "Eye Tracked Clouds", false,
            "Single-player experiment. Shade the periphery of the volumetric cloud raymarch at up to 2x2 when gaze is tracked. No change to weather, depth or cloud composition.");
        // Renamed from "Full-Rate Foliage" (on by default in a 0.4.8.33 test
        // build) so a saved true value from that build cannot keep it on.
        FullRateFoliage = config.Bind("VR Performance", "Full-Rate Foliage (Costly)", false,
            "Legacy setting retained for older builds. On 0.35, foliage uses the world shading rate.");
    }

    // Invalid persisted enum values must never opt a user into the experiment.
    internal FixedFoveationLevel RequestedLevel => FixedFoveationPolicy.Normalize((int)Level.Value);
    internal void SetLevel(int level) => Level.Value = FixedFoveationPolicy.Normalize(level);

    internal float RequestedCenterScale => NormalizeCenterScale(CenterScale.Value);
    internal void SetCenterScale(float value) => CenterScale.Value = NormalizeCenterScale(value);
    private static float NormalizeCenterScale(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? DefaultCenterScale :
        value < MinCenterScale ? MinCenterScale : value > MaxCenterScale ? MaxCenterScale : value;
}
