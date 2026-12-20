using HarmonyLib;
using NOVR.MotionControls;
using NOVR.VrUi;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace NOVR.VrCamera;

[DefaultExecutionOrder(-900)]
internal sealed class VrCameraZoom : MonoBehaviour
{
    private struct MidEyeSample
    {
        internal int CameraId;
        internal int Frame;
        internal float MidPx, MidPy, MidPz;
        internal float MidFx, MidFy, MidFz;
    }

    private static VrCameraZoom? _instance;
    private static readonly MidEyeSample[] MidCache = new MidEyeSample[4];
    private static int _midCacheNext;
    private static readonly Matrix4x4[] UnzoomedMainProj = new Matrix4x4[2];
    private static readonly int[] UnzoomedMainProjFrame = { -1, -1 };
    private static bool _readingTwinEye;
    private static float _nativeZoom = 1f;
    private static int _nativeZoomFrame = -1;

    internal static float CurrentFactor { get; private set; } = 1f;

    private void Awake()
    {
        _instance = this;
        ResetState();
    }

    private void OnDisable() => ResetState();

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;
        ResetState();
    }

    private static void ResetState()
    {
        CurrentFactor = 1f;
        _nativeZoom = 1f;
        _nativeZoomFrame = -1;
        UnzoomedMainProjFrame[0] = UnzoomedMainProjFrame[1] = -1;
        for (var i = 0; i < MidCache.Length; i++)
            MidCache[i] = default;
    }

    internal static void RecordNativeCockpitFov(float baseFovDegrees, float targetFovDegrees)
    {
        _nativeZoom = VrZoomMath.NativeMagnification(baseFovDegrees, targetFovDegrees);
        _nativeZoomFrame = Time.frameCount;
    }

    internal static bool TryGetUnzoomedMainProjection(int eye, out Matrix4x4 projection)
    {
        if (CurrentFactor > 1.001f && eye >= 0 && eye <= 1 && UnzoomedMainProjFrame[eye] == Time.frameCount)
        {
            projection = UnzoomedMainProj[eye];
            return true;
        }
        projection = default;
        return false;
    }

    private static bool CanZoom =>
        XRSettings.enabled &&
        (GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer) &&
        Time.timeScale > 0f &&
        !DynamicMap.mapMaximized &&
        !WristMenu.IsOpen &&
        !CockpitHudWidgets.Editing &&
        !CockpitLayout.Active &&
        (CursorManager.GetFlags() & (CursorFlags.GameMenu | CursorFlags.SelectionMenu | CursorFlags.Map)) == CursorFlags.None &&
        (GameManager.controlMapper == null || !GameManager.controlMapper.isOpen) &&
        CameraStateManager.cameraMode is CameraMode.cockpit or CameraMode.orbit or CameraMode.chase or CameraMode.tv or CameraMode.free;

    private void Update()
    {
        if (!CanZoom)
        {
            CurrentFactor = 1f;
            _nativeZoom = 1f;
            return;
        }

        var target = _nativeZoomFrame >= Time.frameCount - 1 ? _nativeZoom : 1f;
        if (ControllerActions.Instance?.ZoomHeld == true)
        {
            var holdZoom = Mathf.Clamp(
                ModConfiguration.Instance.VrZoomMagnification.Value,
                VrZoomMath.MinMagnification,
                VrZoomMath.MaxMagnification);
            target = Mathf.Max(target, holdZoom);
        }

        CurrentFactor = VrZoomMath.StepZoom(CurrentFactor, target, Time.unscaledDeltaTime);
    }

    private static bool IsTrackedStackCamera(Camera camera)
    {
        if (camera.targetTexture != null || camera.cameraType is not (CameraType.Game or CameraType.VR))
            return false;
        var main = APIBus.MainCamera;
        if (main == null)
            return false;
        return camera == main || camera == APIBus.CockpitHudCamera || PhysicalHudStereo.IsCamera(camera) || camera.transform.IsChildOf(main.transform);
    }

    private static VrZoomMath.Mat4 ToMat4(in Matrix4x4 matrix) => new()
    {
        M00 = matrix.m00, M01 = matrix.m01, M02 = matrix.m02, M03 = matrix.m03,
        M10 = matrix.m10, M11 = matrix.m11, M12 = matrix.m12, M13 = matrix.m13,
        M20 = matrix.m20, M21 = matrix.m21, M22 = matrix.m22, M23 = matrix.m23,
        M30 = matrix.m30, M31 = matrix.m31, M32 = matrix.m32, M33 = matrix.m33
    };

    private static void ComputeTwinMid(in Matrix4x4 leftView, in Matrix4x4 rightView, out MidEyeSample mid)
    {
        var left = ToMat4(leftView);
        var right = ToMat4(rightView);
        VrZoomMath.ExtractEyeWorldPose(left, out var lpx, out var lpy, out var lpz, out var lfx, out var lfy, out var lfz);
        VrZoomMath.ExtractEyeWorldPose(right, out var rpx, out var rpy, out var rpz, out var rfx, out var rfy, out var rfz);

        var fx = lfx + rfx;
        var fy = lfy + rfy;
        var fz = lfz + rfz;
        var fLen = Mathf.Sqrt(fx * fx + fy * fy + fz * fz);
        if (fLen > 1e-6f)
        {
            var inv = 1f / fLen;
            fx *= inv; fy *= inv; fz *= inv;
        }
        else
        {
            fx = lfx; fy = lfy; fz = lfz;
        }

        mid = new MidEyeSample
        {
            MidPx = 0.5f * (lpx + rpx),
            MidPy = 0.5f * (lpy + rpy),
            MidPz = 0.5f * (lpz + rpz),
            MidFx = fx,
            MidFy = fy,
            MidFz = fz
        };
    }

    private static MidEyeSample ResolveMidEye(ref XRDisplaySubsystem.XRRenderPass pass, Camera camera, in Matrix4x4 fallbackView)
    {
        var cameraId = camera.GetInstanceID();
        var frame = Time.frameCount;
        for (var i = 0; i < MidCache.Length; i++)
        {
            if (MidCache[i].CameraId == cameraId && MidCache[i].Frame == frame)
                return MidCache[i];
        }

        MidEyeSample sample = default;
        var resolved = false;
        _readingTwinEye = true;
        try
        {
            if (pass.GetRenderParameterCount() >= 2)
            {
                pass.GetRenderParameter(camera, 0, out var leftParam);
                pass.GetRenderParameter(camera, 1, out var rightParam);
                ComputeTwinMid(leftParam.view, rightParam.view, out sample);
                resolved = true;
            }
            else
            {
                var display = XRSystem.GetActiveDisplay();
                if (display != null && display.GetRenderPassCount() >= 2)
                {
                    display.GetRenderPass(0, out var pass0);
                    display.GetRenderPass(1, out var pass1);
                    if (pass0.GetRenderParameterCount() >= 1 && pass1.GetRenderParameterCount() >= 1)
                    {
                        pass0.GetRenderParameter(camera, 0, out var leftParam);
                        pass1.GetRenderParameter(camera, 0, out var rightParam);
                        ComputeTwinMid(leftParam.view, rightParam.view, out sample);
                        resolved = true;
                    }
                }
            }
        }
        finally
        {
            _readingTwinEye = false;
        }

        if (!resolved)
        {
            var single = ToMat4(fallbackView);
            VrZoomMath.ExtractEyeWorldPose(single, out var px, out var py, out var pz, out var fx, out var fy, out var fz);
            sample = new MidEyeSample { MidPx = px, MidPy = py, MidPz = pz, MidFx = fx, MidFy = fy, MidFz = fz };
        }

        sample.CameraId = cameraId;
        sample.Frame = frame;
        MidCache[_midCacheNext] = sample;
        _midCacheNext = (_midCacheNext + 1) % MidCache.Length;
        return sample;
    }

    [HarmonyPatch(typeof(XRDisplaySubsystem.XRRenderPass), nameof(XRDisplaySubsystem.XRRenderPass.GetRenderParameter))]
    private static class RenderParameterPatch
    {
        [HarmonyPostfix]
        private static void Postfix(
            ref XRDisplaySubsystem.XRRenderPass __instance,
            Camera camera,
            int renderParameterIndex,
            ref XRDisplaySubsystem.XRRenderParameter renderParameter)
        {
            if (_readingTwinEye || !XRSettings.enabled || camera == null || !IsTrackedStackCamera(camera))
                return;

#if NOVR_UNITY6
            XrPostProcessing.PrepareEye(ref renderParameter);
#endif
            if (camera == APIBus.MainCamera)
            {
                var eye = __instance.GetRenderParameterCount() > 1 ? renderParameterIndex : __instance.renderPassIndex;
                if (eye >= 0 && eye <= 1)
                {
                    UnzoomedMainProj[eye] = renderParameter.projection;
                    UnzoomedMainProjFrame[eye] = Time.frameCount;
                }
            }

            var zoom = CurrentFactor;
            if (zoom <= 1.001f)
                return;

            var mid = ResolveMidEye(ref __instance, camera, renderParameter.view);
            var eyeView = ToMat4(renderParameter.view);
            VrZoomMath.ScaleEyeViewBaseline(eyeView, mid.MidPx, mid.MidPy, mid.MidPz, zoom, out var scaledView);
            VrZoomMath.ZoomProjection(
                renderParameter.projection.m00, renderParameter.projection.m11,
                renderParameter.projection.m02, renderParameter.projection.m12,
                eyeView, mid.MidFx, mid.MidFy, mid.MidFz, zoom,
                out var zm00, out var zm11, out var zm02, out var zm12);

            renderParameter.view.m03 = scaledView.M03;
            renderParameter.view.m13 = scaledView.M13;
            renderParameter.view.m23 = scaledView.M23;
            renderParameter.projection.m00 = zm00;
            renderParameter.projection.m11 = zm11;
            renderParameter.projection.m02 = zm02;
            renderParameter.projection.m12 = zm12;
        }
    }

    [HarmonyPatch(typeof(XRDisplaySubsystem), nameof(XRDisplaySubsystem.GetCullingParameters))]
    private static class CullingParametersZoomPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Camera camera, ref ScriptableCullingParameters scriptableCullingParameters)
        {
            var zoom = CurrentFactor;
            if (zoom <= 1.001f || !XRSettings.enabled || camera == null || !IsTrackedStackCamera(camera))
                return;

            var stereoProj = scriptableCullingParameters.stereoProjectionMatrix;
            stereoProj.m00 *= zoom;
            stereoProj.m11 *= zoom;
            scriptableCullingParameters.stereoProjectionMatrix = stereoProj;
        }
    }
}
