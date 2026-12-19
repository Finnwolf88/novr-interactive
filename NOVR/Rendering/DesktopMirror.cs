using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace NOVR.Rendering;

// On Proton the 0.35 player can leave its desktop swap chain displaying the
// last loading frame after switching to XR. Use an already rendered eye.
internal sealed class DesktopMirror : MonoBehaviour
{
    internal static int SubmittedFrames { get; private set; }
    private int _lastFrame = -1;
    private bool _announced;

    private void OnEnable() => RenderPipelineManager.endContextRendering += AfterContext;
    private void OnDisable() => RenderPipelineManager.endContextRendering -= AfterContext;

    private void AfterContext(ScriptableRenderContext context, List<Camera> cameras)
    {
        if (_lastFrame == Time.frameCount) return;
        try
        {
            var display = XRSystem.GetActiveDisplay();
            if (display == null || !display.running || display.GetRenderPassCount() != 2) return;
            var main = Camera.main;
            if (main == null || main.targetTexture != null || !cameras.Contains(main)) return;
            var eye = display.GetRenderTextureForRenderPass(0);
            if (eye == null || eye.dimension != TextureDimension.Tex2D ||
                !MirrorCrop.TryGetScale(eye.width, eye.height, Screen.width, Screen.height, out var w, out var h)) return;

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
                Debug.Log($"[NOVR] Desktop mirror active, left eye {eye.width}x{eye.height}.");
            }
        }
        catch (Exception error)
        {
            enabled = false;
            Debug.LogWarning($"[NOVR] Desktop mirror disabled. {error.Message}");
        }
    }
}
