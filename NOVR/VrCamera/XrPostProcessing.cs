#if NOVR_UNITY6
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrCamera;

internal static class XrPostProcessing
{
    private static bool? _requiresFullscreenBlit;

    internal static void PrepareEye(ref XRDisplaySubsystem.XRRenderParameter eye)
    {
        if (ReferenceEquals(eye.visibleMesh, null))
            return;

        // Finnwolf88 identified the missing visibility-mesh pass in PR #8.
        // URP uses pass 1 for the mesh and pass 0 for a fullscreen blit. Clear
        // only this view's hint, preserving occlusion and the game's camera stack.
        if (_requiresFullscreenBlit ??= CheckPostShaders())
            eye.visibleMesh = null;
    }

    private static bool CheckPostShaders()
    {
        if (HasMeshPass("Hidden/Universal Render Pipeline/UberPost") &&
            HasMeshPass("Hidden/Universal Render Pipeline/FinalPost"))
            return false;

        Debug.Log("[NOVR] XR post-processing mesh pass unavailable. Using fullscreen pass 0 for tracked views.");
        return true;
    }

    private static bool HasMeshPass(string name)
    {
        var shader = Shader.Find(name);
        return shader != null && shader.isSupported && shader.passCount > 1;
    }
}
#endif
