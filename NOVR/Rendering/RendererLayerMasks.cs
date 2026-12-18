using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NOVR.Rendering;

// Nuclear Option 0.35 limits what its URP renderers draw in the transparent queue to
// the game's own layers (MainRenderer: 0x0007FFFF, layers 0-18). NOVR draws its VR
// interface, pointer and controllers on its own layers (29-31). Interface graphics are
// transparent, so URP silently skipped all of them, in and out of VR, which left the
// headset black. Add NOVR's layers to every URP renderer's opaque and transparent
// masks, and re-check whenever the active pipeline asset changes (quality level).
internal static class RendererLayerMasks
{
    private static readonly FieldInfo? RendererDataListField =
        typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic);

    private static RenderPipelineAsset? _checkedAsset;

    internal static void Install()
    {
        RenderPipelineManager.beginContextRendering += (_, _) => EnsureCurrent();
        EnsureCurrent();
    }

    private static void EnsureCurrent()
    {
        var asset = GraphicsSettings.currentRenderPipeline;
        if (asset == null || ReferenceEquals(asset, _checkedAsset))
            return;
        _checkedAsset = asset;
        if (asset is not UniversalRenderPipelineAsset urp)
            return;
        if (RendererDataListField?.GetValue(urp) is not ScriptableRendererData[] list)
        {
            Debug.LogWarning("[NOVR] Could not read the URP renderer list; VR interface layers may not draw.");
            return;
        }

        var ownMask = 0;
        foreach (var layer in LayerHelper.OwnLayers)
            ownMask |= 1 << layer;

        foreach (var data in list)
        {
            if (data is not UniversalRendererData renderer)
                continue;
            var opaque = (int)renderer.opaqueLayerMask;
            var transparent = (int)renderer.transparentLayerMask;
            if ((opaque & ownMask) == ownMask && (transparent & ownMask) == ownMask)
                continue;
            renderer.opaqueLayerMask = opaque | ownMask;
            renderer.transparentLayerMask = transparent | ownMask;
            renderer.SetDirty();
            Debug.Log("[NOVR] Renderer '" + renderer.name + "': added VR layers to its layer masks (opaque 0x" + opaque.ToString("X8") +
                      " -> 0x" + (opaque | ownMask).ToString("X8") + ", transparent 0x" + transparent.ToString("X8") + " -> 0x" + (transparent | ownMask).ToString("X8") + ").");
        }
    }
}
