using NOVR.MotionControls;
using System.Runtime.InteropServices;
using NOVR.VrUi.Controllers;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using Valve.OpenXR.Utils;

internal static class LinuxTrackingChecks
{
    internal static void Run(Action<bool> yes)
    {
        const InputTrackingState pose = InputTrackingState.Position | InputTrackingState.Rotation;
        var grip = new Vector3(.24f, -.35f, .32f);
        var aim = new Vector3(.27f, -.33f, .39f);
        var direction = new Quaternion(.28f, 0f, 0f, .96f);
        var pointerPosition = new InputFeatureUsage<Vector3>("PointerPosition");
        var pointerRotation = new InputFeatureUsage<Quaternion>("PointerRotation");
        DeviceState Tracked(string name) => new DeviceState { Name = name }
            .Set(CommonUsages.isTracked, true).Set(CommonUsages.trackingState, pose)
            .Set(CommonUsages.devicePosition, grip).Set(CommonUsages.deviceRotation, Quaternion.identity);

        Application.platform = RuntimePlatform.LinuxPlayer;
        XRSettings.enabled = OpenXRUtility.IsSessionFocused = true;
        var head = Tracked("LinuxXR HMD").Set(CommonUsages.userPresence, false);
        InputDevices.Devices[XRNode.Head] = new InputDevice(head);
        var reader = TrackedControllers.HandData;
        TrackedControllers.HandData = _ => null; // Unmodified 0.3.3 provider.
        yes(Marshal.SizeOf<TrackedControllers.LinuxHand>() == 32);
        foreach (var left in new[] { true, false })
        {
            var node = left ? XRNode.LeftHand : XRNode.RightHand;
            var hand = Tracked(left ? "LinuxXR Controller - Left" : "LinuxXR Controller - Right")
                .Set(CommonUsages.trigger, .74f).Set(CommonUsages.grip, .55f).Set(CommonUsages.gripButton, true)
                .Set(CommonUsages.primaryButton, true).Set(CommonUsages.secondaryButton, false)
                .Set(CommonUsages.menuButton, true).Set(CommonUsages.primary2DAxisClick, true)
                .Set(CommonUsages.primary2DAxis, new Vector2(.18f, -.6f))
                .Set(CommonUsages.primaryTouch, true).Set(CommonUsages.secondaryTouch, true)
                .Set(CommonUsages.primary2DAxisTouch, true)
                .Set(new InputFeatureUsage<bool>("TriggerTouch"), true)
                .Set(new InputFeatureUsage<bool>("ThumbrestTouch"), true)
                .Set(pointerPosition, aim).Set(pointerRotation, direction);
            InputDevices.Devices[node] = new InputDevice(hand);
            // Unity Input System layouts can be missing entirely or belong to
            // a previous provider. The active XR node owns LinuxXR controls.
            XRController.leftHand = null;
            XRController.rightHand = new SteamFrameControllerProfile.SteamFrameController();
            Time.frameCount++;
            yes(TrackedControllers.Profile(left) == ControllerHardwareProfile.Touch);
            yes(TrackedControllers.ModelFamily(left) == ControllerModelFamily.None);
            var sample = TrackedControllers.Read(left);
            yes(sample.Valid && !sample.NativeFrame && sample.Profile == ControllerHardwareProfile.Touch);
            yes(sample.Position == grip && sample.Rotation == Quaternion.identity);
            yes(sample.HasAimPose && sample.AimPosition == aim && sample.AimRotation == direction);
            yes(sample.HasAxis && sample.Axis == new Vector2(.18f, -.6f) && sample.StickClick);
            yes(sample.Primary && !sample.Secondary && sample.Menu == left);
            yes(sample.Trigger == .74f && sample.Grip == .55f);
            yes(sample.HasThumbTouch && sample.PrimaryTouched && sample.SecondaryTouched && sample.ThumbstickTouched);
            yes(sample.HasTriggerTouch && sample.TriggerTouched && sample.ThumbrestTouched);
            yes((sample.UnavailableButtons & (1 << (int)ControllerButton.Menu)) == 0 == left);
            yes((sample.UnavailableButtons & (1 << (int)ControllerButton.Primary)) == 0);
            yes((sample.UnavailableButtons & (1 << (int)ControllerButton.Shoulder)) != 0);

            hand.Set(CommonUsages.secondaryButton, true);
            hand.Set(pointerPosition, default).Set(pointerRotation, Quaternion.identity);
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(sample.Secondary && !sample.HasAimPose && sample.AimPosition == grip);
            hand.Set(pointerRotation, direction);
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(!sample.HasAimPose && sample.AimPosition == grip && sample.AimRotation == sample.Rotation);
            hand.Set(pointerPosition, aim).Set(pointerRotation, new Quaternion(float.NaN, 0, 0, 1));
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(!sample.HasAimPose && sample.Valid && sample.AimRotation == sample.Rotation);
            hand.Features.Remove(pointerRotation.name);
            hand.Features.Remove(CommonUsages.primaryButton.name);
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(!sample.HasAimPose && !sample.Primary && sample.Valid);
            yes((TrackedControllers.UnavailableButtons(left) & (1 << (int)ControllerButton.Primary)) != 0);
            head.Set(CommonUsages.trackingState, InputTrackingState.Rotation);
            Time.frameCount++;
            yes(!TrackedControllers.Available && !TrackedControllers.Read(left).Valid);
            head.Set(CommonUsages.trackingState, pose);
            OpenXRUtility.IsSessionFocused = false;
            Time.frameCount++;
            yes(!TrackedControllers.Available && !TrackedControllers.Read(left).Valid);
            OpenXRUtility.IsSessionFocused = true;
            Time.frameCount++;
            yes(TrackedControllers.Available && TrackedControllers.Read(left).Valid);

            // Same Unity hand, different active OpenXR profiles. Common usages
            // intentionally contain stale values while paths become inactive.
            hand.Set(CommonUsages.primaryButton, true);
            const uint frame = 2u << 24, simple = 3u << 24, touch = 1u << 24;
            const uint buttons = 0x1fe, gripAxis = 1u << 9, stick = 1u << 10, aimBit = 1u << 11;
            var state = new TrackedControllers.LinuxHand
            {
                Controls = frame | buttons | gripAxis | stick | aimBit | (0x7fu << 17),
                AimPosition = aim, AimRotation = direction
            };
            var reads = 0;
            TrackedControllers.HandData = i => { reads++; return i == (left ? 0 : 1) ? state : null; };
            Time.frameCount++;
            yes(TrackedControllers.NativeFrame(left) && TrackedControllers.ModelFamily(left) == ControllerModelFamily.SteamFrame);
            sample = TrackedControllers.Read(left);
            yes(sample.Valid && sample.NativeFrame && sample.Primary && sample.Secondary && sample.Menu && sample.StickClick);
            yes(sample.Shoulder && sample.Top && sample.Outside && sample.TopTouched && sample.OutsideTouched);
            yes(sample.Grip == 1f && sample.GripTouched && sample.HasAxis && sample.UnavailableButtons == 0);
            yes(sample.HasAimPose && sample.AimPosition == aim && sample.AimRotation == direction);
            yes(!sample.HasTriggerTouch && !sample.TriggerTouched && !sample.ThumbrestTouched);
            yes(reads == 1);
            state.Controls &= ~((1u << 5) | (1u << 23) | aimBit); // shoulder, grip click, aim lost
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(sample.Valid && !sample.Shoulder && sample.Top && sample.Outside && sample.Grip == .55f);
            yes(sample.UnavailableButtons == (1 << (int)ControllerButton.Shoulder));
            yes(!sample.HasAimPose && sample.AimPosition == grip && sample.AimRotation == sample.Rotation);
            state.Controls = simple | (1u << 1) | (1u << 4) | aimBit;
            state.AimPosition = new Vector3(200f, 0f, 0f);
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(sample.Valid && sample.Profile == ControllerHardwareProfile.Other && !sample.NativeFrame);
            yes(sample.Trigger == .74f && sample.Menu && !sample.Primary && !sample.Secondary && !sample.StickClick);
            yes(!sample.HasAxis && sample.Grip == 0 && !sample.GripTouched && !sample.HasThumbTouch);
            yes(!sample.HasAimPose && sample.AimPosition == grip && !sample.Shoulder && !sample.Top && !sample.Outside);
            yes(sample.UnavailableButtons == (buttons & ~state.Controls));
            state.Controls = touch | gripAxis | (1u << 12) | (1u << 26) | (1u << 16) | (1u << 27);
            Time.frameCount++;
            sample = TrackedControllers.Read(left);
            yes(sample.Valid && sample.Profile == ControllerHardwareProfile.Touch && sample.Grip == .55f);
            yes(sample.HasTriggerTouch && sample.TriggerTouched && sample.HasThumbTouch && sample.ThumbrestTouched);
            yes(sample.Trigger == 0 && !sample.Menu && sample.UnavailableButtons == buttons);
            TrackedControllers.HandData = _ => null;
            InputDevices.Devices[node] = new InputDevice(Tracked("Other gamepad"));
            Time.frameCount++;
            yes(TrackedControllers.Profile(left) != ControllerHardwareProfile.Touch);
            InputDevices.Devices[node] = default;
            Time.frameCount++;
            yes(!TrackedControllers.Read(left).Valid);
        }

        // A Windows player, including one run under Proton, always uses the
        // existing managed OpenXR controller profile, regardless of XR name.
        Application.platform = RuntimePlatform.WindowsPlayer;
        TrackedControllers.HandData = _ => throw new Exception("Native Linux provider queried on Windows");
        InputDevices.Devices[XRNode.RightHand] = new InputDevice(Tracked("LinuxXR Controller - Right"));
        Time.frameCount++;
        yes(TrackedControllers.Read(false).NativeFrame);
        yes(TrackedControllers.ModelFamily(false) == ControllerModelFamily.SteamFrame);
        TrackedControllers.HandData = reader;
        XRController.leftHand = XRController.rightHand = null;
        InputDevices.Devices.Clear();
        Time.frameCount++;
    }
}
