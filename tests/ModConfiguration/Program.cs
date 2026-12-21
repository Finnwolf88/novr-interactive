using System.Reflection;
using BepInEx.Configuration;
using NOVR;
using NOVR.Rendering;

var checks = 0;
void Check(bool condition, string label)
{
    checks++;
    if (!condition)
        throw new InvalidOperationException(label);
}
void Throws<T>(Action action, string label) where T : Exception
{
    try
    {
        action();
    }
    catch (T) { Check(true, label); return; }
    throw new InvalidOperationException(label);
}

Check(ModConfiguration.Current == null, "Startup exposes no configuration before binding.");
Throws<InvalidOperationException>(() => _ = ModConfiguration.Instance, "Required access before initialization fails clearly.");
Throws<ArgumentNullException>(() => _ = new ModConfiguration(null!), "A missing ConfigFile is rejected.");
Check(ModConfiguration.Current == null, "Invalid construction cannot publish settings.");

var firstFailure = new ConfigFile { BeforeBind = _ => throw new IOException("Unreadable configuration") };
Throws<IOException>(() => _ = new ModConfiguration(firstFailure), "A binding failure propagates.");
Check(ModConfiguration.Current == null, "First binding failure leaves no partially populated singleton.");

var firstFile = new ConfigFile();
firstFile.BeforeBind = _ => Check(ModConfiguration.Current == null, "Reentrant binding callback cannot observe unfinished settings.");
var first = new ModConfiguration(firstFile);
Check(ReferenceEquals(first, ModConfiguration.Instance), "Completed settings become current.");
Check(ReferenceEquals(firstFile, first.Config), "The caller's ConfigFile is retained.");
foreach (var field in typeof(ModConfiguration).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
    Check(field.GetValue(first) != null, $"Published settings include {field.Name}.");
Check(first.NativeMenuScale.Value == 1.25f && first.FlightHudScale.Value == .38f,
    "Lifecycle changes preserve existing menu and HUD defaults.");
Check(!first.VrGameAntialiasing.Value && !first.FixedFoveation.FullRateFoliage.Value,
    "Costly game SMAA and full-rate foliage are opt-in.");
Check(first.FixedFoveation.RequestedLevel == FixedFoveationLevel.Off,
    "New configurations leave experimental fixed foveated rendering off.");
var centerRange = firstFile.Descriptions[("VR Performance", "Fixed Foveation Center Scale")].AcceptableValues as AcceptableValueRange<float>;
Check(first.FixedFoveation.RequestedCenterScale == 1f && centerRange is { Minimum: .6f, Maximum: 1.4f },
    "Fixed foveation starts at the preset's native size and declares the menu's 60–140% range.");
Check(!first.FixedFoveation.UseEyeTracking.Value,
    "Optional eye-tracked foveation is disabled for new configurations.");

Check(first.ImageQuality.DitherGradients.Value && first.ImageQuality.RemoveRestingVignette.Value &&
      first.ImageQuality.FilterCockpitScreens.Value && first.ImageQuality.SmoothCockpitMap.Value,
    "The four low-cost image options are on for new configurations.");
Check(firstFile.BoundKeys.Count(key => key is "Dither Gradients" or "Remove Resting Vignette" or "Filter Cockpit Screens" or "Smooth Cockpit Map") == 4,
    "Each image option is its own setting.");
Check(first.HalfRateCockpitScreens.Value, "New configurations alternate tactical and target screen updates by default.");
Check(first.OneEyeNightVisionHelicopters.Value, "Helicopters show night vision to one eye by default.");
Check(!first.OneEyeNightVisionPlanes.Value, "Planes keep night vision in both eyes unless the pilot opts in.");
Check(first.NightVisionEye.Value == NOVR.Rendering.NightVisionEye.Right, "One-eye night vision uses the right eye by default, like an attack helicopter helmet.");
Check(!first.ShareEyeShadows.Value && !first.HideDistantCloudsInVr.Value,
    "New settings preserve native shadows and weather.");
Check(firstFile.BoundKeys.Count(key => key is "Share Shadows Between Eyes" or "Half-Rate Cockpit Screens (0.35)") == 2,
    "The preview binds an independent cadence preference and keeps the shadow preference.");
Check(first.SeatClearanceEnabled.Value, "Head clearance is enabled by default for new settings.");
Check(!first.SeatedSetupComplete.Value, "A new pilot gets the seated setup hint.");
Check(first.MotionControls.Enabled.Value, "Motion controls are enabled by default for new settings.");
Check(first.MotionControls.StickAngle.Value == 15f && first.MotionControls.Deadzone.Value == .06f,
    "New sticks use the shorter physical stop and a 0.9 degree center zone.");
Check(first.MotionControls.StickTranslationAssist.Value, "Hand movement assists pitch and roll by default.");
Check(first.SeatClearanceRadius.Value == .25f, "Head clearance starts at a 25 cm radius.");
var clearanceRange = firstFile.Descriptions[("Comfort", "Head Clearance Radius")].AcceptableValues as AcceptableValueRange<float>;
Check(clearanceRange is { Minimum: .05f, Maximum: .40f }, "The config declares the same 5–40 cm bounds used by the menu.");

// Failure late in startup is especially dangerous: earlier binds have already succeeded.
foreach (var failAt in new[] { 2, firstFile.BindCount / 2, firstFile.BindCount })
{
    var failingFile = new ConfigFile();
    failingFile.BeforeBind = count =>
    {
        Check(ReferenceEquals(first, ModConfiguration.Current), "A replacement remains private throughout construction.");
        if (count == failAt)
            throw new IOException("Configuration bind failed");
    };
    Throws<IOException>(() => _ = new ModConfiguration(failingFile), $"Failure on binding {failAt} propagates.");
    Check(ReferenceEquals(first, ModConfiguration.Instance), "A failed replacement retains the last complete settings.");
}

var nextFile = new ConfigFile();
nextFile.Seed("Comfort", "Seated Setup Complete", true);
nextFile.Seed("Comfort", "Head Clearance", false);
nextFile.Seed("Comfort", "Head Clearance Radius", .16f);
nextFile.Seed("VR Performance", "Fixed Foveated Rendering", FixedFoveationLevel.Balanced);
nextFile.Seed("VR Performance", "Fixed Foveation Center Scale", 1.24f);
nextFile.Seed("VR Performance", "Eye Tracked Foveation", true);
nextFile.Seed("VR Performance", "Half-Rate Cockpit Screens (0.35)", false);
nextFile.Seed("VR Performance", "Half-Rate Cockpit Screens Default Applied (0.35)", true);
nextFile.Seed("VR Image", "Remove Resting Vignette", false);
nextFile.Seed("VR Image", "Smooth Cockpit Map", false);
nextFile.BeforeBind = _ => Check(ReferenceEquals(first, ModConfiguration.Current), "Successful replacement publishes only after its last bind.");
var next = new ModConfiguration(nextFile);
Check(next.SeatedSetupComplete.Value, "A completed seated setup stays acknowledged.");
Check(ReferenceEquals(next, ModConfiguration.Instance), "A successful replacement becomes current.");
Check(!next.SeatClearanceEnabled.Value && next.SeatClearanceRadius.Value == .16f,
    "Saved head-clearance opt-out and custom radius survive configuration initialization.");
Check(!next.ImageQuality.RemoveRestingVignette.Value && !next.ImageQuality.SmoothCockpitMap.Value &&
      next.ImageQuality.DitherGradients.Value && next.ImageQuality.FilterCockpitScreens.Value,
    "Image options a player switched off stay off; the others keep their defaults.");
Check(!next.HalfRateCockpitScreens.Value && first.HalfRateCockpitScreens.Value,
    "A full-rate preference saved after the upgrade survives binding without changing the previous configuration.");
Check(next.FixedFoveation.RequestedLevel == FixedFoveationLevel.Balanced,
    "An explicit saved fixed-foveation preference survives configuration initialization.");
Check(next.FixedFoveation.RequestedCenterScale == 1.24f && first.FixedFoveation.RequestedCenterScale == 1f,
    "A saved center size survives full configuration binding without rounding or changing the previous profile.");
Check(next.FixedFoveation.UseEyeTracking.Value && !first.FixedFoveation.UseEyeTracking.Value,
    "Saved eye tracking survives binding without changing the previous configuration object.");
Check(ReferenceEquals(firstFile, first.Config), "Replacing current settings does not mutate the previous object.");
Check(firstFile.BindCount == nextFile.BindCount, "Every settings binding is still performed.");
var profile = new ConfigFile();
profile.Seed("Motion Controls", "Stick Angle", 31.5f);
profile.Seed("Motion Controls", "Stick Deadzone", .2f);
profile.Seed("Motion Controls", "Stick Yaw Angle", 30f);
profile.Seed("Motion Controls", "Stick Yaw Deadzone", .25f);
profile.Seed("Motion Controls", "Pilot Sleeves", true);
var migrated = new ModConfiguration(profile).MotionControls;
Check(!first.MotionControls.PilotArms.Value && !migrated.PilotArms.Value && migrated.RiggedGloves.Value,
    "Default and migrated pilots get independent gloves with no IK sleeves.");
migrated.PilotArms.Value = true;
Check(migrated.StickAngle.Value == 15 && migrated.Deadzone.Value == .06f &&
      migrated.YawAngle.Value == 30 && migrated.YawDeadzone.Value == .25f,
    "Long-throw profiles get shorter pitch and roll travel without affecting twist.");
migrated.StickAngle.Value = 19f;
migrated.Deadzone.Value = .1f;
var reloaded = new ModConfiguration(profile).MotionControls;
Check(reloaded.PilotArms.Value, "Explicit sleeve opt-in survives a restart.");
Check(reloaded.StickAngle.Value == 19 && reloaded.Deadzone.Value == .1f,
    "Customizing the travel after migration survives reloading.");
var tunedProfile = new ConfigFile();
tunedProfile.Seed("Motion Controls", "Wrist Tilt Limit", 18.5f);
tunedProfile.Seed("Motion Controls", "Wrist Tilt Deadzone", .10f);
tunedProfile.Seed("Motion Controls", "Stick Response", 1.75f);
var tuned = new ModConfiguration(tunedProfile).MotionControls;
Check(tuned.StickTranslationAssist.Value && tuned.StickAngle.Value == 18.5f && tuned.Deadzone.Value == .1f,
    "Adding hand movement leaves the pilot's tilt range and deadzone intact.");
Check(tuned.RollCenterSensitivity.Value == .82f && tuned.ResponseExponent.Value == 1.75f,
    "Softer roll preserves the configured response curve.");
tuned.RollCenterSensitivity.Value = 1f;
tuned.StickTranslationAssist.Value = false;
var wristOnly = new ModConfiguration(tunedProfile).MotionControls;
Check(!wristOnly.StickTranslationAssist.Value && wristOnly.StickAngle.Value == 18.5f && wristOnly.Deadzone.Value == .1f,
    "A saved wrist-only preference survives a restart.");
Check(wristOnly.RollCenterSensitivity.Value == 1f && wristOnly.ResponseExponent.Value == 1.75f,
    "A pilot can keep the original roll response without changing pitch.");
wristOnly.ResetResponse();
Check(wristOnly.StickTranslationAssist.Value && wristOnly.StickAngle.Value == 15f && wristOnly.Deadzone.Value == .06f &&
      wristOnly.YawAngle.Value == 30f && wristOnly.YawDeadzone.Value == .15f &&
      wristOnly.ResponseExponent.Value == 1.5f && wristOnly.RollCenterSensitivity.Value == .82f && wristOnly.ThrottleTravel.Value == .12f,
    "Reset response restores hand assist and the existing response defaults.");
var shortThrow = new ConfigFile();
shortThrow.Seed("Motion Controls", "Stick Angle", 11f);
shortThrow.Seed("Motion Controls", "Stick Deadzone", .08f);
var kept = new ModConfiguration(shortThrow).MotionControls;
Check(kept.StickAngle.Value == 11f && kept.Deadzone.Value == .08f,
    "A legacy short-throw pilot keeps the existing fit.");
foreach (var savedRadius in new[] { .05f, .12f, .25f, .40f })
{
    var savedFile = new ConfigFile();
    savedFile.Seed("Comfort", "Head Clearance Radius", savedRadius);
    var saved = new ModConfiguration(savedFile);
    Check(saved.SeatClearanceRadius.Value == savedRadius, "Existing radius choices, including the former 12 cm default, remain unchanged.");
}
foreach (var strength in Enum.GetValues<FixedFoveationLevel>())
    foreach (var eyeTracking in new[] { false, true })
    {
        var savedFile = new ConfigFile();
        savedFile.Seed("VR Performance", "Fixed Foveated Rendering", strength);
        savedFile.Seed("VR Performance", "Eye Tracked Foveation", eyeTracking);
        savedFile.Seed("Comfort", "Head Clearance Radius", .18f);
        var saved = new ModConfiguration(savedFile);
        Check(saved.FixedFoveation.RequestedLevel == strength && saved.FixedFoveation.UseEyeTracking.Value == eyeTracking,
            "Every strength, including Extreme/Maximum, retains independent fixed/eye-tracking preference through full configuration binding.");
        Check(saved.SeatClearanceRadius.Value == .18f && saved.NativeMenuScale.Value == first.NativeMenuScale.Value,
            "Adding stronger rendering modes does not migrate unrelated comfort or interface preferences.");
        Check(savedFile.BoundKeys.Count(key => key == "Fixed Foveated Rendering") == 1,
            "The original strength key remains the only persisted strength control.");
    }
foreach (var savedPreference in new[] { false, true })
{
    var oldFile = new ConfigFile();
    oldFile.Seed("VR Performance", "Share Shadows Between Eyes", savedPreference);
    oldFile.Seed("VR Performance", "Half-Rate Cockpit Screens", savedPreference);
    oldFile.Seed("VR View", "Hide Distant Cloud Banks", savedPreference);
    var old = new ModConfiguration(oldFile);
    Check(old.ShareEyeShadows.Value == savedPreference && old.HideDistantCloudsInVr.Value == savedPreference,
        "Legacy opt-in and opt-out values are preserved without a default-on migration.");
    Check(old.HalfRateCockpitScreens.Value, "A 0.34 key alone leaves the new 0.35 default in effect.");
    Check(oldFile.BindCount == firstFile.BindCount, "The configuration binds a consistent set of keys.");

    var upgradeFile = new ConfigFile();
    upgradeFile.Seed("VR Performance", "Half-Rate Cockpit Screens (0.35)", savedPreference);
    var upgraded = new ModConfiguration(upgradeFile);
    Check(upgraded.HalfRateCockpitScreens.Value, "Both saved 0.5.0.11 values start the upgrade at half rate.");
    Check(upgradeFile.Bind("VR Performance", "Half-Rate Cockpit Screens Default Applied (0.35)", false, "").Value,
        "The upgrade is recorded even when half rate was already enabled.");
    upgraded.HalfRateCockpitScreens.Value = false;
    Check(!new ModConfiguration(upgradeFile).HalfRateCockpitScreens.Value,
        "Switching back to full rate after the upgrade survives a restart.");
}

var freshFile = new ConfigFile();
var fresh = new ModConfiguration(freshFile);
fresh.HalfRateCockpitScreens.Value = false;
Check(!new ModConfiguration(freshFile).HalfRateCockpitScreens.Value,
    "A new pilot can switch to full rate on the first launch and keep it on the next launch.");

MotionControlMigrationChecks.Run(Check);
Console.WriteLine($"PASS {checks} configuration lifecycle checks (production ModConfiguration, configuration boundary doubles).");
