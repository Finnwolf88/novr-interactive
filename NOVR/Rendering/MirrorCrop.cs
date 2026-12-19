namespace NOVR.Rendering;

internal static class MirrorCrop
{
    // Largest centered region that fills the window without stretching.
    internal static bool TryGetScale(int eyeWidth, int eyeHeight, int width, int height, out float w, out float h)
    {
        w = h = 1f;
        if (eyeWidth <= 0 || eyeHeight <= 0 || width <= 0 || height <= 0) return false;
        var ratio = ((float)eyeWidth * height) / ((float)eyeHeight * width);
        if (ratio < 1f) h = ratio;
        else w = 1f / ratio;
        // The D3D11 OpenXR texture is vertically inverted when sampled by
        // CommandBuffer.Blit into the desktop back buffer. Flip about center.
        h = -h;
        return true;
    }
}
