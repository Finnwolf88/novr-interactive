using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;
using UnityEngine.XR;

namespace NOVR.Rendering;

// Vulkan VRS on the game's main opaque geometry only. This stays separate
// from the LinuxXR display provider's optional gaze input. No global state.
internal sealed class LinuxGazeShading : MonoBehaviour
{
    private const string PatchId = "silentheron.novr.linux-gaze-shading";
    private static LinuxGazeShading? _active;
    private readonly Eye[] _eyes = { new Eye(), new Eye() };
    private LinuxFoveationRuntime? _gaze;
    private Harmony? _hooks;
    private byte _full, _wide, _tall, _reduced;
    private bool _gazeTrial, _gazeBaseline;
    private FixedFoveationLevel _level;
    private float _scale;
    private int _lastPair = -100;
    private string _reason = "";
    private string _fixedName = "Off";
    private bool _failed;
    private int _frame = -1, _submitted;
    private bool _reported;
    internal static int StereoFrames { get; private set; }
    internal static bool Requested => _active != null &&
        (_active._gazeTrial || _active._level != FixedFoveationLevel.Off);

    internal static string Status
    {
        get
        {
            var instance = _active;
            if (instance == null || !Requested) return LinuxFoveationRuntime.Status;
            if (instance._gazeTrial)
                return instance._failed ? "Gaze VRS unavailable" : "Gaze VRS requested (1x1/2x2)";
            return instance._fixedName + (instance._failed ? " unavailable" : "");
        }
    }

    internal static string FixedStatus
    {
        get
        {
            var instance = _active;
            if (instance == null) return "Waiting for VR.";
            if (instance._gazeBaseline)
                return "Gaze input test · Full shading across both eyes";
            if (instance._gazeTrial)
            {
                if (instance._failed) return instance._reason;
                if (Time.frameCount - instance._lastPair <= 1)
                    return "Gaze shading · Both eye masks submitted";
                return "Full shading · Waiting for tracked gaze and both eye views.";
            }
            if (!Requested) return "Off · Full shading across both eyes";
            if (instance._failed) return instance._reason;
            if (Time.frameCount - instance._lastPair < 5)
                return instance._fixedName + " · Active in both eyes";
            return instance._reason.Length > 0 ? instance._reason : "Ready · Waiting for a multipass cockpit view";
        }
    }

    internal static void Attach(GameObject root, LinuxFoveationRuntime? gaze)
    {
        StereoFrames = 0;
        var item = root.AddComponent<LinuxGazeShading>();
        item._gaze = gaze;
        var tracking = gaze != null && Environment.GetEnvironmentVariable("NOVR_LINUX_FOVEATION") == "1";
        item._gazeTrial = tracking && Environment.GetEnvironmentVariable("NOVR_LINUX_VRS") == "1";
        item._gazeBaseline = tracking && !item._gazeTrial;
        _active = item;
    }

    private void Start()
    {
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan)
        {
            _reason = "Inactive · Fixed shading requires the Vulkan renderer.";
            _failed = true;
        }
        Update();
    }

    private void Update()
    {
        var settings = ModConfiguration.Instance.FixedFoveation;
        var level = _gazeTrial || _gazeBaseline ? FixedFoveationLevel.Off : settings.RequestedLevel;
        var scale = settings.RequestedCenterScale;
        if (level != _level || scale != _scale)
        {
            _level = level;
            _scale = scale;
            _fixedName = $"Fixed VRS {level} {Mathf.RoundToInt(scale * 100)}%";
            _lastPair = -100;
            _reported = false;
            _submitted = 0;
            if (!_failed) _reason = "";
        }
        if (!_failed && _hooks == null && Requested) Install();
    }

    private void Install()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan ||
                !SystemInfo.supportsVariableRateShading || !ShadingRateInfo.supportsPerImageTile ||
                ShadingRateInfo.graphicsFormat != GraphicsFormat.R8_UInt ||
                (SystemInfo.copyTextureSupport & CopyTextureSupport.TextureToRT) == 0)
                throw new NotSupportedException("Vulkan per-tile R8_UInt shading rate images unavailable.");
            var sizes = ShadingRateInfo.availableFragmentSizes;
            if (Array.IndexOf(sizes, ShadingRateFragmentSize.FragmentSize1x1) < 0 ||
                Array.IndexOf(sizes, ShadingRateFragmentSize.FragmentSize2x2) < 0)
                throw new NotSupportedException("Required fragment sizes unavailable.");
            _full = ShadingRateInfo.QueryNativeValue(ShadingRateFragmentSize.FragmentSize1x1);
            _reduced = ShadingRateInfo.QueryNativeValue(ShadingRateFragmentSize.FragmentSize2x2);
            if (_full == _reduced)
                throw new NotSupportedException("Invalid shading rate encoding.");
            _wide = Array.IndexOf(sizes, ShadingRateFragmentSize.FragmentSize2x1) >= 0
                ? ShadingRateInfo.QueryNativeValue(ShadingRateFragmentSize.FragmentSize2x1) : _reduced;
            _tall = Array.IndexOf(sizes, ShadingRateFragmentSize.FragmentSize1x2) >= 0
                ? ShadingRateInfo.QueryNativeValue(ShadingRateFragmentSize.FragmentSize1x2) : _reduced;
            _hooks = new Harmony(PatchId);
            var assembly = typeof(DrawObjectsPass).Assembly;
            foreach (var name in new[] { "DrawObjectsPass", "DrawObjectsWithRenderingLayersPass", "GBufferPass" })
            {
                var type = assembly.GetType("UnityEngine.Rendering.Universal.Internal." + name, true);
                var method = AccessTools.DeclaredMethod(type, "Render") ?? throw new MissingMethodException(name, "Render");
                var args = method.GetParameters();
                if (args.Length < 3 || method.IsStatic || args[0].ParameterType != typeof(RenderGraph) ||
                    args[1].ParameterType != typeof(ContextContainer) || args[2].ParameterType != typeof(TextureHandle) ||
                    (type == typeof(DrawObjectsPass) && (args.Length != 8 || args[7].ParameterType != typeof(bool) ||
                        args[7].Name != "isMainOpaquePass")))
                    throw new NotSupportedException("Unsupported URP opaque pass signature.");
                _hooks.Patch(method, transpiler: new HarmonyMethod(typeof(LinuxGazeShading), nameof(InsertAttachment)));
            }
            Debug.Log(_gazeTrial ? "[NOVR] Vulkan gaze shading ready. Waiting for valid gaze and an XR cockpit camera."
                : "[NOVR] Vulkan fixed shading ready. Waiting for a multipass XR cockpit camera.");
        }
        catch (Exception e) { Fail(e); }
    }

    // Duplicate just the builder result. Each attachment belongs to one
    // render graph pass and one eye. Never change the transparent pass.
    private static IEnumerable<CodeInstruction> InsertAttachment(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        int found = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.operand is not MethodInfo method || method.DeclaringType != typeof(RenderGraph) ||
                method.Name != "AddRasterRenderPass" || method.ReturnType != typeof(IRasterRenderGraphBuilder))
                continue;
            found++;
            yield return new CodeInstruction(OpCodes.Dup);
            yield return new CodeInstruction(OpCodes.Ldarg_1);
            yield return new CodeInstruction(OpCodes.Ldarg_2);
            yield return new CodeInstruction(OpCodes.Ldarg_3);
            yield return __originalMethod.DeclaringType == typeof(DrawObjectsPass)
                ? new CodeInstruction(OpCodes.Ldarg_S, (byte)8) : new CodeInstruction(OpCodes.Ldc_I4_1);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(LinuxGazeShading), nameof(Record)));
        }
        if (found != 1)
            throw new NotSupportedException("Unrecognized opaque render graph.");
    }

    private static void Record(IRasterRenderGraphBuilder builder, RenderGraph graph, ContextContainer context, TextureHandle color, bool opaque)
    {
        var owner = _active;
        if (!opaque || owner == null || owner._failed || !owner.isActiveAndEnabled || !Requested)
            return;
        try
        {
            if (!color.IsValid()) return;
            if (!graph.nativeRenderPassesEnabled)
            {
                owner._reason = "Inactive · Native render passes unavailable.";
                return;
            }
            Vector3 ray = Vector3.forward;
            if (owner._gazeTrial && (owner._gaze == null || !owner._gaze.TryGetDirection(out ray))) return;
            var data = context.Get<UniversalCameraData>();
            if (data.renderType != CameraRenderType.Base || data.camera == null ||
                data.camera != APIBus.MainCamera || CameraStateManager.cameraMode != CameraMode.cockpit ||
                !data.xr.enabled || data.targetTexture != null)
                return;
            if (data.xr.singlePassEnabled || data.xr.viewCount != 1 || data.xr.supportsFoveatedRendering)
            {
                owner._reason = "Inactive · Use multipass without runtime foveation.";
                return;
            }
            int eye = data.xr.multipassId;
            if ((uint)eye > 1) return;
            var info = graph.GetRenderTargetInfo(color);
            var viewport = data.xr.GetViewport(0);
            if (info.width <= 0 || info.height <= 0 || viewport.x != 0 || viewport.y != 0 ||
                data.camera.rect != new Rect(0, 0, 1, 1) || info.volumeDepth != 1)
                return;
            // The ray is head-relative in Unity space. Reproject with each
            // eye's view rotation and asymmetric projection. Ignore translation.
            var view = data.xr.GetViewMatrix(0).MultiplyVector(data.camera.transform.TransformDirection(ray));
            // Zoom changes the camera lens, not the physical point of fixation.
            // Without this eye's original matrix keep the entire eye sharp.
            if (!VrCamera.VrCameraZoom.TryGetUnzoomedMainProjection(eye, out var proj))
            {
                if (VrCamera.VrCameraZoom.CurrentFactor > 1.001f) return;
                proj = data.xr.GetProjMatrix(0);
            }
            var clip = proj * new Vector4(view.x, view.y, view.z, 0);
            if (!(clip.w > 0)) return;
            float u = .5f + .5f * clip.x / clip.w;
            float v = .5f - .5f * clip.y / clip.w;
            // Vulkan XR backbuffer is top-left. URP imports the intermediate
            // stacked camera target bottom-left on this build.
            if (SystemInfo.graphicsUVStartsAtTop && !context.Get<UniversalResourceData>().isActiveTargetBackBuffer)
                v = 1f - v;
            var handle = owner._eyes[eye].Upload(info.width, info.height, u, v, proj, owner);
            if (handle == null) return;
            var image = graph.ImportShadingRateImageTexture(handle);
            if (!image.IsValid()) return;
            builder.SetShadingRateImageAttachment(in image);
            builder.SetShadingRateCombiner(ShadingRateCombinerStage.Fragment, ShadingRateCombiner.Override);
            if (owner._frame != Time.frameCount)
            {
                owner._frame = Time.frameCount;
                owner._submitted = 0;
            }
            if (owner._submitted != 3 && (owner._submitted |= 1 << eye) == 3)
            {
                StereoFrames++;
                owner._lastPair = Time.frameCount;
                owner._reason = "";
                if (!owner._reported)
                {
                    owner._reported = true;
                    Debug.Log(owner._gazeTrial ? "[NOVR] Vulkan gaze masks attached to both opaque eye passes. Full 1x1 center, 2x2 periphery."
                        : $"[NOVR] {owner._fixedName} masks attached to both opaque eye passes. Full 1x1 center, 2x2 periphery.");
                }
            }
        }
        catch (Exception e) { owner.Fail(e); }
    }

    private void Fail(Exception error)
    {
        _failed = true;
        _reason = "Inactive · " + (error is NotSupportedException ? error.Message : "Vulkan shading unavailable. See player log.");
        Debug.LogWarning("[NOVR] Vulkan shading disabled. " + error);
    }
    private void OnDestroy()
    {
        if (_active == this) _active = null;
        foreach (var eye in _eyes) eye.Dispose();
        _hooks?.UnpatchSelf();
    }

    private sealed class Eye : IDisposable
    {
        private Texture2D? _upload;
        private RTHandle? _target;
        private byte[] _pixels = Array.Empty<byte>(), _age = Array.Empty<byte>();
        private int _lastMaskFrame = -2;
        private int _width, _height;
        private FixedRateMask _uploaded;
        internal RTHandle? Upload(int width, int height, float u, float v, Matrix4x4 projection, LinuxGazeShading owner)
        {
            if (_width != width || _height != height || _target == null || !_target.rt.IsCreated())
            {
                Dispose();
                var desc = ShadingRateImage.GetRenderTextureDescriptor(width, height);
                var texture = ShadingRateImage.AllocFromPixelSize(in desc);
                texture.name = "NOVR per-eye shading rates";
                if (!texture.Create())
                {
                    Destroy(texture);
                    throw new InvalidOperationException("Could not allocate the Vulkan shading rate image.");
                }
                _target = RTHandles.Alloc(texture, transferOwnership: true);
                // Unity cannot sample R8_UInt as a Texture2D on this driver.
                // Vulkan copies compatible R8 texels bit-for-bit without a blit.
                _upload = new Texture2D(texture.width, texture.height, GraphicsFormat.R8_UNorm, TextureCreationFlags.None);
                _pixels = new byte[checked(texture.width * texture.height)];
                _age = new byte[_pixels.Length];
                _lastMaskFrame = -2;
                _width = width;
                _height = height;
            }
            var fx = Mathf.Abs(projection.m00) * .5f;
            var fy = Mathf.Abs(projection.m11) * .5f;
            var mask = new FixedRateMask(owner._level, owner._scale, _upload!.width, _upload.height, u, v, fx, fy);
            if (owner._gazeTrial)
            {
                if (!GazeRateMask.TryFill(_pixels, _upload.width, _upload.height, u, v, fx, fy, owner._full, owner._reduced))
                    return null;
                GazeRateMask.ProtectBoundary(_pixels, _age, owner._full, Time.unscaledDeltaTime, Time.frameCount == _lastMaskFrame + 1);
                _lastMaskFrame = Time.frameCount;
            }
            else
            {
                // Camera motion cannot change the static optical mask. No
                // texture writes or CPU tile work on steady-state frames.
                if (mask.Matches(_uploaded)) return _target;
                if (!mask.Fill(_pixels, owner._full, owner._wide, owner._tall, owner._reduced)) return null;
            }
            _upload.SetPixelData(_pixels, 0);
            _upload.Apply(false, false);
            Graphics.CopyTexture(_upload, _target.rt);
            _uploaded = mask;
            return _target;
        }

        public void Dispose()
        {
            _target?.Release();
            _target = null;
            _uploaded = default;
            if (_upload != null) Destroy(_upload);
            _upload = null;
        }
    }
}
