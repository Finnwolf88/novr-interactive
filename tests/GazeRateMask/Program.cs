using NOVR.Rendering;

const byte full = 0x61, reduced = 0x12;
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}

foreach (var rate in new[] { 60, 72, 90, 120, 144 })
{
    byte[] tiles = { full, reduced };
    var age = new byte[tiles.Length];
    GazeRateMask.ProtectBoundary(tiles, age, full, 1f / rate, false);
    tiles[0] = reduced;
    tiles[1] = full;
    GazeRateMask.ProtectBoundary(tiles, age, full, 1f / rate, true);
    Check(tiles[0] == full && tiles[1] == full, "Current fixation is sharp immediately and prior edge persists briefly");
    for (int n = 0; n < 8; n++)
    {
        tiles[0] = reduced;
        GazeRateMask.ProtectBoundary(tiles, age, full, 1f / rate, true);
    }
    Check(tiles[0] == reduced && tiles[1] == full, "Previous edge expires");
    tiles[1] = reduced;
    GazeRateMask.ProtectBoundary(tiles, age, full, 1f / rate, false);
    Check(tiles[1] == reduced && age[1] == 0, "Tracking interruptions invalidate boundary history");
}

// Compare the optimized scanline fill with an independent closest-point test
// for every tile. Reuse each buffer across different fixations and both eyes.
foreach (var (width, height) in new[] { (1, 1), (1, 37), (62, 1), (151, 145), (192, 112) })
{
    var pixels = new byte[width * height];
    foreach (var (u, v, fx, fy) in new[]
    {
        (.5f, .5f, .5f, .5f), (.81f, .12f, .48f, .59f), (.21f, .84f, .47f, .58f),
        (0f, 1f, .25f, .57f), (1f, 0f, .35f, .51f), (.1f, .7f, 2f, 4f)
    })
    {
        Check(GazeRateMask.TryFill(pixels, width, height, u, v, fx, fy, full, reduced), "Valid pose");
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var dx = (u - Math.Clamp((double)u, (double)x / width, (x + 1d) / width)) / fx;
            var dy = (v - Math.Clamp((double)v, (double)y / height, (y + 1d) / height)) / fy;
            var angle = Math.Atan(Math.Sqrt(dx * dx + dy * dy));
            var expected = angle <= 27 * Math.PI / 180 ? full : reduced;
            Check(pixels[y * width + x] == expected, "Protected ellipse in texture UV orientation");
        }
    }
}

var mask = new byte[160 * 144];
void Invalid(int width = 160, int height = 144, float u = .5f, float v = .5f,
    float fx = .45f, float fy = .5f, byte outer = reduced)
{
    Array.Fill(mask, reduced);
    Check(!GazeRateMask.TryFill(mask, width, height, u, v, fx, fy, full, outer), "Reject invalid mask");
    Check(mask.All(rate => rate == full), "Clear stale reduced tiles");
}
foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, float.MaxValue })
{
    Invalid(u: bad);
    Invalid(v: bad);
    Invalid(fx: bad);
    Invalid(fy: bad);
}
Invalid(fx: 0);
Invalid(fy: float.Epsilon);
Invalid(width: 0);
Invalid(height: -1);
Invalid(width: 161);
Invalid(width: 159);
Invalid(width: int.MaxValue, height: int.MaxValue);
Invalid(outer: full);
Check(!GazeRateMask.TryFill(null, 1, 1, .5f, .5f, .5f, .5f, full, reduced), "No storage");

GazeRateMask.TryFill(mask, 160, 144, .5f, .5f, .48f, .53f, 0, 5);
var allocated = GC.GetAllocatedBytesForCurrentThread();
for (int frame = 0; frame < 500; frame++)
    GazeRateMask.TryFill(mask, 160, 144, (frame % 100) / 100f, .5f, .48f, .53f, 0, 5);
Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "No per-frame allocations");
Check(mask[0] == 5 && mask[72 * 160 + 159] == 0, "Caller-defined native rate encodings");
const byte wide = 0x09, tall = 0x81;
FixedRateMask Fixed(FixedFoveationLevel level = FixedFoveationLevel.Balanced, float scale = 1,
    int width = 160, int height = 144, float u = .5f, float v = .5f, float fx = .48f, float fy = .53f) =>
    new(level, scale, width, height, u, v, fx, fy);

// Compare in normalized eye coordinates, using a double precision distance
// to the closest point on each tile rather than the production pixel formula.
foreach (var (width, height, u, v, fx, fy) in new[]
{
    (1, 1, .5f, .5f, .5f, .5f),
    (157, 147, .4321f, .5578f, .486f, .533f),
    (157, 147, .5679f, .5578f, .486f, .533f),
    (39, 79, 0f, 1f, .637f, .796f)
})
{
    var pixels = new byte[width * height];
    foreach (var level in Enum.GetValues<FixedFoveationLevel>().Skip(1))
    foreach (var scale in new[] { .6f, 1f, 1.4f })
    {
        var request = Fixed(level, scale, width, height, u, v, fx, fy);
        Check(request.Fill(pixels, full, wide, tall, reduced), "Every supported preset and scale has a fixed mask");
        FixedFoveationPolicy.Radii(level, out var inner, out var outer);
        for (int y = 0; y < height; ++y)
        for (int x = 0; x < width; ++x)
        {
            var dx = Math.Abs(u - Math.Clamp((double)u, (double)x / width, (x + 1d) / width)) / fx;
            var dy = Math.Abs(v - Math.Clamp((double)v, (double)y / height, (y + 1d) / height)) / fy;
            var radius = Math.Sqrt(dx * dx + dy * dy);
            var expected = radius <= inner * scale ? full : radius > outer * scale ? reduced : dx >= dy ? wide : tall;
            Check(pixels[y * width + x] == expected, "Fixed shading preserves intersecting tiles and orients the middle band");
        }
    }
}

var original = Fixed();
Check(original.Fill(mask, full, wide, tall, reduced) && mask.Contains(wide) && mask.Contains(tall) &&
      mask[0] == reduced && mask[72 * 160 + 80] == full, "Four native rates on a regular lens");
var fallback = new byte[mask.Length];
Check(original.Fill(fallback, full, reduced, reduced, reduced) &&
      fallback.SequenceEqual(mask.Select(value => value == full ? full : reduced)),
    "Drivers without intermediate rates still preserve every center tile");
Check(original.Matches(Fixed(u: .5003f, v: .4997f, fx: .4803f, fy: .5297f)),
    "Projection roundoff does not cause new uploads");
foreach (var changed in new[] { Fixed(u: .5005f), Fixed(v: .4995f), Fixed(fx: .4805f), Fixed(fy: .5295f),
    Fixed(width: 161), Fixed(height: 145), Fixed(scale: 1.05f), Fixed(FixedFoveationLevel.Mild), default })
    Check(!original.Matches(changed), "Refresh on actual projection, strength, size, dimensions or resource changes");

void Reject(FixedRateMask request, byte coarse = reduced)
{
    Array.Fill(mask, reduced);
    Check(!request.Fill(mask, full, wide, tall, coarse) && mask.All(value => value == full),
        "Disabled or invalid request cannot leave an old coarse region");
}
Reject(Fixed(FixedFoveationLevel.Off));
Reject(Fixed((FixedFoveationLevel)6));
Reject(Fixed(width: int.MaxValue, height: int.MaxValue));
Reject(Fixed(height: 143));
Reject(Fixed(width: 0));
Reject(Fixed(), full);
Reject(Fixed(scale: .599f));
Reject(Fixed(scale: 1.401f));
Reject(Fixed(fx: .0199f));
Reject(Fixed(fy: 64.01f));
foreach (var bad in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -1f, float.MaxValue })
{
    Reject(Fixed(u: bad));
    Reject(Fixed(v: bad));
    Reject(Fixed(fx: bad));
    Reject(Fixed(fy: bad));
    Reject(Fixed(scale: bad));
}
allocated = GC.GetAllocatedBytesForCurrentThread();
for (int frame = 0; frame < 100; ++frame)
{
    var next = Fixed(u: .5f + frame * .00001f);
    if (!original.Matches(next)) next.Fill(mask, full, wide, tall, reduced);
}
Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "Fixed mask comparison and regeneration allocate no frame garbage");
Console.WriteLine($"Gaze and fixed rate mask checks passed: {checks}");
