using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace NOVR.Rendering;

// 0.35 reads this scale once when creating _VolumetricCloudTexture.
// Change only that stack value, never the shared quality preset. Cloud depth,
// shadows, ray distance, the weather model and other cameras stay untouched.
[HarmonyPatch]
internal static class CloudRenderScale
{
    internal static readonly bool Requested = Environment.GetEnvironmentVariable("NOVR_LIGHTER_CLOUDS") == "1";
    internal static int ReducedPasses { get; private set; }
    private static bool _failed;

    [HarmonyPrepare]
    private static bool Prepare() => Requested;

    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        var pass = typeof(VolumetricCloudFeature).GetNestedType("CloudPass", BindingFlags.NonPublic)
            ?? throw new MissingMemberException("VolumetricCloudFeature.CloudPass");
        return AccessTools.Method(pass, "RecordRenderGraph", new[] { typeof(RenderGraph), typeof(ContextContainer) })
            ?? throw new MissingMethodException("CloudPass.RecordRenderGraph");
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var count = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.opcode != OpCodes.Ldfld || instruction.operand is not FieldInfo field ||
                field.DeclaringType != typeof(VolumetricCloudQualitySettings) ||
                field.Name != nameof(VolumetricCloudQualitySettings.renderScale) || field.FieldType != typeof(float))
                continue;
            count++;
            yield return new CodeInstruction(OpCodes.Ldarg_2);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CloudRenderScale), nameof(Adjust)));
        }
        if (count != 1)
            throw new NotSupportedException("Unexpected volumetric cloud render scale access.");
    }

    private static float Adjust(float scale, ContextContainer frame)
    {
        if (_failed || !(scale > .125f && scale <= 1f) || GameManager.gameState != GameState.SinglePlayer)
            return scale;
        try
        {
            var data = frame.Get<UniversalCameraData>();
            if (data.renderType != CameraRenderType.Base || !data.xr.enabled || data.targetTexture != null ||
                data.camera == null || data.camera != APIBus.MainCamera)
                return scale;
            // Three quarters of each dimension, with an eighth-resolution floor.
            var reduced = Math.Max(.125f, scale * .75f);
            if (ReducedPasses++ == 0)
                Debug.Log($"[NOVR] Lighter single-player VR clouds active ({scale:F3} to {reduced:F3}).");
            return reduced;
        }
        catch (Exception e)
        {
            _failed = true;
            Debug.LogWarning("[NOVR] Restoring normal cloud resolution. " + e.Message);
            return scale;
        }
    }
}
