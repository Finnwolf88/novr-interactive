using System;
using BepInEx.Configuration;

namespace NOVR;

public class ModConfiguration
{
    private static ModConfiguration? _instance;
    public static ModConfiguration Instance => _instance ??
        throw new InvalidOperationException("NOVR configuration has not finished initializing.");
    internal static ModConfiguration? Current => _instance;

    public readonly ConfigFile Config;
    internal readonly ConfigEntry<bool> DisableProtonXInput;
    internal readonly Rendering.FixedFoveationSettings FixedFoveation;
    internal readonly Rendering.ImageQualitySettings ImageQuality;
    public readonly MotionControls.MotionControlSettings MotionControls;
    public readonly ConfigEntry<float> TargetDesignatorOvershoot;
    public readonly ConfigEntry<bool> EnableNativeMenuUi;
    public readonly ConfigEntry<float> NativeMenuScale;
    public readonly ConfigEntry<float> NativeMenuDistance;
    public readonly ConfigEntry<float> NativeMenuHeightOffset;
    public readonly ConfigEntry<float> HmdFollowResponse;
    internal readonly ConfigEntry<bool> MenuControllerModels, MenuControllerTooltips, SelectionTeleport;
    internal readonly ConfigEntry<float> SnapTurnDegrees;
    internal readonly ConfigEntry<bool> ControlsHideWidgets;
    internal readonly ConfigEntry<bool> MenuControllerPresses;
    public readonly MotionControls.ControllerBindings ControllerBindings;
    internal readonly VrUi.SpecialBehavior.CockpitAlertSettings CockpitAlerts;
    internal readonly ConfigEntry<MotionControls.TargetCueMode> TargetCue;
    internal readonly MotionControls.GazeCueSettings LookCue;
    public readonly ConfigEntry<float> HudPanelScale, HudPanelDistance;
    public readonly ConfigEntry<bool> HudContrast, HudDeclutter, FocusedFlightHud, SymbolsFollowFlightHud;
    public readonly ConfigEntry<float> FlightHudScale, InstrumentBrightness;
    public readonly ConfigEntry<float> MarkerScale, MarkerLabelScale, ReticleScale, WeaponHudScale;
    public readonly ConfigEntry<bool> SeatClearanceEnabled;
    internal readonly ConfigEntry<bool> SeatedSetupComplete;
    public readonly ConfigEntry<float> SeatClearanceRadius;
    public readonly ConfigEntry<float> VrFarClipDistance;
    public readonly ConfigEntry<float> VrZoomMagnification;
    public readonly ConfigEntry<bool> HideDistantCloudsInVr;
    public readonly ConfigEntry<bool> VrGameAntialiasing;
    internal readonly ConfigEntry<bool> ShareEyeShadows, HalfRateCockpitScreens, LightTargetCamera;
    internal readonly ConfigEntry<float> TargetCameraResolution, TargetCameraDetail;
    internal readonly ConfigEntry<int> TargetCameraInterval;
    internal readonly ConfigEntry<bool> TargetCameraClouds, TargetCamera;

    public ModConfiguration(ConfigFile config)
    {
        Config = config ?? throw new ArgumentNullException(nameof(config));
        DisableProtonXInput = config.Bind("Compatibility", "Disable Legacy XInput on Proton", true,
            "Avoid a Proton XInput controller-polling deadlock. Applies only under Wine/Proton and requires a restart. OpenXR motion controls are unaffected. Xbox-style gamepads may need alternate bindings; disable this option if legacy XInput is required.");
        FixedFoveation = new Rendering.FixedFoveationSettings(config);
        ImageQuality = new Rendering.ImageQualitySettings(config);
        MotionControls = new MotionControls.MotionControlSettings(config);
        ControllerBindings = new MotionControls.ControllerBindings(config);
        CockpitAlerts = new VrUi.SpecialBehavior.CockpitAlertSettings(config);
        SeatedSetupComplete = config.Bind("Comfort", "Seated Setup Complete", false,
            "Shorten the menu hint after your first successful seated recenter. No headset coordinates are saved.");
        SeatClearanceEnabled = config.Bind("Comfort", "Head Clearance", true,
            "Clear an identifiable opaque seat around your head. Glass and unsupported cockpits stay unchanged.");
        SeatClearanceRadius = config.Bind("Comfort", "Head Clearance Radius", Comfort.SeatClearanceRange.Default,
            new ConfigDescription("Local head-clearance radius in meters. Applies only when Head Clearance is enabled.",
                new AcceptableValueRange<float>(Comfort.SeatClearanceRange.Minimum, Comfort.SeatClearanceRange.Maximum)));
        VrFarClipDistance = config.Bind("VR View", "Far Clip Distance", VrCamera.VrFarClipPolicy.Default,
            new ConfigDescription("Minimum far clip distance in metres for the tracked VR view. The game's camera stops at 80 km; at altitude that cut shows as a flat wall of fogged terrain that pivots with your head. Only extends the game's value; 0 keeps it.",
                new AcceptableValueRange<float>(0f, VrCamera.VrFarClipPolicy.Maximum)));
        VrZoomMagnification = config.Bind("VR View", "Zoom Magnification", 2.5f,
            new ConfigDescription("Magnification while holding the VR Zoom view button (capped at 2.5x to match the game's native 20-degree cockpit zoom).",
                new AcceptableValueRange<float>(1.5f, 2.5f)));
        // Renamed from "Game Anti-Aliasing" (on by default in a 0.4.8.33 test
        // build) so a saved true value from that build cannot keep it on.
        VrGameAntialiasing = config.Bind("VR View", "Game SMAA (Costly)", false,
            "Opt in: apply the game camera's post-process anti-aliasing (SMAA in the stock flight scene) to the VR view, on top of MSAA. It runs for each eye at full headset resolution and can cost a large share of the frame; NOVR renders without it by default.");
        // Preserve legacy preferences for rollback without applying the old
        // default-on migration or activating unsupported Unity 2022 render hooks.
        ShareEyeShadows = config.Bind("VR Performance", "Share Shadows Between Eyes", false,
            "Saved preference only. The 0.35 preview lets the game render both eyes independently.");
        HideDistantCloudsInVr = config.Bind("VR View", "Hide Distant Cloud Banks", false,
            "Saved preference only. The 0.35 preview uses the game's weather in every session.");
        HalfRateCockpitScreens = config.Bind("VR Performance", "Half-Rate Cockpit Screens (0.35)", true,
            "Alternate the tactical screen and target camera across VR frames. The HUD stays at full rate. Turn off to update both screens every frame.");
        // 0.5.0.11 saved false even when the pilot never touched the switch.
        // Record the upgrade on fresh installs too so later opt-outs survive.
        var halfRateDefaultApplied = config.Bind("VR Performance", "Half-Rate Cockpit Screens Default Applied (0.35)", false,
            "Enables half-rate cockpit screens once on upgrade. Later changes to the screen setting are preserved.");
        if (!halfRateDefaultApplied.Value)
        {
            HalfRateCockpitScreens.Value = true;
            halfRateDefaultApplied.Value = true;
        }
        LightTargetCamera = config.Bind("VR Performance", "Light Target Camera (0.35)", true,
            "In VR, draw the targeting camera (cockpit screen and the 3D HUD target window) with less work: lower resolution, no shadows or anti-aliasing and simpler distant detail. It only runs while a target is selected.");
        TargetCameraResolution = config.Bind("VR Performance", "Target Camera Resolution (0.35)", .5f,
            new ConfigDescription("Resolution of the light target camera as a share of the screen's own size. 1 keeps it.", new AcceptableValueRange<float>(.25f, 1f)));
        TargetCameraDetail = config.Bind("VR Performance", "Target Camera Detail (0.35)", .5f,
            new ConfigDescription("Level-of-detail bias of the light target camera as a share of the game's. Its 10 degree view otherwise keeps the most detailed models out to the horizon. 1 keeps it.", new AcceptableValueRange<float>(.25f, 1f)));
        TargetCameraInterval = config.Bind("VR Performance", "Target Camera Update Interval (0.35)", 3,
            new ConfigDescription("With half-rate cockpit screens on, the target camera draws one frame in this many. 2 is half rate, 3 a third, 4 a quarter. The tactical screen keeps every other frame.", new AcceptableValueRange<int>(2, 4)));
        TargetCameraClouds = config.Bind("VR Performance", "Target Camera Clouds (0.35)", true,
            "Draw volumetric clouds in the light target camera. Turning this off saves work but lets the target view see through clouds.");
        TargetCamera = config.Bind("VR Performance", "Target Camera (0.35)", true,
            "Draw the targeting and landing camera in VR. Off saves all of its work: its cockpit screen and the 3D HUD target window stay blank, readouts included. Selecting and locking targets is unchanged.");
        TargetCue = config.Bind("VR HUD", "Target Aim Cue", global::NOVR.MotionControls.TargetCueMode.Context,
            "Context shows the look-direction cue only near a selectable target that is not already in your target list. Pressing Select over empty space does not show it. Always keeps it visible during cockpit flight; Off hides it. Brightness follows the HUD instruments. Target diamonds and weapon sights are unchanged.");
        LookCue = new MotionControls.GazeCueSettings(config);
        InstrumentBrightness = config.Bind("VR HUD", "Instrument Brightness", 1f,
            new ConfigDescription("Brightness of flight instruments, compass and pitch ladder only. Target/flight-path markers and missile warnings retain their native brightness.", new AcceptableValueRange<float>(.35f, 1f)));
        FocusedFlightHud = config.Bind("VR HUD", "Focused Flight HUD", true, "Compact flight instruments and a limited forward pitch ladder. Target and missile-warning projections remain independent.");
        FlightHudScale = config.Bind("VR HUD", "Flight HUD Scale", .38f, new ConfigDescription("Size of the focused flight instruments and pitch-ladder window.", new AcceptableValueRange<float>(.22f, .75f)));
        SymbolsFollowFlightHud = config.Bind("VR HUD", "Symbols Follow Flight HUD Scale", true,
            "Scale target/location symbols, marker labels and reticles with Flight HUD Scale, relative to its 38% default, so the whole HUD resizes together. Off sizes them from their own sliders only.");
        MarkerScale = config.Bind("VR HUD", "Marker Scale", .45f, new ConfigDescription("Size of target diamonds and location symbols, preserving their world alignment.", new AcceptableValueRange<float>(.2f, 1f)));
        MarkerLabelScale = config.Bind("VR HUD", "Marker Label Scale", .55f, new ConfigDescription("Size of target, location and aiming labels.", new AcceptableValueRange<float>(.2f, 1f)));
        ReticleScale = config.Bind("VR HUD", "Reticle Scale", .45f, new ConfigDescription("Crosshair and bombing-pipper size; connecting lines retain their aim geometry.", new AcceptableValueRange<float>(.2f, 1f)));
        WeaponHudScale = config.Bind("VR HUD", "Weapon Readout Scale", .5f, new ConfigDescription("Compact weapon-range and guidance readouts. Does not alter weapon limits or lock state.", new AcceptableValueRange<float>(.2f, 1f)));
        HudPanelScale = config.Bind("VR HUD", "Status Panel Scale", 1.15f,
            new ConfigDescription("Size of cockpit status panels; aiming markers keep their angular alignment.", new AcceptableValueRange<float>(0.8f, 1.6f)));
        HudPanelDistance = config.Bind("VR HUD", "Status Panel Distance", 4f,
            new ConfigDescription("Status panel depth in meters. Angular size stays constant as depth changes.", new AcceptableValueRange<float>(2f, 10f)));
        HudContrast = config.Bind("VR HUD", "Status Panel Backplates", true, "Dark backplates behind status panels for readability over bright terrain.");
        ControlsHideWidgets = config.Bind("VR HUD", "Stick And Throttle Hide Widgets Behind Them", true,
            "The cockpit map and other widgets are hidden where the virtual stick or throttle is in front of them, as they already are behind your gloves. Off: widgets draw over the controls.");
        HudDeclutter = config.Bind("VR HUD", "Declutter Status Panels", false, "Fade the secondary lower-left status panel. Weapon, countermeasure and aiming information remain visible.");
        MenuControllerModels = config.Bind("VR Menus", "Controller Models", true,
            "Show your controllers in the VR menus and at aircraft selection, using the model SteamVR installs for them (Steam Frame, Quest 2, Quest 3, Quest Pro). Nothing is shown if SteamVR's models are not found.");
        MenuControllerTooltips = config.Bind("VR Menus", "Controller Tooltips", true,
            "Label the buttons on the shown controllers with what they do on the current screen. Labels appear while a controller is raised toward your face.");
        MenuControllerPresses = config.Bind("VR Menus", "Controller Press Highlight", true,
            "On the shown controllers, a button turns white while you press it.");
        SelectionTeleport = config.Bind("VR Menus", "Walk Around Aircraft", true,
            "At aircraft selection, push the free hand's thumbstick forward to aim and release to teleport around the aircraft; pull it back to bring the menu to you. The left thumbstick snap-turns.");
        SnapTurnDegrees = config.Bind("VR Menus", "Snap Turn Degrees", 45f,
            new ConfigDescription("How far one flick of the left thumbstick turns you at aircraft selection.", new AcceptableValueRange<float>(15f, 90f)));
        HmdFollowResponse = config.Bind("VR HUD", "Head Follow Response", 10f,
            new ConfigDescription("Response of head-following status text. Higher values follow faster; 0 locks directly to the head. World target markers stay aligned independently.",
                new AcceptableValueRange<float>(0f, 30f)));
        TargetDesignatorOvershoot = config.Bind(
            "General",
            "Target Designator Overshoot",
            1.2f,
            "How much the target designator should multiply rotation to make for easier high off boresight target designation. Set to 1.0 to disable");

        EnableNativeMenuUi = config.Bind(
            "Experimental",
            "Enable Native Menu UI",
            true,
            "Use NOVR's native VR menu UI for non-flight menus. Disable to fall back to the existing patched game UI.");

        NativeMenuScale = config.Bind(
            "Experimental",
            "Native Menu Scale",
            1.25f,
            "Size multiplier for NOVR's native VR menu UI. Values from 0.75 to 2.0 are supported.");

        NativeMenuDistance = config.Bind(
            "Experimental",
            "Native Menu Distance",
            3.0f,
            "Distance in meters from the headset when NOVR's native VR menu UI is opened or recentered. Values from 1.5 to 6.0 are supported.");

        NativeMenuHeightOffset = config.Bind(
            "Experimental",
            "Native Menu Height Offset",
            0.0f,
            "Vertical offset in meters applied when NOVR's native VR menu UI is opened or recentered. Values from -0.25 to 1.0 are supported.");

        // Binding can invoke callbacks or fail. Only expose a complete settings object.
        _instance = this;
    }
}
