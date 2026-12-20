using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace NOVR.Rendering;

// Nuclear Option 0.35 can ship XRMirrorView with no shader passes. Without a
// native mirror URP then leaves the last loading frame on the desktop.
internal sealed class DesktopMirror : MonoBehaviour
{
    internal static int SubmittedFrames { get; private set; }
    private int _lastFrame = -1;
    private bool _announced;
    private bool _automatic;
    private XRDisplaySubsystem? _checkedDisplay;
    private bool _needsCopy;

    internal static void Attach(GameObject root, string? requested)
    {
        if (requested == "1")
            root.AddComponent<DesktopMirror>();
        else if (string.IsNullOrEmpty(requested) && Application.platform == RuntimePlatform.WindowsPlayer &&
                 SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11)
            root.AddComponent<DesktopMirror>()._automatic = true;
    }

    private static bool NeedsFallback(XRDisplaySubsystem display)
    {
        // Follow URP's preferred-mode query. An explicit runtime opt-out and a
        // native blit both take priority over the missing software mirror.
        var mode = display.GetPreferredMirrorBlitMode();
        if (mode == XRMirrorViewBlitMode.None ||
            display.GetMirrorViewBlitDesc(null, out var desc, mode) && desc.nativeBlitAvailable)
            return false;

        var shader = Shader.Find("Hidden/Universal Render Pipeline/XR/XRMirrorView");
        return shader == null || !shader.isSupported || shader.passCount == 0;
    }

    private void OnEnable() => RenderPipelineManager.endContextRendering += AfterContext;
    private void OnDisable() => RenderPipelineManager.endContextRendering -= AfterContext;

    private void AfterContext(ScriptableRenderContext context, List<Camera> cameras)
    {
        if (_lastFrame == Time.frameCount) return;
        try
        {
            var display = XRSystem.GetActiveDisplay();
            if (display == null || !display.running)
            {
                _checkedDisplay = null;
                return;
            }
            if (_automatic && ReferenceEquals(display, _checkedDisplay) && !_needsCopy) return;
            if (display.GetRenderPassCount() != 2) return;
            var main = Camera.main;
            if (main == null || main.targetTexture != null || !cameras.Contains(main)) return;
            var eye = display.GetRenderTextureForRenderPass(0);
            if (eye == null || eye.dimension != TextureDimension.Tex2D ||
                !MirrorCrop.TryGetScale(eye.width, eye.height, UnityEngine.Screen.width, UnityEngine.Screen.height,
                    out var w, out var h)) return;

            // Probe only after the first valid eye, and again on XR restart.
            if (_automatic && !ReferenceEquals(display, _checkedDisplay))
            {
                _needsCopy = NeedsFallback(display);
                _checkedDisplay = display;
                if (!_needsCopy) return;
            }

            _lastFrame = Time.frameCount;
            var commands = CommandBufferPool.Get("NOVR desktop mirror");
            try
            {
                commands.Blit(eye, BuiltinRenderTextureType.CameraTarget, new Vector2(w, h),
                    new Vector2((1f - w) * .5f, (1f - h) * .5f));
                context.ExecuteCommandBuffer(commands);
                context.Submit();
                SubmittedFrames++;
            }
            finally { CommandBufferPool.Release(commands); }
            if (!_announced)
            {
                _announced = true;
                var reason = _automatic ? " (XR mirror shader unavailable)" : "";
                Debug.Log($"[NOVR] Desktop mirror active, left eye {eye.width}x{eye.height}{reason}.");
            }
        }
        catch (Exception error)
        {
            enabled = false;
            Debug.LogWarning($"[NOVR] Desktop mirror disabled. {error.Message}");
        }
    }
}
