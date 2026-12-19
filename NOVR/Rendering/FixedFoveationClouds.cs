#if NOVR_UNITY6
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

internal sealed partial class FixedFoveationRuntime
{
    private bool _cloudAttempted, _cloudInstalled;
    private int _cloudFrame = -1, _cloudEye;
    private float _cloudX, _cloudY, _cloudInner, _cloudOuter;
    private UniversalCameraData? _cloudCamera;
    private ulong _previousCloudPairs;

    private string CloudStatus(NativeReport report, bool eyes)
    {
        var paired = report.cloudStereoFrames > _previousCloudPairs && report.lastCloudStereoFrame >= _modeSince &&
            report.lastCloudStereoFrame > _lastFallbackFrame && Time.frameCount - report.lastCloudStereoFrame <= 8;
        _previousCloudPairs = report.cloudStereoFrames;
        if (!eyes) return "Clouds · Enable eye tracking to use";
        if (GameManager.gameState != GameState.SinglePlayer) return "Clouds · Single-player only";
        if (!_cloudInstalled) return "Clouds · Unavailable";
        if (!paired && !string.IsNullOrEmpty(report.cloudReason) &&
            report.cloudReason != "scope-applied" && report.cloudReason != "not-initialized")
            return "Clouds · " + report.cloudReason;
        return paired && _confirmedTracking ? "Clouds · Both eyes confirmed" : "Clouds · Waiting for gaze and volumetric clouds";
    }

    private void InstallCloudHook()
    {
        _cloudAttempted = true;
        if (_native == null || !_native.SupportsClouds || _harmony == null) return;
        try
        {
            var pass = AccessTools.Inner(typeof(VolumetricCloudFeature), "CloudPass");
            var record = AccessTools.DeclaredMethod(pass, "RecordRenderGraph", new[] { typeof(RenderGraph), typeof(ContextContainer) });
            var execute = AccessTools.DeclaredMethod(pass, "ExecuteRaymarch");
            if (record == null || execute == null) throw new MissingMethodException("Cloud raymarch pass");
            _harmony.Patch(record, prefix: new HarmonyMethod(typeof(FixedFoveationRuntime), nameof(CloudCamera)));
            _harmony.Patch(execute, transpiler: new HarmonyMethod(typeof(FixedFoveationRuntime), nameof(WrapCloudDraw)));
            _cloudInstalled = true;
        }
        catch (Exception error) { StopClouds(error); }
    }

    private void StopClouds(Exception error)
    {
        _cloudInstalled = false;
        _cloudCamera = null;
        _cloudFrame = -1;
        Debug.LogWarning("[NOVR] Using normal cloud shading. " + error.Message);
    }

    // Associate the pass with its frame's actual URP camera data. A new graph
    // invalidates any previous eye, including skipped/offscreen camera graphs.
    private static void CloudCamera(ContextContainer __1)
    {
        var owner = _instance;
        if (owner == null || !owner._cloudInstalled) return;
        owner._cloudFrame = -1;
        owner._cloudCamera = null;
        if (owner._level == FixedFoveationLevel.Off || GameManager.gameState != GameState.SinglePlayer ||
            !ModConfiguration.Instance.FixedFoveation.GazeClouds.Value) return;
        try { owner._cloudCamera = __1.Get<UniversalCameraData>(); }
        catch (Exception error) { owner.StopClouds(error); }
    }

    // Only the raymarch triangle. Depth, weather simulation, haze, shadows
    // and the full-resolution composite are independent passes.
    private static IEnumerable<CodeInstruction> WrapCloudDraw(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var args = __originalMethod.GetParameters();
        if (__originalMethod.IsStatic || args.Length != 2 || args[0].ParameterType.IsValueType ||
            args[1].ParameterType != typeof(RasterGraphContext))
            throw new NotSupportedException("Unsupported cloud pass signature.");
        var texture = AccessTools.DeclaredField(args[0].ParameterType, "cloudTexture");
        if (texture?.FieldType != typeof(TextureHandle)) throw new NotSupportedException("Missing cloud target.");
        var draw = AccessTools.DeclaredMethod(typeof(RasterCommandBuffer), "DrawProcedural", new[] {
            typeof(Matrix4x4), typeof(Material), typeof(int), typeof(MeshTopology), typeof(int), typeof(int), typeof(MaterialPropertyBlock) });
        int count = 0;
        foreach (var instruction in instructions)
        {
            if (draw == null || !instruction.Calls(draw)) { yield return instruction; continue; }
            ++count;
            yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            yield return new CodeInstruction(OpCodes.Ldfld, texture);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(FixedFoveationRuntime), nameof(DrawCloud)));
        }
        if (count != 1) throw new NotSupportedException("Unsupported cloud raymarch draw count.");
    }

    private static void DrawCloud(RasterCommandBuffer cmd, Matrix4x4 matrix, Material material, int pass,
        MeshTopology topology, int vertices, int instances, MaterialPropertyBlock properties, TextureHandle texture)
    {
        var owner = _instance;
        var bridge = owner?._native;
        var packet = IntPtr.Zero;
        if (owner != null && owner._cloudInstalled && owner._alive && !owner._faulted && bridge != null &&
            owner._cloudFrame == Time.frameCount && owner._cloudCamera?.xr.multipassId == owner._cloudEye &&
            GameManager.gameState == GameState.SinglePlayer && topology == MeshTopology.Triangles && vertices == 3 && instances == 1)
        {
            owner._cloudFrame = -1;
            try
            {
                RTHandle handle = texture;
                var target = handle.rt;
                var size = handle.GetScaledSize(handle.rtHandleProperties.currentViewportSize);
                if (target != null && target.dimension == TextureDimension.Tex2D && target.volumeDepth == 1 &&
                    target.antiAliasing == 1 && size.x == target.width && size.y == target.height)
                    packet = bridge.AcquireCloudScope(size.x, size.y, owner._cloudEye, owner._cloudX, owner._cloudY,
                        owner._cloudInner, owner._cloudOuter);
                if (packet != IntPtr.Zero) cmd.IssuePluginEventAndData(bridge.Callback, bridge.BeginEvent, packet);
            }
            catch (Exception error)
            {
                if (packet != IntPtr.Zero) bridge.CancelScope(packet);
                packet = IntPtr.Zero;
                owner.StopClouds(error);
            }
        }
        try { cmd.DrawProcedural(matrix, material, pass, topology, vertices, instances, properties); }
        finally
        {
            if (packet != IntPtr.Zero)
            {
                try { cmd.IssuePluginEventAndData(bridge!.Callback, bridge.EndEvent, packet); }
                catch (Exception error)
                {
                    try { cmd.IssuePluginEventAndData(bridge!.Callback, bridge.ResetEvent, IntPtr.Zero); }
                    finally { owner!.Fail(error); }
                }
            }
        }
    }
}
#endif
