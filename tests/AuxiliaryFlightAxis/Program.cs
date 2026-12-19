using System.Reflection;
using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.XR;

var passed = 0;
void Check(bool condition, string reason)
{
    if (!condition)
        throw new Exception(reason);
    passed++;
}
var postfix = typeof(PilotMotionInputPatch).GetNestedType("AuxiliaryThumbstick", BindingFlags.NonPublic)!
    .GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)!;
float Dispatch(Rewired.Player player, string action, float native)
{
    object[] args = { player, action, native };
    postfix.Invoke(null, args);
    return (float)args[2];
}
MotionFlightController Create(params object[] systems)
{
    var motion = new MotionFlightController();
    motion.Configure(new Aircraft { Components = systems });
    MotionFlightController.Instance = motion;
    return motion;
}

// No aircraft-name/capability whitelist: all native/custom consumers receive
// relative input. The native game retains position/automation ownership.
foreach (var systems in new[] { Array.Empty<object>(), new object[] { new DuctedFan() }, new object[] { new CustomAircraftSystem() } })
{
    var motion = Create(systems);
    Check(motion.AuxiliaryAxis == 1, "Any aircraft may receive Custom Axis 1 while its throttle is held.");
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .1f) == 1, "The actual postfix supplies the positive relative command.");
    motion.SetHand(-.8f);
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .1f) == -1, "The actual postfix supplies the negative relative command.");
    motion.SetHand(0);
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .43f) == .43f, "Returning to center preserves native/hardware input rather than forcing an absolute center.");
}

foreach (var wing in new SwingWingController[] { new SwingWingController(), new ModdedSwingWing() })
{
    var motion = Create(wing);
    Check(motion.AuxiliaryAxis == -1, "Forward thumbstick extends wings, including aircraft using a derived sweep component.");
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .1f) == -1, "Wing sweep inversion reaches the native command postfix.");
    motion.SetHand(-.8f);
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .1f) == 1, "Backward thumbstick sweeps wings aft.");
    motion.SetHand(0);
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", .43f) == .43f, "Centered wing-sweep thumbstick preserves hardware input.");
    foreach (var leftHanded in new[] { false, true })
    {
        motion.SetLeftHanded(leftHanded);
        motion.SetHand(.8f);
        Check(motion.AuxiliaryAxis == -1, "Forward always extends wings for either throttle hand.");
        motion.SetHand(-.8f);
        Check(motion.AuxiliaryAxis == 1, "Backward always sweeps the wings for either throttle hand.");
        motion.SetHand(.8f);
    }
    motion.Configure(new Aircraft { Components = new object[] { new DuctedFan() } });
    Check(motion.AuxiliaryAxis == 1, "Switching from swept wings to pusher fans clears inversion.");
}

foreach (var nozzle in new object[] { new TiltWingController(), new DuctedThrustSystem(), new SwivelDuctSystem(), new ModdedTiltWing() })
{
    var motion = Create(nozzle);
    var aircraft = new Aircraft { Components = new[] { nozzle }, Hover = true };
    motion.Configure(aircraft);
    Check(motion.AuxiliaryAxis == 0, "Existing nozzle/tiltwing auto-hover protection remains.");
    if (nozzle is TiltWingController tilt)
        Check(tilt.Automatic, "Blocked input cannot turn off automatic tilt.");
    aircraft.Hover = false;
    Check(motion.AuxiliaryAxis == 1, "Nozzle command resumes outside auto-hover.");
    if (nozzle is TiltWingController manual)
        Check(!manual.Automatic, "Deliberate tiltwing movement retains the existing manual takeover.");
    motion.SetHand(-.8f);
    Check(motion.AuxiliaryAxis == -1, "Nozzle and tiltwing negative commands retain their direction.");
    Check(aircraft.FlightAssist, "Auxiliary input never changes whole-aircraft flight assist.");
}

foreach (var system in new object[] { new DuctedFan(), new SwingWingController(), new CustomAircraftSystem() })
{
    var motion = Create(system);
    var aircraft = new Aircraft { Components = new[] { system }, Hover = true };
    motion.Configure(aircraft);
    var expected = system is SwingWingController ? -1f : 1f;
    Check(motion.AuxiliaryAxis == expected && aircraft.FlightAssist, "Non-nozzle auxiliary controls use native semantics rather than an unrelated nozzle hover restriction.");
}

var current = Create(new TiltWingController());
current.Configure(new Aircraft { Components = new object[] { new DuctedFan() }, Hover = true });
Check(current.AuxiliaryAxis == 1, "Aircraft replacement clears old nozzle restrictions.");
foreach (var leftHanded in new[] { false, true })
{
    current.SetLeftHanded(leftHanded);
    Check(current.AuxiliaryAxis == 1, "Either throttle hand can control pusher fans with the map visible.");
    Check(Dispatch(GameManager.playerInput, "Custom Axis 1", 0) == 1, "The held throttle routes both handedness profiles.");
}

foreach (var value in new[] { 0f, .3499f, -.3499f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
{
    current.SetHand(value);
    Check(current.AuxiliaryAxis == 0, "Neutral/invalid axes cannot issue a command.");
}
foreach (var value in new[] { .35f, -.35f, .7f, -.7f, 1f, -1f })
{
    current.SetHand(value);
    Check(current.AuxiliaryAxis == MathF.Sign(value), "A deliberate deflection supplies a relative step, preserving the native deadzone boundary.");
}
current.SetHand(.8f, valid: false);
Check(current.AuxiliaryAxis == 0, "Tracking loss blocks commands.");
current.SetHand(.8f, hasAxis: false);
Check(current.AuxiliaryAxis == 0, "Missing thumbstick capability blocks commands.");
current.SetHand(.8f);
current.ThrottleHeld = false;
Check(current.AuxiliaryAxis == 0, "Free-hand wheel use cannot move the aircraft auxiliary control.");
current.ThrottleHeld = true;
current.FlightActive = false;
Check(current.AuxiliaryAxis == 0, "Menus/layout/inactive cockpit context blocks commands.");
current.FlightActive = true;

Check(Dispatch(new Rewired.Player(), "Custom Axis 1", -.4f) == -.4f, "Other Rewired players are untouched.");
foreach (var name in new[] { "Throttle", "Pitch", "Custom Axis 2", "custom axis 1", "" })
    Check(Dispatch(GameManager.playerInput, name, -.4f) == -.4f, "Unrelated native actions are untouched.");
MotionFlightController.Instance = null;
Check(Dispatch(GameManager.playerInput, "Custom Axis 1", -.4f) == -.4f, "Disabled/missing VR controller preserves native input.");

// Outside view: the virtual handles are suspended and the thumbsticks fly.
var axes = typeof(PilotMotionInputPatch).GetNestedType("Axes", BindingFlags.NonPublic)!
    .GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)!;
var throttlePostfix = typeof(PilotMotionInputPatch).GetNestedType("Throttle", BindingFlags.NonPublic)!
    .GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)!;
var pilot = new Pilot();
ControlInputs Fly(float strength = 1)
{
    var inputs = new ControlInputs { pitch = .1f, roll = .1f, yaw = .1f };
    axes.Invoke(null, new object[] { pilot, inputs, strength });
    return inputs;
}
(float Command, float Simulated) Push(float command, bool collective = false, float strength = 1)
{
    var inputs = new ControlInputs { throttle = command };
    object[] args = { pilot, inputs, collective, strength, -9f };
    throttlePostfix.Invoke(null, args);
    return (inputs.throttle, (float)args[4]);
}
bool Near(float a, float b) => Math.Abs(a - b) < .0001f;

// 0.35 reads the mouse position back from the HUD before adding native axes.
var beforeAxes = typeof(PilotMotionInputPatch).GetNestedType("Axes", BindingFlags.NonPublic)!
    .GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action>();
var mousePrefix = typeof(PilotMotionInputPatch).GetNestedType("MouseStick", BindingFlags.NonPublic)!
    .GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!;
var offset = new Vector3(80, -40, 0);
Vector3 MoveMouse()
{
    object[] args = { offset };
    mousePrefix.Invoke(null, args);
    return (Vector3)args[0];
}
XRSettings.enabled = true;
Check(MoveMouse() == offset, "Before configuration is ready the mouse is untouched.");
var config = NOVR.ModConfiguration.Current = new();
config.MotionControls.Enabled.Value = true;
beforeAxes(); // Flight HUD not yet created.
var hud = SceneSingleton<FlightHud>.i = new FlightHud { virtualJoystickPos = null };
beforeAxes();
Check(hud.Writes == 0, "No HUD update while its indicator is missing.");
var indicator = hud.virtualJoystickPos = new() { localPosition = offset };
beforeAxes();
Check(hud.Writes == 1 && indicator.localPosition == Vector3.zero, "A stale mouse offset clears even during Free Look.");
beforeAxes();
Check(hud.Writes == 1, "A centered stick needs no extra HUD updates.");
MotionFlightController.Instance = current;
current.StickHeld = true;
current.Pitch = .75f;
current.Roll = -.45f;
Check(MoveMouse() == Vector3.zero && Fly() is { pitch: .75f, roll: -.45f, yaw: .1f },
    "An accidental mouse movement cannot draw a vector or replace a held stick.");
current.StickHeld = false;
Check(MoveMouse() == Vector3.zero && Fly() is { pitch: .1f, roll: .1f, yaw: .1f },
    "Releasing the stick leaves hardware axes available without reviving mouse steering.");
current.FlightActive = false;
Check(MoveMouse() == Vector3.zero, "Suspending the handles cannot accumulate a new offset.");
indicator.localPosition = offset;
config.MotionControls.Enabled.Value = false;
beforeAxes();
Check(MoveMouse() == offset && indicator.localPosition == offset, "Motion controls off restores native mouse flight.");
XRSettings.enabled = false;
config.MotionControls.Enabled.Value = true;
beforeAxes();
Check(MoveMouse() == offset && indicator.localPosition == offset, "Desktop play keeps the native mouse deflection.");
SceneSingleton<FlightHud>.i = null;
NOVR.ModConfiguration.Current = null;

// Reproduce 0.35's first-throttle check on a cold spawn.
var seed = typeof(PilotMotionInputPatch).GetNestedType("Throttle", BindingFlags.NonPublic)!
    .GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!;
var cold = MotionFlightController.Instance = new MotionFlightController();
float Seed(float command, bool collective = false, bool booted = false, float strength = 1)
{
    cold.Throttle = command;
    object[] args = { pilot, collective, strength, booted, -9f };
    seed.Invoke(null, args);
    return (float)args[4];
}
Check(Seed(0) == -9 && Seed(float.NaN) == -9 && Seed(.5f, booted: true) == -9 &&
      Seed(.5f, strength: .1f) == -9, "Idle, invalid, booted and G-LOC states do not trigger startup.");
cold.ThrottleHeld = false;
Check(Seed(.5f) == -9, "Hands off leaves the physical throttle in control of startup.");
cold.ThrottleHeld = true;
foreach (var negative in new[] { true, false })
foreach (var inverted in new[] { true, false })
{
    PlayerSettings.throttleUseNegative = negative;
    PlayerSettings.invertCollective = inverted;
    var raw = Seed(.3f, true);
    var native = negative ? .5f * (raw + 1f) : raw;
    Check(Near(inverted ? 1f - native : native, .3f), "Native boot observes the VR grip through the normal throttle conversion.");
}
PlayerSettings.throttleUseNegative = PlayerSettings.invertCollective = false;
var suspended = new MotionFlightController { FlightActive = false, StickHeld = true, ThrottleHeld = true, Pitch = -1, Roll = -1, Throttle = 1 };
MotionFlightController.Instance = suspended;
ExternalFlightInput.Active = ExternalFlightInput.Flying = true;
ExternalFlightInput.Pitch = .5f;
ExternalFlightInput.Roll = -.25f;
var flown = Fly();
Check(flown.pitch == .5f && flown.roll == -.25f && flown.yaw == .1f, "Outside view: thumbstick pitch and roll reach the game; the game's own yaw is never written.");
ExternalFlightInput.Flying = false;
flown = Fly();
Check(flown.pitch == .1f && flown.roll == .1f && flown.yaw == .1f, "An unarmed flight thumbstick leaves the native axes alone.");
ExternalFlightInput.Flying = true;
flown = Fly(.1f);
Check(flown.pitch == .1f && flown.roll == .1f && flown.yaw == .1f, "A blacked-out pilot gets no outside-view input.");
ExternalFlightInput.Active = false;
flown = Fly();
Check(flown.pitch == .1f && flown.roll == .1f && flown.yaw == .1f, "Without outside-view flight the native axes are untouched.");
ExternalFlightInput.Active = true;
suspended.FlightActive = true;
flown = Fly();
Check(flown.pitch == -1 && flown.roll == -1, "A held virtual stick in the cockpit always outranks the thumbsticks.");
suspended.FlightActive = false;

// The outside view is not a second cockpit: it never writes the throttle.
ExternalFlightInput.Active = ExternalFlightInput.Flying = true;
foreach (var collective in new[] { false, true })
{
    var pushed = Push(.4f, collective);
    Check(pushed.Command == .4f && pushed.Simulated == -9f, "Outside view leaves the game's throttle command and accumulator untouched.");
}
suspended.FlightActive = true;
suspended.Throttle = .8f;
var held = Push(.4f);
Check(Near(held.Command, .8f) && Near(held.Simulated, .8f), "Back in the cockpit a held virtual throttle commands as before.");

// Autopilot / flight-control postfix priority ordering and downstream autothrottle sync.
var downstreamPostfix = typeof(PilotMotionInputPatch).GetNestedType("DownstreamThrottle", BindingFlags.NonPublic)!
    .GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)!;
Check(axes.GetCustomAttribute<HarmonyLib.HarmonyPriority>()?.Priority == HarmonyLib.Priority.High,
    "Axes postfix runs at Priority.High ahead of normal-priority autopilot postfixes.");
Check(throttlePostfix.GetCustomAttribute<HarmonyLib.HarmonyPriority>()?.Priority == HarmonyLib.Priority.High,
    "Throttle postfix runs at Priority.High ahead of normal-priority autothrottle postfixes.");
Check(downstreamPostfix.GetCustomAttribute<HarmonyLib.HarmonyPriority>()?.Priority == HarmonyLib.Priority.Last,
    "DownstreamThrottle postfix runs at Priority.Last after autothrottle postfixes.");

suspended.ThrottleHeld = false;
var apInputs = new ControlInputs { throttle = .25f };
object[] preArgs = { pilot, apInputs, false, 1f, .25f };
throttlePostfix.Invoke(null, preArgs);
Check(Near(suspended.LastObservedThrottle, .25f) && Near((float)preArgs[4], .25f),
    "Unheld throttle first observes the native throttle command.");
// Simulate normal-priority autothrottle postfix setting throttle = 0.72f without updating simulatedThrottle.
apInputs.throttle = .72f;
downstreamPostfix.Invoke(null, preArgs);
Check(Near(suspended.LastObservedThrottle, .72f) && Near((float)preArgs[4], .72f),
    "Downstream autothrottle command is observed and synced to simulatedThrottle when throttle is unheld.");

// When no downstream mod changes throttle, simulatedThrottle retains whatever the game set.
var unchangedInputs = new ControlInputs { throttle = .35f };
object[] unchangedArgs = { pilot, unchangedInputs, false, 1f, -5f };
throttlePostfix.Invoke(null, unchangedArgs);
downstreamPostfix.Invoke(null, unchangedArgs);
Check(Near(suspended.LastObservedThrottle, .35f) && (float)unchangedArgs[4] == -5f,
    "When no downstream postfix alters throttle, simulatedThrottle is left untouched.");

// When virtual throttle IS held, pilot grip remains authoritative over simulatedThrottle.
suspended.ThrottleHeld = true;
suspended.Throttle = .6f;
var heldInputs = new ControlInputs { throttle = .25f };
object[] heldArgs = { pilot, heldInputs, false, 1f, 0f };
throttlePostfix.Invoke(null, heldArgs);
heldInputs.throttle = .9f;
downstreamPostfix.Invoke(null, heldArgs);
Check(Near(suspended.LastObservedThrottle, .6f) && Near((float)heldArgs[4], .6f),
    "Held virtual throttle does not adopt downstream autothrottle overwrites.");

suspended.FlightActive = false;
ExternalFlightInput.Active = ExternalFlightInput.Flying = false;
MotionFlightController.Instance = null;

Console.WriteLine($"PASS {passed} source-linked auxiliary-axis checks (controller/game boundaries doubled; no native physics/headset).");
