using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace NOVR.MotionControls;

internal struct ControllerSample
{
    public bool Valid, HasAxis, HasAimPose, StickClick, Primary, Secondary, Menu, Shoulder, Top, Outside, NativeFrame;
    // Presence is visual-only and never aliases a button press or flight action.
    public bool HasThumbTouch, HasTriggerTouch, ThumbstickTouched, ButtonTouched, PrimaryTouched, SecondaryTouched, TopTouched, OutsideTouched, ThumbrestTouched, TriggerTouched, GripTouched;
    // Missing individual features cancel their gestures without disabling the
    // other controls or turning a dropped OpenXR path into a release action.
    public int UnavailableButtons;
    public InputDevice Device;
    public ControllerHardwareProfile Profile;
    public float Grip, Trigger;
    public Vector3 Position, AimPosition;
    public Quaternion Rotation, AimRotation;
    public Vector2 Axis;
}

internal static class TrackedControllers
{
    // LinuxXR 0.3.3 publishes ordinary Unity XR features, plus these exact
    // names for the OpenXR aim pose and capacitive touch. It does not
    // instantiate Unity OpenXR's generated controller layouts.
    private static readonly InputFeatureUsage<Vector3> PointerPosition = new("PointerPosition");
    private static readonly InputFeatureUsage<Quaternion> PointerRotation = new("PointerRotation");
    private static readonly InputFeatureUsage<bool> TriggerTouch = new("TriggerTouch"), ThumbrestTouch = new("ThumbrestTouch");
    // Mirrors LinuxXR_NOVR_ReadHandV1 from the native provider. The ordinary
    // Unity XR device still owns the grip pose, axes and common buttons.
    // Bits 1..8 are availability by physical ControllerButton, not presses.
    // The profile can change without disconnecting Unity's virtual hand.
    [StructLayout(LayoutKind.Sequential)]
    internal struct LinuxHand
    {
        internal uint Controls;
        internal Vector3 AimPosition;
        internal Quaternion AimRotation;
    }
    [DllImport("LinuxXR", EntryPoint = "LinuxXR_NOVR_ReadHandV1", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ReadHand(int hand, out LinuxHand snapshot, int size);
    private static bool _stockProvider;
    internal static Func<int, LinuxHand?> HandData = ReadLinuxHand;
    private static LinuxHand? ReadLinuxHand(int hand)
    {
        if (_stockProvider) return null;
        try { return ReadHand(hand, out var snapshot, 32) == 1 ? snapshot : new LinuxHand(); }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException)
        {
            _stockProvider = true;
            Debug.LogWarning("[NOVR] Native hand metadata unavailable. Using stock LinuxXR Touch fallback.");
            return null;
        }
    }
    private const uint ButtonMask = 0x1fe, Grip = 1 << 9, Stick = 1 << 10, Aim = 1 << 11,
        TriggerSensor = 1 << 12, StickSensor = 1 << 13, PrimarySensor = 1 << 14,
        SecondarySensor = 1 << 15, RestSensor = 1 << 16, ShoulderDown = 1 << 17,
        TopDown = 1 << 18, OutsideDown = 1 << 19, GripSensor = 1 << 20,
        TopSensor = 1 << 21, OutsideSensor = 1 << 22, GripDown = 1 << 23,
        LayoutMask = 3 << 24, TouchLayout = 1 << 24, FrameLayout = 2 << 24,
        TriggerTouched = 1 << 26, RestTouched = 1 << 27;
    private static readonly (int frame, InputDevice? device, bool linuxXR, LinuxHand? data)[] LinuxHands =
        { (-1, null, false, null), (-1, null, false, null) };
    private static InputDevice? _reportedLeft, _reportedRight;
    private static readonly ControllerHardwareProfile[] ReportedProfiles = new ControllerHardwareProfile[2];
    private static readonly int[] MissingButtons = new int[2];
    // Binding UI can run before XR is ready. Only consult capabilities from
    // the last tracked sample for this layout. Do not sample a pose here.
    internal static int UnavailableButtons(bool left)
    {
        var hand = left ? 0 : 1;
        return ReportedProfiles[hand] == Profile(left) ? MissingButtons[hand] : 0;
    }
    private static int _availableFrame = -1;
    private static bool _available;
    private static readonly int[] ReadFrames = { -1, -1 };
    private static readonly ControllerSample[] Samples = new ControllerSample[2];
    private static readonly GripLatch[] IndexTrackpadMenu = { new(), new() };
    private static Vector3 _sampleSeat, _sampleAnchor, _sampleTranslation;
    private static Quaternion _sampleRotation;
    // One coherent runtime sample per hand per frame, shared by input, UI and visuals.
    // Recenter/seat edits invalidate mapped samples immediately.
    public static bool Available
    {
        get
        {
            if (_availableFrame != Time.frameCount)
            {
                _availableFrame = Time.frameCount;
                _available = CheckAvailable();
            }
            return _available;
        }
    }
    private static bool CheckAvailable()
    {
        // The desktop mirror can lose focus while the streamed headset still
        // owns the OpenXR session. The runtime, not the window, owns VR input.
        if (!XRSettings.enabled || !OpenXRUtility.IsSessionFocused)
            return false;
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        // Some streaming runtimes expose stale userPresence=false at startup.
        // Presence is diagnostic only; focused, tracked input must still work.
        if (!head.isValid || !head.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) || !tracked)
            return false;
        // Wait for a full pose before enabling reach, grabs and trigger input.
        const InputTrackingState pose = InputTrackingState.Position | InputTrackingState.Rotation;
        return head.TryGetFeatureValue(CommonUsages.trackingState, out var state) && (state & pose) == pose &&
               NOVRHeadsetData.HasFullPose;
    }

    private static bool LinuxXRHand(bool left)
    {
        if (Application.platform != RuntimePlatform.LinuxPlayer || !XRSettings.enabled)
            return false;
        // Inspect the XR node itself, never a desktop gamepad or a guessed
        // SteamVR layout. Query the native name only after a device change.
        ref var cached = ref LinuxHands[left ? 0 : 1];
        if (cached.frame != Time.frameCount)
        {
            var hand = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
            if (!hand.isValid)
                cached = (Time.frameCount, null, false, null);
            else
            {
                if (cached.device?.Equals(hand) != true)
                    cached = (Time.frameCount, hand, hand.name == (left ? "LinuxXR Controller - Left" : "LinuxXR Controller - Right"), null);
                if (cached.linuxXR) cached.data = HandData(left ? 0 : 1);
                cached.frame = Time.frameCount;
            }
        }
        return cached.linuxXR;
    }

    private static ControllerHardwareProfile LinuxProfile(bool left) =>
        (LinuxHands[left ? 0 : 1].data?.Controls & LayoutMask) switch
        {
            null => ControllerHardwareProfile.Touch, // Stock LinuxXR 0.3.3
            FrameLayout => ControllerHardwareProfile.SteamFrame,
            TouchLayout => ControllerHardwareProfile.Touch,
            0 => ControllerHardwareProfile.Unknown,
            _ => ControllerHardwareProfile.Other // KHR simple controller
        };
    internal static ControllerHardwareProfile Profile(bool left) => LinuxXRHand(left)
        ? LinuxProfile(left) : Profile(left ? XRController.leftHand : XRController.rightHand);
    private static ControllerHardwareProfile Profile(XRController? controller) => controller switch
    {
        Valve.OpenXR.Utils.SteamFrameControllerProfile.SteamFrameController => ControllerHardwareProfile.SteamFrame,
        OculusTouchControllerProfile.OculusTouchController => ControllerHardwareProfile.Touch,
        MetaQuestTouchPlusControllerProfile.QuestTouchPlusController => ControllerHardwareProfile.Touch,
        MetaQuestTouchProControllerProfile.QuestProTouchController => ControllerHardwareProfile.Touch,
        null => ControllerHardwareProfile.Unknown,
        _ => ControllerHardwareProfile.Other
    };
    internal static bool NativeFrame(bool left) => Profile(left) == ControllerHardwareProfile.SteamFrame;
    // Which controller this is, as far as its OpenXR layout tells: enough to
    // pick the matching SteamVR model. A plain Touch layout is shown as Quest 2.
    internal static VrUi.Controllers.ControllerModelFamily ModelFamily(bool left) => LinuxXRHand(left)
        ? LinuxProfile(left) == ControllerHardwareProfile.SteamFrame
            ? VrUi.Controllers.ControllerModelFamily.SteamFrame : VrUi.Controllers.ControllerModelFamily.None
        : (left ? XRController.leftHand : XRController.rightHand) switch
    {
        Valve.OpenXR.Utils.SteamFrameControllerProfile.SteamFrameController => VrUi.Controllers.ControllerModelFamily.SteamFrame,
        MetaQuestTouchPlusControllerProfile.QuestTouchPlusController => VrUi.Controllers.ControllerModelFamily.QuestPlus,
        MetaQuestTouchProControllerProfile.QuestProTouchController => VrUi.Controllers.ControllerModelFamily.QuestPro,
        OculusTouchControllerProfile.OculusTouchController => VrUi.Controllers.ControllerModelFamily.Quest2,
        _ => VrUi.Controllers.ControllerModelFamily.None
    };
    internal static bool IsApplicationMenuAvailable(ControllerHardwareProfile profile, bool left) =>
        profile != ControllerHardwareProfile.Touch || left;

    // SteamVR's legacy XR feature bridge and OpenXR's named Input System
    // controls need not expose exactly the same set of usages. Prefer an
    // available legacy feature, then the registered profile's matching action.
    private static bool ReadAnalog(InputDevice device, InputFeatureUsage<float> usage, XRController? controller, string name, out float value)
    {
        if (device.TryGetFeatureValue(usage, out value) && FlightControlMath.IsFinite(value))
            return true;
        var control = controller?.TryGetChildControl<AxisControl>(name);
        if (control != null)
        {
            value = control.ReadValue();
            return true;
        }
        // Preserve invalid samples as invalid instead of treating tracking/data
        // failures as a released trigger. A genuinely absent feature is zero.
        if (!FlightControlMath.IsFinite(value))
            return true;
        value = 0;
        return false;
    }

    public static ControllerSample Read(bool left)
    {
        var seat = CockpitProfiles.SeatOffset;
        if (_sampleSeat != seat || _sampleAnchor != NOVRHeadsetData.TranslationAnchor ||
            _sampleTranslation != NOVRHeadsetData.TranslationCalibrationOffset || _sampleRotation != NOVRHeadsetData.RotationCalibrationOffset)
        {
            ReadFrames[0] = ReadFrames[1] = -1;
            _sampleSeat = seat;
            _sampleAnchor = NOVRHeadsetData.TranslationAnchor;
            _sampleTranslation = NOVRHeadsetData.TranslationCalibrationOffset;
            _sampleRotation = NOVRHeadsetData.RotationCalibrationOffset;
        }
        var i = left ? 0 : 1;
        if (ReadFrames[i] == Time.frameCount)
            return Samples[i];
        ReadFrames[i] = Time.frameCount;
        var sample = ReadRuntime(left);
        if (sample.Valid)
            MissingButtons[i] = sample.UnavailableButtons;
        return Samples[i] = sample;
    }
    private static ControllerSample ReadRuntime(bool left)
    {
        var handIndex = left ? 0 : 1;
        if (!Available)
        {
            IndexTrackpadMenu[handIndex].Reset();
            return default;
        }
        var device = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) || !tracked ||
            !device.TryGetFeatureValue(CommonUsages.trackingState, out var tracking) ||
            (tracking & (InputTrackingState.Position | InputTrackingState.Rotation)) !=
            (InputTrackingState.Position | InputTrackingState.Rotation) ||
            !device.TryGetFeatureValue(CommonUsages.devicePosition, out var position) ||
            !device.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation) ||
            !Finite(position) || !Finite(rotation))
        {
            IndexTrackpadMenu[handIndex].Reset();
            return default;
        }

        var linuxXR = LinuxXRHand(left);
        var inputDevice = linuxXR ? null : left ? XRController.leftHand : XRController.rightHand;
        var nativeHand = linuxXR ? LinuxHands[handIndex].data : null;
        var controls = nativeHand?.Controls;
        var profile = linuxXR ? LinuxProfile(left) : Profile(inputDevice);
        var nativeFrame = profile == ControllerHardwareProfile.SteamFrame;
        var indexController = inputDevice is ValveIndexControllerProfile.ValveIndexController;
        var unavailable = controls.HasValue ? (int)(~controls.Value & ButtonMask) : 0;
        bool Has(uint feature) => !controls.HasValue || (controls.Value & feature) != 0;
        bool FrameValue(uint feature) => nativeFrame && (controls.GetValueOrDefault() & feature) != 0;
        bool NamedButton(string path, ControllerButton id)
        {
            var control = inputDevice?.TryGetChildControl<ButtonControl>(path);
            if (control == null && id != ControllerButton.None)
                unavailable |= 1 << (int)id;
            return control?.isPressed == true;
        }
        bool ReadButton(InputFeatureUsage<bool> usage, string path, ControllerButton id, string? framePath = null)
        {
            if ((unavailable & (1 << (int)id)) != 0) return false;
            if (nativeFrame && !linuxXR && framePath != null)
                return NamedButton(framePath, id);
            return device.TryGetFeatureValue(usage, out var value) ? value : NamedButton(path, id);
        }
        var hasGrip = ReadAnalog(device, CommonUsages.grip, inputDevice, "grip", out var grip);
        hasGrip &= Has(Grip);
        var gripButton = ReadButton(CommonUsages.gripButton, "gripPressed", ControllerButton.None);
        if (!ReadAnalog(device, CommonUsages.trigger, inputDevice, "trigger", out var trigger))
            trigger = ReadButton(CommonUsages.triggerButton, "triggerPressed", ControllerButton.Trigger) ? 1f : 0f;
        if ((unavailable & (1 << (int)ControllerButton.Trigger)) != 0) trigger = 0;
        var hasAxis = device.TryGetFeatureValue(CommonUsages.primary2DAxis, out var axis) &&
                      Has(Stick) && FlightControlMath.IsFinite(axis.x) && FlightControlMath.IsFinite(axis.y);
        if (!hasAxis && inputDevice?.TryGetChildControl<Vector2Control>("thumbstick") is Vector2Control thumbstick)
        {
            axis = thumbstick.ReadValue();
            hasAxis = FlightControlMath.IsFinite(axis.x) && FlightControlMath.IsFinite(axis.y);
        }
        var stickClick = ReadButton(CommonUsages.primary2DAxisClick, "thumbstickClicked", ControllerButton.StickClick, "thumbstickClicked");
        var primary = ReadButton(CommonUsages.primaryButton, "primaryButton", ControllerButton.Primary, "faceButtonBottom");
        var secondary = ReadButton(CommonUsages.secondaryButton, "secondaryButton", ControllerButton.Secondary, "faceButtonInside");
        // Oculus/Meta's right system button belongs to the runtime, even though
        // Unity's stock Touch layout aliases it as MenuButton. Never route it
        // into cockpit actions; the physical left Menu remains the app button.
        // On Valve Index, System is reserved by SteamVR, so firm Trackpad force
        // press (/input/trackpad/force) provides the missing application Menu button.
        var menu = IsApplicationMenuAvailable(profile, left) && ReadButton(CommonUsages.menuButton, "menu", ControllerButton.Menu, "menu");
        if (!IsApplicationMenuAvailable(profile, left))
            unavailable |= 1 << (int)ControllerButton.Menu;
        if (indexController)
        {
            var padForce = inputDevice?.TryGetChildControl<AxisControl>("trackpadForce");
            if (padForce != null)
                unavailable &= ~(1 << (int)ControllerButton.Menu);
            menu |= padForce != null && IndexTrackpadMenu[handIndex].Update(true, padForce.ReadValue(), true);
        }
        else
        {
            IndexTrackpadMenu[handIndex].Reset();
        }

        // OpenXR generates device-specific layouts derived from the registered
        // profile, so their layout names need not equal the base layout name.
        if ((left ? _reportedLeft : _reportedRight)?.Equals(device) != true || ReportedProfiles[handIndex] != profile)
        {
            if (left)
                _reportedLeft = device;
            else
                _reportedRight = device;
            ReportedProfiles[handIndex] = profile;
            Debug.Log($"[NOVR] {(left ? "Left" : "Right")} controller: {device.name}; layout {(linuxXR ? "LinuxXR" : inputDevice?.layout ?? "unavailable")}; profile {profile}.");
            if (controls.HasValue)
                Debug.Log($"[NOVR] Native {(left ? "left" : "right")} {((controls.Value & LayoutMask) == LayoutMask ? "Simple" : profile.ToString())} controls: grip={hasGrip}, axis={hasAxis}, buttons=0x{controls.Value & ButtonMask:X}.");
        }
        bool Button(string name) => inputDevice?.TryGetChildControl<ButtonControl>(name)?.isPressed == true;
        if (indexController)
        {
            var forceControl = inputDevice?.TryGetChildControl<AxisControl>("gripForce");
            grip = FlightControlMath.IndexGripValue(forceControl != null, forceControl != null ? forceControl.ReadValue() : 0f, hasGrip, grip);
        }
        else
        {
            // LinuxXR synthesizes gripButton from squeeze > 0.5. Respect the
            // analog latch thresholds whenever that analog value is present.
            grip = FlightControlMath.GripValue(hasGrip, grip, Has(Grip) && ((!linuxXR || !hasGrip) && gripButton ||
                nativeFrame && (linuxXR ? FrameValue(GripDown) : Button("gripPressed"))));
        }
        bool Touch(string name, InputFeatureUsage<bool> usage, uint feature, out bool supported)
        {
            if (linuxXR)
            {
                if (controls.HasValue && feature is TriggerSensor or RestSensor)
                {
                    supported = Has(feature);
                    return supported && Has(feature == TriggerSensor ? TriggerTouched : RestTouched);
                }
                supported = device.TryGetFeatureValue(usage, out var touched) && Has(feature);
                return supported && touched;
            }
            var control = inputDevice?.TryGetChildControl<ButtonControl>(name);
            supported = control != null;
            return control?.isPressed == true;
        }
        var stickTouch = Touch("thumbstickTouched", CommonUsages.primary2DAxisTouch, StickSensor, out var hasStickTouch);
        var triggerTouch = Touch("triggerTouched", TriggerTouch, TriggerSensor, out var hasTriggerTouch);
        var primaryTouch = Touch(nativeFrame ? "faceButtonBottomTouched" : "primaryTouched", CommonUsages.primaryTouch, PrimarySensor, out var hasButtonTouch);
        var secondaryTouch = Touch(nativeFrame ? "faceButtonInsideTouched" : "secondaryTouched", CommonUsages.secondaryTouch, SecondarySensor, out var hasSecondaryTouch);
        var topTouch = nativeFrame && (linuxXR ? FrameValue(TopSensor) : Button("faceButtonTopTouched"));
        var outsideTouch = nativeFrame && (linuxXR ? FrameValue(OutsideSensor) : Button("faceButtonOutsideTouched"));
        var faceTouch = primaryTouch || secondaryTouch || topTouch || outsideTouch;
        var restTouch = Touch("thumbrestTouched", ThumbrestTouch, RestSensor, out var hasRestTouch);
        var aimPosition = position;
        var aimRotation = rotation;
        var hasAimPose = false;
        // Use the runtime's aim pose, which differs from the grip pose on Frame.
        var pointer = inputDevice?.TryGetChildControl<UnityEngine.XR.OpenXR.Input.PoseControl>("pointer");
        if (pointer != null && pointer.isTracked.isPressed && (pointer.trackingState.ReadValue() & 3) == 3 &&
            Finite(pointer.position.ReadValue()) && Finite(pointer.rotation.ReadValue()))
        {
            aimPosition = pointer.position.ReadValue();
            aimRotation = pointer.rotation.ReadValue();
            hasAimPose = true;
        }
        else if (linuxXR && Has(Aim))
        {
            // Older LinuxXR has no aim validity bit. Reject an empty position
            // or a pointer implausibly far from its own tracked grip.
            var nativeAimPosition = nativeHand.GetValueOrDefault().AimPosition;
            var nativeAimRotation = nativeHand.GetValueOrDefault().AimRotation;
            var found = nativeHand.HasValue ||
                device.TryGetFeatureValue(PointerPosition, out nativeAimPosition) && nativeAimPosition != default &&
                device.TryGetFeatureValue(PointerRotation, out nativeAimRotation);
            if (found && Finite(nativeAimPosition) && Finite(nativeAimRotation) &&
                (nativeAimPosition - position).sqrMagnitude <= .25f)
            {
                aimPosition = nativeAimPosition;
                aimRotation = nativeAimRotation;
                hasAimPose = true;
            }
        }
        return new ControllerSample
        {
            Valid = FlightControlMath.IsFinite(grip) && FlightControlMath.IsFinite(trigger),
            Device = device,
            Grip = grip,
            Trigger = trigger,
            HasAxis = hasAxis,
            HasAimPose = hasAimPose,
            Axis = hasAxis ? axis : Vector2.zero,
            StickClick = stickClick,
            Primary = primary,
            Secondary = secondary,
            Menu = menu,
            Shoulder = controls.HasValue ? FrameValue(ShoulderDown) && Has(1u << (int)ControllerButton.Shoulder) : NamedButton("shoulder", ControllerButton.Shoulder),
            Top = controls.HasValue ? FrameValue(TopDown) && Has(1u << (int)ControllerButton.Top) : NamedButton("faceButtonTop", ControllerButton.Top),
            Outside = controls.HasValue ? FrameValue(OutsideDown) && Has(1u << (int)ControllerButton.Outside) : NamedButton("faceButtonOutside", ControllerButton.Outside),
            UnavailableButtons = unavailable,
            NativeFrame = nativeFrame,
            Profile = profile,
            HasThumbTouch = hasStickTouch || hasButtonTouch || hasRestTouch || linuxXR && hasSecondaryTouch,
            HasTriggerTouch = hasTriggerTouch,
            ThumbstickTouched = stickTouch,
            ButtonTouched = faceTouch,
            PrimaryTouched = primaryTouch,
            SecondaryTouched = secondaryTouch,
            TopTouched = topTouch,
            OutsideTouched = outsideTouch,
            ThumbrestTouched = restTouch,
            TriggerTouched = triggerTouch,
            GripTouched = linuxXR ? FrameValue(GripSensor) : Button("gripTouched"),
            Position = MapPosition(position),
            Rotation = NOVRHeadsetData.RotationCalibrationOffset * rotation,
            AimPosition = MapPosition(aimPosition),
            AimRotation = NOVRHeadsetData.RotationCalibrationOffset * aimRotation
        };
    }

    public static Vector3 MapPosition(Vector3 position) =>
        NOVRHeadsetData.MapTrackingPosition(position) + CockpitProfiles.SeatOffset;

    public static bool Finite(Vector3 value) => FlightControlMath.IsFinite(value.x) &&
        FlightControlMath.IsFinite(value.y) && FlightControlMath.IsFinite(value.z);
    private static bool Finite(Quaternion value) => Finite(new Vector3(value.x, value.y, value.z)) &&
        FlightControlMath.IsFinite(value.w) && Quaternion.Dot(value, value) is > .5f and < 1.5f;
}
