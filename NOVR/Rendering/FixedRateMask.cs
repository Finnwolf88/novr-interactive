using System;

namespace NOVR.Rendering;

// The lens center and the projected field of view can differ between eyes.
// Work in tangent space. Test the nearest point on each tile, preserving
// full shading for every tile that overlaps the selected central ellipse.
internal readonly struct FixedRateMask
{
    internal readonly FixedFoveationLevel Level;
    private readonly int _width, _height;
    private readonly float _cx, _cy, _fx, _fy, _scale;

    internal FixedRateMask(FixedFoveationLevel level, float scale, int width, int height,
        float u, float v, float fx, float fy)
    {
        Level = FixedFoveationPolicy.Normalize((int)level);
        _width = width;
        _height = height;
        _scale = scale;
        _cx = u * width;
        _cy = v * height;
        _fx = fx * width;
        _fy = fy * height;
    }

    // Ignore projection roundoff from rotating the head. Compare each change
    // to the last *uploaded* geometry so small real changes accumulate.
    internal bool Matches(in FixedRateMask other) =>
        Level == other.Level && _width == other._width && _height == other._height &&
        _scale == other._scale && Math.Abs(_cx - other._cx) < .0625f &&
        Math.Abs(_cy - other._cy) < .0625f && Math.Abs(_fx - other._fx) < .0625f &&
        Math.Abs(_fy - other._fy) < .0625f;

    internal bool Fill(byte[] pixels, byte full, byte wide, byte tall, byte coarse)
    {
        if (Level == FixedFoveationLevel.Off || _width < 1 || _height < 1 ||
            (long)_width * _height != pixels.Length || full == coarse ||
            !(_scale >= .6f && _scale <= 1.4f && _cx >= 0 && _cx <= _width && _cy >= 0 && _cy <= _height &&
              _fx >= .02f * _width && _fx <= 64f * _width && _fy >= .02f * _height && _fy <= 64f * _height))
        {
            for (int i = 0; i < pixels.Length; ++i) pixels[i] = full;
            return false;
        }
        FixedFoveationPolicy.Radii(Level, out var inner, out var outer);
        float center = inner * _scale;
        float edge = outer * _scale;
        int tile = 0;
        for (int y = 0; y < _height; y++)
        {
            float dy = Math.Max(0, Math.Abs(y + .5f - _cy) - .5f) / _fy;
            for (int x = 0; x < _width; x++)
            {
                float dx = Math.Max(0, Math.Abs(x + .5f - _cx) - .5f) / _fx;
                float radius2 = dx * dx + dy * dy;
                pixels[tile++] = radius2 <= center * center ? full :
                    radius2 > edge * edge ? coarse : dx >= dy ? wide : tall;
            }
        }
        return true;
    }
}
