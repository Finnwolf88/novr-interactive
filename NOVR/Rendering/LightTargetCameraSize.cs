using System;

namespace NOVR.Rendering;

internal static class LightTargetCameraSize
{
    internal const int MinimumSide = 128;

    // The light target camera's texture: the screen's aspect at the chosen share of its size,
    // never below a usable size, and the screen's own size when the share rounds to 1.
    internal static (int Width, int Height) Scaled(int width, int height, float scale)
    {
        if (width <= 0 || height <= 0 || float.IsNaN(scale))
            return (width, height);
        scale = Math.Clamp(scale, .25f, 1f);
        if (scale >= .999f)
            return (width, height);
        scale = Math.Max(scale, Math.Min((float)MinimumSide / Math.Min(width, height), 1f));
        return (Math.Max(1, (int)MathF.Round(width * scale)), Math.Max(1, (int)MathF.Round(height * scale)));
    }
}
