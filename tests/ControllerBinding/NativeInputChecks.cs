using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NOVR.MotionControls;
using UnityEngine;

internal static partial class ActionChecks
{
    private static void NativeInputChecks(Action<bool, string> check, Func<ControllerActionId, Fixture> start)
    {
        // Exercise the same overloads and branch order as the three 0.35 consumers.
        var player = GameManager.playerInput;
        var foreign = new Rewired.Player();
        foreach (var method in typeof(Rewired.Player).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            var patch = new CodeInstruction(OpCodes.Callvirt, method);
            var unchanged = method.GetParameters().Length == 3;
            var result = LocalActionPatches.Rewrite(new[] { patch, new CodeInstruction(OpCodes.Callvirt,
                typeof(Rewired.Player).GetMethod("GetButton")!) }).First();
            var replacement = (MethodInfo)result.operand;
            check(ReferenceEquals(result, patch) && (unchanged
                ? result.opcode == OpCodes.Callvirt && replacement == method
                : result.opcode == OpCodes.Call && replacement.IsStatic &&
                  replacement.DeclaringType == typeof(LocalActionInput) && replacement.ReturnType == method.ReturnType &&
                  replacement.GetParameters().Select(x => x.ParameterType).SequenceEqual(
                      method.GetParameters().Select(x => x.ParameterType).Prepend(typeof(Rewired.Player)))),
                method + " maintains the IL stack and leaves unused overloads alone");
        }

        foreach (var (binding, name) in new[] { (ControllerActionId.SelectTarget, "Select"), (ControllerActionId.UnlockTarget, "Cancel") })
        {
            var f = start(binding);
            int holds = 0, taps = 0;
            void Step(bool down, float at, float delay = .25f)
            {
                f.Tick(down, at);
                if (LocalActionInput.TimedDown(player, name, delay))
                    holds++;
                else if (LocalActionInput.Up(player, name))
                    taps++;
            }
            Step(false, 0); Step(true, .5f); Step(false, .6f);
            check(taps == 1 && holds == 0 && !LocalActionInput.Up(foreign, name), name + " taps only the local pilot");
            Step(true, 1); Step(true, 1.25f); Step(true, 1.3f); Step(false, 1.4f);
            check(taps == 1 && holds == 1, name + " holds once at the exact threshold without an extra release tap");
            Step(true, 2); f.Valid = false; Step(false, 2.01f); f.Valid = true; Step(false, 2.1f);
            check(taps == 1 && holds == 1, name + " tracking loss cancels without a tap");
            Step(true, 3, 0); Step(false, 3.01f, 0);
            check(taps == 1 && holds == 2, name + " zero hold delay still acts once");
        }

        var weapon = start(ControllerActionId.NextWeapon);
        bool Cycle() => LocalActionInput.Up(player, "Next Weapon") && !LocalActionInput.TimedUp(player, "Next Weapon", .25f);
        weapon.Tick(false); weapon.Tick(true, 1); weapon.Tick(false, 1.1f);
        check(Cycle(), "A short weapon tap cycles");
        weapon.Tick(true, 2); weapon.Tick(false, 2.25f);
        check(!Cycle(), "A long weapon release cannot cycle");
        weapon.Actions.QueueWristAction(NativeControllerAction.NextWeapon);
        weapon.Tick(false);
        check(Cycle(), "A wrist weapon cycle takes the native short-release path");

        foreach (var (action, name) in new[] { (NativeControllerAction.ToggleEngine, "Toggle Engine"),
            (NativeControllerAction.Radar, "Radar"), (NativeControllerAction.NavLights, "Nav Lights"),
            (NativeControllerAction.Gear, "Gear"), (NativeControllerAction.Eject, "Eject"),
            (NativeControllerAction.NextCountermeasure, "Next Countermeasure") })
        {
            weapon.Actions.QueueWristAction(action);
            check(!LocalActionInput.Down(player, name), name + " waits for the next frame");
            weapon.Tick(false);
            check(LocalActionInput.Down(player, name) && !LocalActionInput.Up(player, name) &&
                  !LocalActionInput.Down(foreign, name), name + " is a local down edge");
            weapon.Tick(false);
            check(!LocalActionInput.Down(player, name), name + " does not replay");
        }
        var cm = start(ControllerActionId.NextCountermeasure);
        cm.Tick(false); cm.Tick(true); cm.Tick(false);
        check(LocalActionInput.Down(player, "Next Countermeasure"), "Grip cycle maps the release to the game's down edge");
        foreach (var hover in new[] { true, false })
        {
            cm.Actions.QueueWristAction(hover ? NativeControllerAction.AutoHover : NativeControllerAction.FlightAssist);
            cm.Tick(false);
            check(LocalActionInput.Down(player, "Flight Assist") &&
                  LocalActionInput.TimedDown(player, "Flight Assist", .25f) == hover &&
                  LocalActionInput.Up(player, "Flight Assist") != hover,
                "Native hover and pitch limiter branches stay mutually exclusive");
        }

        var guns = start(ControllerActionId.Guns);
        guns.Tick(false); guns.Tick(true);
        var plane = GameManager.Aircraft!;
        var gun = new WeaponStation { WeaponInfo = new() { gun = true } };
        var cargo = new WeaponStation();
        plane.weaponStations.AddRange(new[] { gun, cargo });
        plane.weaponManager.currentWeaponStation = cargo;
        var prefix = typeof(SeparateWeaponControls).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static)!;
        bool FireSelected() => (bool)prefix.Invoke(null, new object[] { plane.weaponManager, new List<Unit>() })!;
        check(LocalActionInput.Held(player, "Fire") && !LocalActionInput.Held(foreign, "Fire") &&
              !FireSelected() && gun.Shots == 1 && cargo.Shots == 0, "Guns cannot deploy selected cargo");
        gun.Safe = true;
        check(!FireSelected() && gun.Shots == 1, "Station safety blocks a split shot");
        player.Physical = true;
        check(FireSelected() && LocalActionInput.Held(player, "Fire"), "Physical fire always retains the original path");
        player.Physical = false;
        DynamicMap.mapMaximized = true;
        check(!LocalActionInput.Held(player, "Fire"), "A newly opened map blocks stale flight actions");
        DynamicMap.mapMaximized = false;
        GameManager.Aircraft = new();
        check(!LocalActionInput.Held(player, "Fire"), "Aircraft changes invalidate the sample immediately");
        GameManager.Aircraft = plane;
        Time.frameCount++;
        check(!LocalActionInput.Held(player, "Fire"), "No last-frame input while waiting for the next sample");

        var release = start(ControllerActionId.WeaponRelease);
        GameManager.Aircraft = plane;
        release.Tick(false); release.Tick(true);
        check(FireSelected(), "Weapon release lets native cargo deployment run");
        plane.weaponManager.currentWeaponStation = gun;
        check(!FireSelected(), "Weapon release cannot fire a selected gun");
    }
}
