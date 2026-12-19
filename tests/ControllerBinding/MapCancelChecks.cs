using BepInEx.Configuration;
using NOVR.MotionControls;
using NOVR.VrCamera;
using NOVR.VrUi;
using NuclearOption.MissionEditorScripts;
using UnityEngine;

internal static partial class ActionChecks
{
    // Exercise the actual layouts without rebinding a single action in isolation.
    internal static void MapCancelChecks(Action<bool, string> check, Func<string, ConfigFile> config)
    {
        TrackedControllers.Left = TrackedControllers.Right = ControllerHardwareProfile.Touch;
        var local = GameManager.playerInput;
        var remote = new Rewired.Player();
        foreach (var mirror in new[] { false, true })
        foreach (var preset in new[] { TouchLayout.Classic, TouchLayout.Compact })
        {
            var compact = preset == TouchLayout.Compact;
            var prefix = $"{preset} stick left={mirror} ";
            var f = new Fixture(config("combined-" + preset + mirror), ControllerActionId.Guns, true, ControllerBindingProfile.Touch, mirror);
            var map = SceneSingleton<DynamicMap>.i = new();
            SceneSingleton<CameraStateManager>.i = new();
            SceneSingleton<GameplayUI>.i = new();
            SceneSingleton<MapOptions>.i = new();
            SceneSingleton<RadialMenuMain>.i = null;
            f.Hud.aircraft = GameManager.Aircraft!;
            f.Bindings.ApplyTouchPreset(preset);
            var controls = MotionFlightController.Instance;
            DynamicMap.AllowedToOpen = true;
            var hand = mirror ? 0 : 1;
            void Step(float time, bool trigger = false, bool primary = false, bool secondary = false,
                bool otherSecondary = false, bool valid = true, bool dropSecondary = false)
            {
                Time.unscaledTime = time;
                Time.frameCount++;
                CursorManager.Flags = DynamicMap.mapMaximized ? CursorFlags.Map : CursorFlags.None;
                TrackedControllers.Samples[hand] = new ControllerSample
                {
                    Device = hand, Valid = valid, Primary = primary, Secondary = secondary, Trigger = trigger ? 1 : 0,
                    UnavailableButtons = dropSecondary ? 1 << (int)ControllerButton.Secondary : 0
                };
                TrackedControllers.Samples[1 - hand] = new ControllerSample
                {
                    Device = 1 - hand, Valid = valid, Secondary = otherSecondary,
                    UnavailableButtons = dropSecondary ? 1 << (int)ControllerButton.Secondary : 0
                };
                f.Invoke("Update");
            }
            void MapKey(float time, bool trigger = false) => Step(time, trigger, primary: compact, secondary: !compact);
            void Cancel(float time, bool valid = true) => Step(time, secondary: compact, otherSecondary: !compact, valid: valid);
            bool Tap() => LocalActionInput.Up(local, "Cancel");
            bool Hold(float delay = .25f) => LocalActionInput.TimedDown(local, "Cancel", delay);
            Step(0);
            Step(.1f, trigger: true);
            check(LocalActionInput.Held(local, "Fire") && f.Actions.FireSelectedHeld == compact &&
                f.Actions.GunsHeld == !compact && !f.Actions.WeaponReleaseHeld, prefix + "trigger routes to exactly one firing mode");
            Step(.2f);
            if (!compact)
            {
                Step(.25f, primary: true);
                check(!DynamicMap.mapMaximized && f.Actions.WeaponReleaseHeld, prefix + "A/X releases ordnance while gripped");
                Step(.3f);
                Step(.4f, secondary: true);
                Step(.45f);
                check(!DynamicMap.mapMaximized && Tap(), prefix + "B/Y cancels while gripped");
                controls.StickHeld = false;
            }
            Step(.5f);
            MapKey(.6f);
            check(DynamicMap.mapMaximized && !controls.StickHeld && !controls.ThrottleHeld &&
                map.Opens == 1 && !LocalActionInput.Held(local, "Fire"), prefix + "map shortcut releases handles and blocks fire");
            MapKey(.7f);
            Step(.8f);
            check(map.Closes == 0 && !Tap() && !Hold(), prefix + "opening press consumed");
            check(f.Bindings.AllowPrimaryOrder != compact, prefix + "only Classic has the primary order alias");
            var pulses = InteractionHaptics.Pulses;
            Cancel(1);
            check(ControllerActions.MapCancelAvailable && !Hold() && !f.Actions.HasCurrentSample, prefix + "cancel independent of flight adapter");
            Step(1.05f);
            check(!LocalActionInput.Up(remote, "Cancel") && !Hold() && Tap() && !LocalActionInput.Up(local, "Next Weapon"),
                prefix + "map tap only cancels for local player");
            check(!Tap() && InteractionHaptics.Pulses == pulses + 1 &&
                InteractionHaptics.Hand == (compact ? hand : 1 - hand), prefix + "one haptic on the correct controller");
            var tapStrength = InteractionHaptics.Strength;
            Cancel(2);
            Cancel(2.24f);
            check(!Hold(), prefix + "native threshold respected");
            Cancel(2.25f);
            check(!LocalActionInput.TimedDown(remote, "Cancel", .25f) && Hold(), prefix + "clear at threshold");
            check(!Hold() && InteractionHaptics.Pulses == pulses + 2 &&
                InteractionHaptics.Strength > tapStrength, prefix + "hold confirms once with a stronger pulse");
            Cancel(2.5f);
            check(!Hold(), prefix + "hold cannot retrigger");
            Step(2.6f);
            check(!Tap(), prefix + "hold consumes tap");
            Cancel(3); Cancel(3.25f);
            local.Physical = true;
            check(Hold(), prefix + "coincident hardware input is preserved");
            local.Physical = false;
            Step(3.3f);
            check(!Tap(), prefix + "coincident clear consumes tap");
            foreach (var reason in new[] { "tracking", "text", "targets", "aircraft", "combat", "wheel", "wrist", "disabled", "command" })
            {
                Step(4);
                Cancel(4.01f);
                switch (reason)
                {
                    case "text": InputFieldChecker.InsideInputField = true; break;
                    case "targets": f.Hud.HasTargets = false; break;
                    case "aircraft": f.Hud.aircraft = new(); break;
                    case "combat": f.Bindings.CombatEnabled.Value = false; break;
                    case "wheel": NativeHandOptionWheel.IsOpen = true; break;
                    case "command": map.Commanding = true; break;
                    case "wrist": WristMenu.IsOpen = true; break;
                    case "disabled": GameManager.Aircraft!.disabled = true; break;
                }
                Cancel(4.3f, reason != "tracking");
                check(!ControllerActions.MapCancelAvailable && !Tap() && !Hold(), prefix + reason + " loss cancels input");
                InputFieldChecker.InsideInputField = NativeHandOptionWheel.IsOpen = WristMenu.IsOpen = GameManager.Aircraft!.disabled = map.Commanding = false;
                f.Hud.aircraft = GameManager.Aircraft;
                f.Hud.HasTargets = f.Bindings.CombatEnabled.Value = true;
                Cancel(4.6f);
                check(!Hold(), prefix + reason + " recovery requires neutral");
                Step(4.7f);
                check(!Tap(), prefix + reason + " interrupted press cannot release");
            }
            Cancel(4.8f);
            Step(4.81f, dropSecondary: true);
            check(!Tap(), prefix + "disappearing button is not a release");
            Cancel(4.82f);
            Step(4.83f);
            check(!Tap(), prefix + "button recovery while pressed cannot inject a tap");
            Cancel(4.84f);
            Step(4.85f);
            check(Tap(), prefix + "fresh press after restoring a button path");
            Step(5, trigger: true);
            MapKey(5.1f, trigger: true);
            check(!DynamicMap.mapMaximized && map.Closes == 1 && !Tap(), prefix + "close has no extra action");
            controls.StickHeld = true;
            MapKey(5.2f, trigger: true);
            check(!LocalActionInput.Held(local, "Fire") && !DynamicMap.mapMaximized, prefix + "held trigger and map button do not transfer");
            Step(5.3f);
            check(!Tap(), prefix + "closing B cannot cancel on release");
            Step(5.4f, trigger: true);
            check(LocalActionInput.Held(local, "Fire"), prefix + "fresh trigger works after regrip");
            Step(5.5f);
            PilotView.External = PilotView.CanGoCockpit = ExternalFlightInput.Active = true;
            CameraStateManager.cameraMode = CameraMode.external;
            Step(6);
            Step(6.1f, secondary: true);
            check(PilotView.CockpitRequests == 1 && map.Opens == 1, prefix + "outside return has priority");
        }
    }
}
