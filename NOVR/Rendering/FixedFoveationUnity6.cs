#if NOVR_UNITY6
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace NOVR.Rendering;

internal sealed partial class FixedFoveationRuntime
{
    internal static bool WindowsRenderer => Application.platform == RuntimePlatform.WindowsPlayer &&
        SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11;

    // Probe the driver on first use, never during a normal full-rate startup.
    private bool _probeRequested;
    private ulong _previousPairs;
    private int _lastFallbackFrame = -1, _modeSince = -1;
    private bool _confirmedTracking;
    partial void ClearPairConfirmation()
    {
        _modeSince = Time.frameCount;
        _confirmedTracking = false;
        _cloudFrame = -1;
    }

    internal static void RequestProbe()
    {
        if (_instance != null) _instance._probeRequested = true;
    }

    internal static void FollowEyes(bool enabled)
    {
        if (enabled && !IsAvailable) return;
        if (enabled && ModConfiguration.Instance.FixedFoveation.RequestedLevel == FixedFoveationLevel.Off)
            SetLevel((int)FixedFoveationLevel.Balanced);
        SetEyeTracking(enabled);
    }

    internal static string TrackingLine
    {
        get
        {
            var instance = _instance;
            if (instance == null || !IsAvailable || instance._level == FixedFoveationLevel.Off) return "";
            if (!ModConfiguration.Instance.FixedFoveation.UseEyeTracking.Value) return "Fixed center";
            if (!instance.TryGetRecentGazeState(out var state) ||
                state != UnityEngine.XR.OpenXR.NovrEyeGazeReadState.Tracked)
                return EyeTrackingStatus;
            return instance._confirmedTracking && instance._eyeGazeFrame[0] == instance._eyeGazeFrame[1] &&
                instance._lastFallbackFrame < instance._eyeGazeFrame[0]
                ? "Eye tracking active in both eyes" : "Gaze detected · Waiting for both eye draws";
        }
    }

    private bool ConfirmPair(NativeReport report, bool both)
    {
        bool confirmed = both && report.stereoFrames > _previousPairs &&
            report.lastStereoFrame >= _modeSince && Time.frameCount - report.lastStereoFrame <= 8;
        _previousPairs = report.stereoFrames;
        _confirmedTracking = confirmed && report.lastStereoFrame > _lastFallbackFrame;
        return confirmed;
    }

    // Unity 6 records and executes the render graph separately. Bracket only
    // the actual world renderer list, in the command buffer URP already owns.
    // No extra graph passes, target switches, readbacks or per-camera resets.
    private void InstallOpaqueHook()
    {
        var execute = AccessTools.DeclaredMethod(typeof(DrawObjectsPass), "ExecutePass") ??
            throw new MissingMethodException("Unsupported URP geometry pass.");
        _harmony = new Harmony("silentheron.novr.fixed-foveation");
        _harmony.Patch(execute, transpiler: new HarmonyMethod(typeof(FixedFoveationRuntime), nameof(WrapOpaqueDraw)));
    }

    private static IEnumerable<CodeInstruction> WrapOpaqueDraw(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var args = __originalMethod.GetParameters();
        if (!__originalMethod.IsStatic || args.Length != 5 || args[0].ParameterType != typeof(RasterCommandBuffer) ||
            args[1].ParameterType.IsValueType || args[2].ParameterType != typeof(RendererList) ||
            args[3].ParameterType != typeof(RendererList) || args[4].ParameterType != typeof(bool))
            throw new NotSupportedException("Unsupported URP draw signature.");
        var camera = AccessTools.DeclaredField(args[1].ParameterType, "cameraData");
        var opaque = AccessTools.DeclaredField(args[1].ParameterType, "isOpaque");
        if (camera?.FieldType != typeof(UniversalCameraData) || opaque?.FieldType != typeof(bool))
            throw new NotSupportedException("Unsupported URP draw data.");
        var draw = AccessTools.DeclaredMethod(typeof(RasterCommandBuffer), "DrawRendererList", new[] { typeof(RendererList) });
        int count = 0;
        foreach (var instruction in instructions)
        {
            if (draw == null || !instruction.Calls(draw)) { yield return instruction; continue; }
            count++;
            // The original command buffer and list are already on the stack.
            yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            yield return new CodeInstruction(OpCodes.Ldfld, camera);
            yield return new CodeInstruction(OpCodes.Ldarg_1);
            yield return new CodeInstruction(OpCodes.Ldfld, opaque);
            yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)4);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(FixedFoveationRuntime), nameof(Draw)));
        }
        if (count != 1) throw new NotSupportedException("Unsupported URP renderer list count.");
    }

    private static void Draw(RasterCommandBuffer cmd, RendererList list, UniversalCameraData data, bool opaque, bool flipped)
    {
        var owner = _instance;
        var bridge = owner?._native;
        if (!opaque || owner == null || bridge == null || !owner._alive || owner._faulted || !owner._available ||
            (owner._level == FixedFoveationLevel.Off && !owner._diagnostics))
        {
            cmd.DrawRendererList(list);
            return;
        }
        var packet = IntPtr.Zero;
        try
        {
            packet = owner.PrepareScope(data, flipped);
            if (packet != IntPtr.Zero) cmd.IssuePluginEventAndData(bridge.Callback, bridge.BeginEvent, packet);
        }
        catch (Exception error)
        {
            if (packet != IntPtr.Zero) bridge.CancelScope(packet);
            packet = IntPtr.Zero;
            owner.Fail(error);
        }
        try { cmd.DrawRendererList(list); }
        finally
        {
            if (packet != IntPtr.Zero)
            {
                try { cmd.IssuePluginEventAndData(bridge.Callback, bridge.EndEvent, packet); }
                catch (Exception error)
                {
                    // Reset in the same queue as Begin even if its submission
                    // hasn't reached the render thread when Fail disarms VRS.
                    try { cmd.IssuePluginEventAndData(bridge.Callback, bridge.ResetEvent, IntPtr.Zero); }
                    finally { owner.Fail(error); }
                }
            }
        }
    }

    private IntPtr PrepareScope(UniversalCameraData data, bool flipped)
    {
        var camera = data.camera;
        if (camera == null || camera != APIBus.MainCamera || data.renderType != CameraRenderType.Base)
            return IntPtr.Zero;
        var xr = data.xr;
        var eye = xr.multipassId;
        var target = data.cameraTargetDescriptor;
        var viewport = xr.enabled ? xr.GetViewport(0) : default;
        var cockpit = CameraStateManager.cameraMode == CameraMode.cockpit &&
            GameManager.GetLocalAircraft(out var aircraft) && aircraft != null;
        var reason = FixedFoveationCameraPolicy.Reject(cockpit, camera.targetTexture != null || camera.cameraType != CameraType.Game,
            xr.enabled, xr.singlePassEnabled, true, true, xr.viewCount, eye,
            target.dimension == TextureDimension.Tex2D, target.volumeDepth, target.width, target.height,
            target.msaaSamples, viewport.x, viewport.y, viewport.width, viewport.height,
            xr.supportsFoveatedRendering || xr.foveatedRenderingInfo != IntPtr.Zero);
        if (reason != null) { _cameraReason = reason; return IntPtr.Zero; }

        if (!VrCamera.VrCameraZoom.TryGetUnzoomedMainProjection(eye, out var projection))
        {
            if (VrCamera.VrCameraZoom.CurrentFactor > 1.001f)
            { _cameraReason = "Waiting for the original zoom projection."; return IntPtr.Zero; }
            projection = xr.GetProjMatrix(0);
        }
        var settings = ModConfiguration.Instance.FixedFoveation;
        var useEyes = _level != FixedFoveationLevel.Off && settings.UseEyeTracking.Value;
        if (!ResolveCenter(camera, useEyes ? xr.GetViewMatrix(0) : default, projection, eye,
            target.width, target.height, flipped, out var x, out var y))
        { _cameraReason = "Unsupported eye projection."; return IntPtr.Zero; }

        var level = _level == FixedFoveationLevel.Off ? FixedFoveationLevel.Mild : RenderLevelForEye(eye);
        bool tracked = useEyes && _eyeGazeFrame[eye] == Time.frameCount &&
            _eyeGazeState[eye] == UnityEngine.XR.OpenXR.NovrEyeGazeReadState.Tracked && level == _level;
        if (!tracked)
        {
            _lastFallbackFrame = Time.frameCount;
            _confirmedTracking = false;
        }
        FixedFoveationPolicy.ScopeRadii(level, settings.RequestedCenterScale, useEyes, tracked, out var inner, out var outer);
        var packet = _native!.AcquireScope(target.width, target.height, target.msaaSamples, eye, x, y, level, inner, outer);
        // Retain only this eye's center until its cloud draw in this same graph.
        if (_cloudInstalled && ReferenceEquals(data, _cloudCamera))
        {
            _cloudFrame = tracked && packet != IntPtr.Zero ? Time.frameCount : -1;
            _cloudEye = eye;
            _cloudX = x;
            _cloudY = flipped == SystemInfo.graphicsUVStartsAtTop ? y : 1f - y;
            // The raymarch target is already downsampled. Protect a wider
            // center and never request 4x4 shading here, even on Maximum.
            _cloudInner = Math.Max(.45f, inner);
            _cloudOuter = Math.Max(.72f, outer);
        }
        _cameraReason = packet == IntPtr.Zero ? "Waiting for an available render scope." : "Waiting for both eye draws.";
        return packet;
    }

    private void IssueImmediate(int eventId, IntPtr packet)
    {
        if (_native == null) return;
        var command = CommandBufferPool.Get("NOVR foveation lifecycle");
        try
        {
            command.IssuePluginEventAndData(_native.Callback, eventId, packet);
            Graphics.ExecuteCommandBuffer(command);
        }
        finally { CommandBufferPool.Release(command); }
    }
}
#endif
