using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// Bound the actual two eye frusta in the camera's local forward plane. A mono
// FOV/aspect rectangle misses asymmetric lenses, eye offsets and canted views.
internal static class StereoOverlayGeometry
{
    internal static bool TryFit(Camera camera, float depth, out Vector2 center, out Vector2 size)
    {
        center = size = default;
        if (!Finite(depth) || depth <= 0 || !TryGetEyes(camera, out var left, out var right))
            return false;
        var worldToHead = camera.transform.worldToLocalMatrix;
        var bounds = new Vector4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
        for (var eyeIndex = 0; eyeIndex < 2; eyeIndex++)
        {
            var eye = eyeIndex == 0 ? left : right;
            var projection = eye.projection;
            var view = eye.view;
            if (!Finite(projection.determinant) || Mathf.Abs(projection.determinant) < .000001f ||
                !Finite(view.determinant) || Mathf.Abs(view.determinant) < .000001f)
                return false;
            var fromClip = projection.inverse;
            var eyeToHead = worldToHead * view.inverse;
            var origin = eyeToHead.MultiplyPoint(Vector3.zero);
            for (var corner = 0; corner < 4; corner++)
            {
                var point = fromClip.MultiplyPoint(new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, 0));
                var direction = eyeToHead.MultiplyVector(point);
                if (!Finite(origin.x) || !Finite(origin.y) || !Finite(origin.z) ||
                    !Finite(direction.x) || !Finite(direction.y) || !Finite(direction.z) || direction.z <= .00001f)
                    return false;
                var along = (depth - origin.z) / direction.z;
                if (!Finite(along) || along <= 0)
                    return false;
                var x = origin.x + direction.x * along;
                var y = origin.y + direction.y * along;
                if (!Finite(x) || !Finite(y))
                    return false;
                bounds.x = Mathf.Min(bounds.x, x);
                bounds.y = Mathf.Min(bounds.y, y);
                bounds.z = Mathf.Max(bounds.z, x);
                bounds.w = Mathf.Max(bounds.w, y);
            }
        }
        center = new Vector2((bounds.x + bounds.z) * .5f, (bounds.y + bounds.w) * .5f);
        // Keep a small guard band beyond each lens for the last head-pose update.
        const float overscan = 1.08f;
        size = new Vector2((bounds.z - bounds.x) * overscan, (bounds.w - bounds.y) * overscan);
        return Finite(size.x) && Finite(size.y) && size.x > .001f && size.y > .001f;
    }

    // In multipass URP updates just one cached Camera stereo matrix before
    // each beginCameraRendering callback. The other can still describe the
    // previous frame, even the previous aircraft pose. Query the same XR
    // parameters URP will use when it reconfigures this overlay camera.
    private static bool TryGetEyes(Camera camera, out XRDisplaySubsystem.XRRenderParameter left,
        out XRDisplaySubsystem.XRRenderParameter right)
    {
        left = right = default;
        var display = XRSystem.GetActiveDisplay();
        if (display == null || !display.running)
            return false;
        try
        {
            int count = display.GetRenderPassCount();
            if (count != 1 && count != 2)
                return false;
            display.GetRenderPass(0, out var first);
            var second = first;
            if (count == 2)
            {
                display.GetRenderPass(1, out second);
                if (first.GetRenderParameterCount() != 1 || second.GetRenderParameterCount() != 1)
                    return false;
            }
            else if (first.GetRenderParameterCount() != 2)
                return false;

            first.GetRenderParameter(camera, 0, out left);
            second.GetRenderParameter(camera, count == 1 ? 1 : 0, out right);
            return true;
        }
        catch (InvalidOperationException) { return false; } // XR stopped during teardown.
        catch (IndexOutOfRangeException) { return false; } // Layout changed between queries.
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
