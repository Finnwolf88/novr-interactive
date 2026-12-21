using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NOVR.Rendering;

// While a target is selected the game turns on its targeting camera: a second view of the
// whole scene out to 60 km, with its own post-processing, shown on the cockpit screen and in
// 0.35 also in the 3D HUD's target window (so even aircraft without a screen pay for it).
// On top of two eye views that can cost a laptop a third of its frame rate. In VR, render it
// cheaper while it draws: into a smaller private texture, without shadows or anti-aliasing and
// with a lower level-of-detail bias, then scale the picture up into the game's own screen
// texture. The game positions target boxes in that texture's pixels and only between frames,
// when the camera already draws into its own texture again, so nothing else changes.
internal static class LightTargetCamera
{
    private sealed class Tracked
    {
        internal readonly Camera Camera;
        internal RenderTexture? Small;
        internal bool CloudsRemoved;

        internal Tracked(Camera camera) => Camera = camera;
    }

    private static readonly System.Collections.Generic.List<Tracked> Cameras = new();
    private static Tracked? _drawing;
    private static Camera? _last;
    private static RenderTexture? _screen;
    private static UniversalAdditionalCameraData? _data;
    private static bool _shadows, _hooked, _reported;
    private static AntialiasingMode _antialiasing;
    private static float _lodBias;
    private static CommandBuffer? _copy;

    internal static bool Enabled => ModConfiguration.Current?.LightTargetCamera.Value == true;

    internal static void Track(Camera? camera)
    {
        if (camera == null)
            return;
        for (var i = Cameras.Count - 1; i >= 0; i--)
        {
            if (Cameras[i].Camera == null)
                Release(Cameras, i);
            else if (ReferenceEquals(Cameras[i].Camera, camera))
                return;
        }
        Cameras.Add(new Tracked(camera));
        if (_hooked)
            return;
        _hooked = true;
        RenderPipelineManager.beginCameraRendering += Begin;
        RenderPipelineManager.endCameraRendering += End;
        RenderPipelineManager.endContextRendering += (_, _) => Finish(default, false);
    }

    private static void Release(System.Collections.Generic.List<Tracked> list, int index)
    {
        var small = list[index].Small;
        if (small != null)
        {
            small.Release();
            Object.Destroy(small);
        }
        list.RemoveAt(index);
    }

    private static Tracked? Find(Camera camera)
    {
        for (var i = 0; i < Cameras.Count; i++)
            if (ReferenceEquals(Cameras[i].Camera, camera))
                return Cameras[i];
        return null;
    }

    private static void Begin(ScriptableRenderContext context, Camera camera)
    {
        if (_drawing != null)
            return;
        var tracked = Find(camera);
        if (tracked == null)
            return;
        if (!Enabled || !XRSettings.enabled)
        {
            // Hand back clouds removed while the light camera was on.
            SyncClouds(tracked, camera, true);
            return;
        }
        var screen = camera.targetTexture;
        if (screen == null || !camera.TryGetComponent(out UniversalAdditionalCameraData data))
            return;
        var config = ModConfiguration.Instance;
        SyncClouds(tracked, camera, config.TargetCameraClouds.Value);
        var scale = config.TargetCameraResolution.Value;
        var (width, height) = LightTargetCameraSize.Scaled(screen.width, screen.height, scale);
        if (width < screen.width)
        {
            var small = tracked.Small;
            if (small == null || small.width != width || small.height != height || small.graphicsFormat != screen.graphicsFormat)
            {
                if (small != null)
                {
                    small.Release();
                    Object.Destroy(small);
                }
                var desc = screen.descriptor;
                desc.width = width;
                desc.height = height;
                desc.msaaSamples = 1;
                desc.useMipMap = false;
                desc.autoGenerateMips = false;
                small = new RenderTexture(desc) { name = "NOVR_LightTargetCamera", filterMode = FilterMode.Bilinear };
                small.Create();
                tracked.Small = small;
            }
            camera.targetTexture = small;
            _screen = screen;
        }
        _drawing = tracked;
        _data = data;
        // URP draws a camera's overlay stack into the same target after the camera's own
        // callbacks end, so the picture is complete only after the last enabled overlay.
        _last = camera;
        foreach (var overlay in data.cameraStack)
            if (overlay != null && overlay.isActiveAndEnabled)
                _last = overlay;
        _shadows = data.renderShadows;
        _antialiasing = data.antialiasing;
        data.renderShadows = false;
        data.antialiasing = AntialiasingMode.None;
        _lodBias = QualitySettings.lodBias;
        QualitySettings.lodBias = _lodBias * config.TargetCameraDetail.Value;
        if (!_reported)
        {
            _reported = true;
            Debug.Log("[NOVR] Light target camera in VR: '" + camera.name + "' " + screen.width + "x" + screen.height + " (msaa " + screen.antiAliasing +
                      ") drawn at " + width + "x" + height + ", shadows were " + _shadows + ", anti-aliasing was " + _antialiasing +
                      ", lod bias " + _lodBias + " -> " + QualitySettings.lodBias + ", post " + data.renderPostProcessing +
                      ", stack " + data.cameraStack.Count + ", far " + camera.farClipPlane +
                      ", clouds " + (tracked.CloudsRemoved ? "off" : camera.TryGetComponent(out VolumetricCloudCamera _) ? "on" : "none") + ".");
        }
    }

    // The game's cloud feature draws only for cameras that carry this marker component.
    private static void SyncClouds(Tracked tracked, Camera camera, bool wanted)
    {
        if (!wanted)
        {
            if (camera.TryGetComponent(out VolumetricCloudCamera marker))
            {
                Object.DestroyImmediate(marker);
                tracked.CloudsRemoved = true;
            }
        }
        else if (tracked.CloudsRemoved)
        {
            tracked.CloudsRemoved = false;
            if (!camera.TryGetComponent(out VolumetricCloudCamera _))
                camera.gameObject.AddComponent<VolumetricCloudCamera>();
        }
    }

    private static void End(ScriptableRenderContext context, Camera camera)
    {
        if (_drawing != null && ReferenceEquals(_last, camera))
            Finish(context, true);
    }

    private static void Finish(ScriptableRenderContext context, bool copy)
    {
        var tracked = _drawing;
        if (tracked == null)
            return;
        _drawing = null;
        _last = null;
        QualitySettings.lodBias = _lodBias;
        if (_data != null)
        {
            _data.renderShadows = _shadows;
            _data.antialiasing = _antialiasing;
            _data = null;
        }
        var screen = _screen;
        _screen = null;
        if (screen == null || tracked.Camera == null)
            return;
        tracked.Camera.targetTexture = screen;
        if (!copy || tracked.Small == null)
            return;
        _copy ??= new CommandBuffer { name = "NOVR Light Target Camera Upscale" };
        _copy.Clear();
        _copy.Blit(tracked.Small, screen);
        context.ExecuteCommandBuffer(_copy);
        context.Submit();
    }
}
