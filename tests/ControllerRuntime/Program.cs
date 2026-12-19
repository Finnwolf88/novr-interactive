using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using Valve.OpenXR.Utils;

var assertions = 0;
void yes(bool value) { assertions++; if (!value) throw new Exception("Controller runtime assertion " + assertions); }
void near(float a, float b) => yes(Math.Abs(a - b) < .0001f);
TrackingAvailabilityChecks.Run(yes);
LinuxTrackingChecks.Run(yes);
DeviceState tracking() => new DeviceState().Set(CommonUsages.isTracked, true)
    .Set(CommonUsages.trackingState, InputTrackingState.Position | InputTrackingState.Rotation)
    .Set(CommonUsages.devicePosition, new Vector3(.2f, 1.1f, -.3f)).Set(CommonUsages.deviceRotation, Quaternion.identity);
void install(bool left, XRController controller, DeviceState state)
{
    if (left)
        XRController.leftHand = controller;
    else
        XRController.rightHand = controller;
    InputDevices.Devices[left ? XRNode.LeftHand : XRNode.RightHand] = new InputDevice(state);
    Time.frameCount++;
}
void button(XRController controller, string name, bool pressed = true) => controller.Controls[name] = new ButtonControl { Value = pressed ? 1 : 0 };
InputDevices.Devices[XRNode.Head] = new InputDevice(tracking());

// Real source sampling, with only runtime I/O replaced. Names match the bundled
// OpenXR action maps, including generated layouts derived from their classes.
foreach (var controller in new XRController[] { new DerivedTouch(), new MetaQuestTouchPlusControllerProfile.QuestTouchPlusController(),
             new MetaQuestTouchProControllerProfile.QuestProTouchController() })
    foreach (var left in new[] { true, false })
    {
        foreach (var name in new[] { "primaryButton", "secondaryButton", "thumbstickClicked", "menu", "primaryTouched", "secondaryTouched", "triggerTouched" })
            button(controller, name);
        controller.Controls["grip"] = new AxisControl { Value = .72f };
        controller.Controls["trigger"] = new AxisControl { Value = .43f };
        controller.Controls["thumbstick"] = new Vector2Control { Value = new Vector2(.2f, -.6f) };
        install(left, controller, tracking());
        var sample = TrackedControllers.Read(left);
        yes(sample.Valid && sample.Profile == ControllerHardwareProfile.Touch && !sample.NativeFrame);
        yes(TrackedControllers.Profile(left) == ControllerHardwareProfile.Touch && !TrackedControllers.NativeFrame(left));
        // Each Meta layout picks its own SteamVR model; a plain Touch layout is shown as Quest 2.
        yes(TrackedControllers.ModelFamily(left) == (controller is MetaQuestTouchPlusControllerProfile.QuestTouchPlusController
            ? NOVR.VrUi.Controllers.ControllerModelFamily.QuestPlus
            : controller is MetaQuestTouchProControllerProfile.QuestProTouchController
                ? NOVR.VrUi.Controllers.ControllerModelFamily.QuestPro
                : NOVR.VrUi.Controllers.ControllerModelFamily.Quest2));
        yes(sample.Primary && sample.Secondary && sample.StickClick && sample.HasAxis);
        yes(sample.Menu == left && !sample.Shoulder && !sample.Top && !sample.Outside);
        near(sample.Grip, .72f);
        near(sample.Trigger, .43f);
        near(sample.Axis.y, -.6f);
        yes(sample.PrimaryTouched && sample.SecondaryTouched && !sample.TopTouched && !sample.OutsideTouched && sample.TriggerTouched && sample.HasThumbTouch && sample.HasTriggerTouch);
    }

var touch = new DerivedTouch();
foreach (var name in new[] { "primaryButton", "secondaryButton", "thumbstickClicked", "menu", "gripPressed", "triggerPressed" }) button(touch, name);
touch.Controls["grip"] = new AxisControl { Value = .9f };
touch.Controls["trigger"] = new AxisControl { Value = .9f };
var common = tracking().Set(CommonUsages.grip, .27f).Set(CommonUsages.trigger, .36f)
    .Set(CommonUsages.gripButton, false).Set(CommonUsages.primaryButton, false).Set(CommonUsages.secondaryButton, false)
    .Set(CommonUsages.primary2DAxisClick, false).Set(CommonUsages.menuButton, false);
install(true, touch, common);
var legacy = TrackedControllers.Read(true);
yes(!legacy.Primary && !legacy.Secondary && !legacy.StickClick && !legacy.Menu);
yes((legacy.UnavailableButtons & (1 << (int)ControllerButton.Secondary)) == 0);
near(legacy.Grip, .27f);
near(legacy.Trigger, .36f);
// A coherent sample stays unchanged within a frame, then sees the next input.
common.Set(CommonUsages.trigger, .81f);
near(TrackedControllers.Read(true).Trigger, .36f);
Time.frameCount++;
near(TrackedControllers.Read(true).Trigger, .81f);

touch.Controls.Clear();
button(touch, "primaryTouched");
button(touch, "thumbstickTouched");
install(true, touch, tracking());
var presence = TrackedControllers.Read(true);
yes(presence.PrimaryTouched && presence.ThumbstickTouched && !presence.Primary && !presence.StickClick);
yes((presence.UnavailableButtons & (1 << (int)ControllerButton.Secondary)) != 0);
yes((presence.UnavailableButtons & (1 << (int)ControllerButton.Trigger)) != 0);
yes(TrackedControllers.UnavailableButtons(true) == presence.UnavailableButtons);
near(presence.Grip, 0);
near(presence.Trigger, 0);
button(touch, "gripPressed");
button(touch, "triggerPressed");
Time.frameCount++;
var clicks = TrackedControllers.Read(true);
yes((clicks.UnavailableButtons & (1 << (int)ControllerButton.Trigger)) == 0);
yes(TrackedControllers.UnavailableButtons(true) == clicks.UnavailableButtons);
near(clicks.Grip, 1);
near(clicks.Trigger, 1);

var frame = new DerivedFrame();
foreach (var name in new[] { "faceButtonBottom", "faceButtonInside", "faceButtonTop", "faceButtonOutside", "shoulder", "menu", "thumbstickClicked", "gripPressed", "faceButtonBottomTouched", "faceButtonInsideTouched", "faceButtonTopTouched", "faceButtonOutsideTouched" }) button(frame, name);
var frameState = tracking().Set(CommonUsages.primaryButton, false).Set(CommonUsages.secondaryButton, false)
    .Set(CommonUsages.primary2DAxisClick, false).Set(CommonUsages.menuButton, false).Set(CommonUsages.grip, .1f).Set(CommonUsages.gripButton, false);
install(false, frame, frameState);
var frameSample = TrackedControllers.Read(false);
yes(frameSample.NativeFrame && frameSample.Profile == ControllerHardwareProfile.SteamFrame);
yes(TrackedControllers.ModelFamily(true) == NOVR.VrUi.Controllers.ControllerModelFamily.SteamFrame ||
    TrackedControllers.ModelFamily(false) == NOVR.VrUi.Controllers.ControllerModelFamily.SteamFrame);
yes(frameSample.Primary && frameSample.Secondary && frameSample.Top && frameSample.Outside && frameSample.Shoulder && frameSample.Menu && frameSample.StickClick);
near(frameSample.Grip, 1);
yes(frameSample.PrimaryTouched && frameSample.SecondaryTouched && frameSample.TopTouched && frameSample.OutsideTouched && frameSample.ButtonTouched);

// Aim validity is explicit so free gloves can use a stable hardware fallback.
yes(!frameSample.HasAimPose);
var pointer = new UnityEngine.XR.OpenXR.Input.PoseControl();
pointer.isTracked.Value = 1;
pointer.trackingState.Value = 3;
pointer.position.Value = new Vector3(.21f, 1.12f, -.25f);
pointer.rotation.Value = new Quaternion(.3f, 0, 0, .9539392f);
frame.Controls["pointer"] = pointer;
Time.frameCount++;
var aimedFrame = TrackedControllers.Read(false);
yes(aimedFrame.HasAimPose && aimedFrame.Valid);
near(aimedFrame.AimRotation.x, .3f);
pointer.isTracked.Value = 0;
Time.frameCount++;
yes(!TrackedControllers.Read(false).HasAimPose);
pointer.isTracked.Value = 1;
pointer.rotation.Value = new Quaternion(float.NaN, 0, 0, 1);
Time.frameCount++;
yes(!TrackedControllers.Read(false).HasAimPose && TrackedControllers.Read(false).Valid);

touch.Controls.Clear();
var invalid = tracking().Set(CommonUsages.trigger, float.NaN);
install(true, touch, invalid);
yes(!TrackedControllers.Read(true).Valid);
touch.Controls["trigger"] = new AxisControl { Value = .25f };
Time.frameCount++;
yes(TrackedControllers.Read(true).Valid);
near(TrackedControllers.Read(true).Trigger, .25f);
OpenXRUtility.IsSessionFocused = false;
Time.frameCount++;
yes(!TrackedControllers.Read(true).Valid);
OpenXRUtility.IsSessionFocused = true;
XRSettings.enabled = false;
Time.frameCount++;
yes(!TrackedControllers.Read(true).Valid);
XRSettings.enabled = true;
invalid.Set(CommonUsages.trackingState, InputTrackingState.Rotation);
Time.frameCount++;
yes(!TrackedControllers.Read(true).Valid);
XRController.leftHand = new XRController();
yes(TrackedControllers.Profile(true) == ControllerHardwareProfile.Other);
yes(TrackedControllers.ModelFamily(true) == NOVR.VrUi.Controllers.ControllerModelFamily.None);
XRController.leftHand = null;
yes(TrackedControllers.Profile(true) == ControllerHardwareProfile.Unknown);

var settings = new OpenXRSettings();
UnityEngine.InputSystem.InputSystem.RegisteredLayouts.Clear();
settings.EnableNovrControllerProfiles();
var existingGaze = settings.features.Single(f => f is EyeGazeInteraction);
yes(existingGaze.enabled && !existingGaze.required && existingGaze.openxrExtensionStrings == EyeGazeInteraction.extensionString);
var existingFrame = settings.features.Single(f => f is SteamFrameControllerProfile);
settings.EnableNovrControllerProfiles();
yes(settings.features.Count(f => f is SteamFrameControllerProfile) == 1 && settings.features.Contains(existingFrame));
yes(settings.features.Count(f => f is OculusTouchControllerProfile) == 1);
yes(settings.features.Single(f => f is MetaQuestTouchPlusControllerProfile).openxrExtensionStrings == "XR_META_touch_controller_plus");
yes(settings.features.Single(f => f is MetaQuestTouchProControllerProfile).openxrExtensionStrings == "XR_FB_touch_controller_pro");
yes(settings.features.Single(f => f is HPReverbG2ControllerProfile).openxrExtensionStrings == "XR_EXT_hp_mixed_reality_controller");
yes(existingFrame.openxrExtensionStrings == "XR_VALVE_frame_controller_interaction" && settings.features.All(f => f.enabled));
yes(settings.features.Count(f => f is EyeGazeInteraction) == 1 && settings.features.Contains(existingGaze));

// HP Reverb G2 exposes A/B/X/Y + Menu on both hands; Valve Index uses gripForce
// (preventing sticky capacitive strap curl) and Trackpad force click for Menu.
foreach (var left in new[] { true, false })
{
    var g2 = new HPReverbG2ControllerProfile.ReverbG2Controller();
    foreach (var name in new[] { "primaryButton", "secondaryButton", "menu", "thumbstickClicked" })
        button(g2, name);
    g2.Controls["grip"] = new AxisControl { Value = .75f };
    g2.Controls["trigger"] = new AxisControl { Value = .5f };
    install(left, g2, tracking());
    var g2Sample = TrackedControllers.Read(left);
    yes(g2Sample.Valid && g2Sample.Profile == ControllerHardwareProfile.Other && g2Sample.Primary && g2Sample.Secondary && g2Sample.Menu && g2Sample.StickClick);
}
{
    var index = new ValveIndexControllerProfile.ValveIndexController();
    button(index, "gripPressed");
    index.Controls["grip"] = new AxisControl { Value = .85f }; // Fingers curled in strap
    index.Controls["gripForce"] = new AxisControl { Value = 0f }; // Zero muscle squeeze
    index.Controls["trackpadForce"] = new AxisControl { Value = 0f };
    install(true, index, tracking().Set(CommonUsages.grip, .85f).Set(CommonUsages.gripButton, true).Set(CommonUsages.menuButton, false));
    var resting = TrackedControllers.Read(true);
    near(resting.Grip, 0f);
    yes(!resting.Menu);

    ((AxisControl)index.Controls["gripForce"]).Value = .22f; // Light intentional squeeze
    ((AxisControl)index.Controls["trackpadForce"]).Value = .75f; // Deliberate trackpad press
    Time.frameCount++;
    var squeezed = TrackedControllers.Read(true);
    yes(squeezed.Grip >= .65f && squeezed.Menu);

    ((AxisControl)index.Controls["gripForce"]).Value = .08f; // Relax muscle pressure while fingers stay curled
    ((AxisControl)index.Controls["trackpadForce"]).Value = .2f;
    Time.frameCount++;
    var relaxed = TrackedControllers.Read(true);
    yes(relaxed.Grip <= .35f && !relaxed.Menu);
}
yes(UnityEngine.InputSystem.InputSystem.RegisteredLayouts.Any(l => l.Type == typeof(UnityEngine.XR.OpenXR.Input.HapticControl) && l.Name == "Haptic"));
yes(UnityEngine.InputSystem.InputSystem.RegisteredLayouts.Any(l => l.Type == typeof(UnityEngine.XR.OpenXR.Input.PoseControl) && l.Name == "Pose"));
yes(UnityEngine.InputSystem.InputSystem.RegisteredLayouts.Any(l => l.Type == typeof(UnityEngine.XR.OpenXR.Input.OpenXRHmd) && l.Matches?.ProductName == "Head Tracking - OpenXR"));
yes(((UnityEngine.XR.OpenXR.Features.OpenXRInteractionFeature)existingFrame).DeviceLayoutRegistrations == 2);

// Production report updates once at startup, then only while its page is open.
var performance = new PcVrCapabilities();
var updatePerformance = typeof(PcVrCapabilities).GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
void performanceTick(float time) { Time.unscaledTime = time; updatePerformance.Invoke(performance, null); }
Debug.Logs.Clear();
Debug.Warnings.Clear();
performanceTick(0);
yes(PcVrCapabilities.Report.Contains("SteamVR") && PcVrCapabilities.Report.Contains("Direct3D11"));
yes(PcVrCapabilities.Report.Contains("3028 × 3028 per eye") && PcVrCapabilities.Report.Contains("1920 × 1080"));
yes(!PcVrCapabilities.Report.Contains("gaze", StringComparison.OrdinalIgnoreCase) && !PcVrCapabilities.Report.Contains("foveat", StringComparison.OrdinalIgnoreCase));
yes(Debug.Logs.Count == 1 && OpenXRRuntime.NameReads == 1);
XRSettings.eyeTextureWidth = 2400;
Screen.width = 1600;
performanceTick(2);
yes(OpenXRRuntime.NameReads == 1 && PcVrCapabilities.Report.Contains("3028"));
NOVR.VrUi.WristMenu.IsPerformancePage = true;
performanceTick(3);
yes(PcVrCapabilities.Report.Contains("2400 × 3028") && PcVrCapabilities.Report.Contains("1600 × 1080"));
yes(Debug.Logs.Count == 1 && OpenXRRuntime.NameReads == 2);
performanceTick(3.5f);
yes(OpenXRRuntime.NameReads == 2);
XRSettings.enabled = false;
performanceTick(4);
yes(PcVrCapabilities.Report == "VR runtime is not active.");
NOVR.VrUi.WristMenu.IsPerformancePage = false;
XRSettings.enabled = true;
OpenXRRuntime.Fail = true;
performanceTick(5);
performanceTick(6);
yes(Debug.Warnings.Count == 1 && PcVrCapabilities.Report.Contains("not available yet"));
OpenXRRuntime.Fail = false;
XRSettings.eyeTextureWidth = 0;
performanceTick(7);
yes(Debug.Logs.Count == 1 && PcVrCapabilities.Report.Contains("Waiting for eye textures"));
XRSettings.eyeTextureWidth = 2400;
performanceTick(8);
yes(Debug.Logs.Count == 2 && PcVrCapabilities.Report.Contains("2400 × 3028"));
{
    // Startup problems and live VR performance features are reported on the same page.
    XRSettings.eyeTextureWidth = 2400;
    NOVR.VrUi.WristMenu.IsPerformancePage = true;
    performanceTick(20);
    yes(PcVrCapabilities.Report.Contains("Lower headset resolution") && !PcVrCapabilities.Report.Contains("Shadows:") && !PcVrCapabilities.Report.Contains("Cockpit screens:") && !PcVrCapabilities.Report.Contains("NOVR warnings"));
    NOVR.Compatibility.StartupDiagnostics.Warn("Built for Nuclear Option 0.34.6; this game reports 0.35.0.");
    NOVR.Rendering.SharedEyeShadows.Enabled = true;
    performanceTick(22);
    yes(PcVrCapabilities.Report.Contains("NOVR warnings:") && PcVrCapabilities.Report.Contains("0.35.0") && !PcVrCapabilities.Report.Contains("Lower headset resolution"));
    yes(PcVrCapabilities.Report.Contains("Shadows: sharing is on but not in use right now") && !PcVrCapabilities.Report.Contains("Cockpit screens:"));
    NOVR.Rendering.SharedEyeShadows.Active = true;
    performanceTick(24);
    yes(PcVrCapabilities.Report.Contains("Shadows: one map shared by both eyes"));
    NOVR.Rendering.CockpitScreenCadence.Enabled = true;
    performanceTick(26);
    yes(PcVrCapabilities.Report.Contains("Shadows: one map shared by both eyes\nCockpit screens: half-rate on, waiting for cockpit\n\nNOVR warnings:"));
    NOVR.Rendering.CockpitScreenCadence.Active = true;
    performanceTick(28);
    yes(PcVrCapabilities.Report.Contains("Shadows: one map shared by both eyes\nCockpit screens: alternating half-rate\n\nNOVR warnings:"));
    NOVR.Rendering.SharedEyeShadows.Enabled = NOVR.Rendering.SharedEyeShadows.Active = false;
    performanceTick(30);
    yes(!PcVrCapabilities.Report.Contains("Shadows:") && PcVrCapabilities.Report.Contains("1600 × 1080\nCockpit screens: alternating half-rate\n\nNOVR warnings:"));
    NOVR.Compatibility.StartupDiagnostics.Reset();
    NOVR.Rendering.CockpitScreenCadence.Enabled = NOVR.Rendering.CockpitScreenCadence.Active = false;
    performanceTick(32);
    yes(PcVrCapabilities.Report.Contains("1600 × 1080\n\nLower headset resolution") && !PcVrCapabilities.Report.Contains("Shadows:") && !PcVrCapabilities.Report.Contains("Cockpit screens:"));
    NOVR.VrUi.WristMenu.IsPerformancePage = false;
}
Console.WriteLine($"{assertions} controller runtime/profile assertions passed (source linked; no headset or game). ");

sealed class DerivedTouch : OculusTouchControllerProfile.OculusTouchController
{
}
sealed class DerivedFrame : SteamFrameControllerProfile.SteamFrameController
{
}
