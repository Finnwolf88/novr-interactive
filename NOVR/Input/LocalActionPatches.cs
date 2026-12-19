using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Rewired;

namespace NOVR.MotionControls;

internal static class LocalActionPatches
{
    // The replacement has an explicit Player argument in place of the
    // instance receiver. Mutate the call only, preserving labels and blocks.
    private static readonly Dictionary<MethodInfo, MethodInfo> Calls = new()
    {
        [Query(nameof(Player.GetButton))] = Adapter(nameof(LocalActionInput.Held)),
        [Query(nameof(Player.GetButtonDown))] = Adapter(nameof(LocalActionInput.Down)),
        [Query(nameof(Player.GetButtonUp))] = Adapter(nameof(LocalActionInput.Up)),
        [Query(nameof(Player.GetButtonTimedPressDown), true)] = Adapter(nameof(LocalActionInput.TimedDown)),
        [Query(nameof(Player.GetButtonTimedPressUp), true)] = Adapter(nameof(LocalActionInput.TimedUp))
    };

    private static MethodInfo Query(string name, bool timed = false) =>
        typeof(Player).GetMethod(name, timed ? new[] { typeof(string), typeof(float) } : new[] { typeof(string) })
        ?? throw new MissingMethodException(typeof(Player).FullName, name);
    private static MethodInfo Adapter(string name) =>
        typeof(LocalActionInput).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new MissingMethodException(typeof(LocalActionInput).FullName, name);

    internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
    {
        var any = false;
        foreach (var instruction in instructions)
        {
            if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call) &&
                instruction.operand is MethodInfo method && Calls.TryGetValue(method, out var replacement))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                any = true;
            }
            yield return instruction;
        }
        if (!any)
            throw new InvalidOperationException("Missing Nuclear Option 0.35 action queries");
    }

    [HarmonyPatch(typeof(PilotPlayerState), "PlayerControls")]
    private static class PilotControls
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => Rewrite(instructions);
    }

    [HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    private static class TargetSelection
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => Rewrite(instructions);
    }

    [HarmonyPatch(typeof(ExtraUiInput), "Update")]
    private static class TargetCancellation
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => Rewrite(instructions);
    }
}
