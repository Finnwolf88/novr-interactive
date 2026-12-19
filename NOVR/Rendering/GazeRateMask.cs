using System;

namespace NOVR.Rendering;

internal static class GazeRateMask
{
    // tan(27 degrees). Project the protected radius into each eye's tangent
    // plane separately. Focal lengths are in UV units, not pixels or NDC.
    private const double ProtectedRadius = 0.5095254494944288;

    // One row-major byte per tile. The caller projects the gaze into this
    // texture's UV orientation and supplies the graphics backend's rate codes.
    internal static bool TryFill(byte[]? mask, int width, int height, float u, float v,
        float focalX, float focalY, byte fullRate, byte reducedRate)
    {
        if (mask == null) return false;
        if (width <= 0 || height <= 0 || (long)width * height != mask.Length ||
            !(u >= 0 && u <= 1 && v >= 0 && v <= 1) ||
            !ValidFocalLength(focalX) || !ValidFocalLength(focalY) || fullRate == reducedRate)
        {
            // Never retain a previous fixation when tracking or projection fails.
            for (var i = 0; i < mask.Length; i++) mask[i] = fullRate;
            return false;
        }

        var cx = (double)u * width;
        var cy = (double)v * height;
        var radiusX = ProtectedRadius * focalX * width;
        var inverseRadiusY = 1 / (ProtectedRadius * focalY * height);
        var index = 0;
        for (var y = 0; y < height; y++)
        {
            var end = index + width;
            // Use the closest point on the row, then include every tile the
            // ellipse touches. A tile straddling the boundary stays full rate.
            var dy = Math.Max(0, Math.Abs(y + .5 - cy) - .5) * inverseRadiusY;
            if (dy <= 1)
            {
                var span = radiusX * Math.Sqrt(1 - dy * dy);
                var first = index + (int)Math.Max(0, Math.Ceiling(cx - span) - 1);
                var after = index + (int)Math.Min(width, Math.Floor(cx + span) + 1);
                while (index < first) mask[index++] = reducedRate;
                while (index < after) mask[index++] = fullRate;
            }
            while (index < end) mask[index++] = reducedRate;
        }
        return true;
    }

    // Promote newly fixated tiles immediately. Only defer the downgrade
    // briefly so edge tiles do not flicker between rates under fixation jitter.
    // The caller bypasses the entire attachment on invalid or stale gaze.
    internal static void ProtectBoundary(byte[] mask, byte[] age, byte fullRate, float seconds, bool continuous)
    {
        const int holdMs = 34;
        if (mask.Length != age.Length) throw new ArgumentException("Tile buffers differ.");
        var reset = !continuous || !(seconds > 0 && seconds < .034f);
        var elapsed = reset ? holdMs : Math.Max(1, (int)(seconds * 1000 + .5f));
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i] == fullRate) age[i] = holdMs;
            else if (age[i] > elapsed)
            {
                age[i] -= (byte)elapsed;
                mask[i] = fullRate;
            }
            else age[i] = 0;
        }
    }

    // Reject degenerate projections, including NaN and infinity. These bounds
    // allow even symmetric views from about 1 to 175 degrees across.
    private static bool ValidFocalLength(float focal) => focal >= .02f && focal <= 64f;
}
