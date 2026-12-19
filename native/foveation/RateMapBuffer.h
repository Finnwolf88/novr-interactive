#pragma once
#include "FoveationPattern.h"
#include <array>
#include <cstddef>

namespace novr::foveation
{
struct RateMapUpdate
{
    enum Kind { Invalid, Unchanged, Upload, Recreate } kind = Invalid;
    std::uint32_t width = 0, height = 0;
    std::uint32_t left = 0, top = 0, right = 0, bottom = 0;
};

// One retained CPU image per eye. Center/radius updates never resize its storage.
// This is shared with the production backend so portable tests exercise the
// actual decisions to reuse, upload, and recreate rather than a duplicate model.
class RateMapBuffer
{
public:
    RateMapUpdate Prepare(const Pattern& pattern)
    {
        if (!IsValid(pattern)) return {};
        const auto width = Tiles(pattern.width), height = Tiles(pattern.height);
        RateMapUpdate result{RateMapUpdate::Unchanged, width, height, width, height, 0, 0};
        if (valid_ && SamePattern(pattern, pattern_)) return result;
        const bool recreate = !valid_ || width != width_ || height != height_;
        if (recreate) pixels_.resize(std::size_t(width) * height);

        // Along each axis the tile distances decrease towards the center.
        // Start at each vertical edge and walk inwards. The exact inner and
        // outer spans can only grow, so each horizontal frontier visits each
        // column at most once per sweep. Compare squared distances just like
        // RateAt, including partial edge tiles and exact boundary equality.
        Distances xs, ys;
        const auto cx = DistancesFor(xs, pattern.width, width, pattern.centerX);
        const auto cy = DistancesFor(ys, pattern.height, height, pattern.centerY);
        const float innerSquared = pattern.innerRadius * pattern.innerRadius;
        const float outerSquared = pattern.outerRadius * pattern.outerRadius;

        for (unsigned side = 0; side < 2; ++side)
        {
            Span inner{cx, cx}, outer{cx, cx};
            const auto count = side ? height - cy : cy;
            for (std::uint32_t i = 0; i < count; ++i)
            {
                const auto y = side ? height - i - 1 : i;
                Row next{Expand(outer, xs, width, ys[y], outerSquared),
                         Expand(inner, xs, width, ys[y], innerSquared)};
                auto& old = rows_[y];
                if (!recreate)
                {
                    // Nested regions cannot change membership in opposite
                    // directions. The union of the two differences gives the
                    // exact dirty bounds even when the regions are disjoint.
                    const bool outerChanged = IncludeChange(result, old.outer, next.outer);
                    const bool innerChanged = IncludeChange(result, old.inner, next.inner);
                    if (!outerChanged && !innerChanged) continue;
                }
                old = next;
                auto* row = pixels_.data() + std::size_t(y) * width;
                std::fill_n(row, width, 2);
                if (next.outer.right) std::fill(row + next.outer.left, row + next.outer.right, 1);
                if (next.inner.right) std::fill(row + next.inner.left, row + next.inner.right, 0);
                result.top = std::min(result.top, y);
                result.bottom = std::max(result.bottom, y + 1);
            }
        }
        if (recreate) { result.left = 0; result.right = width; }
        result.kind = recreate ? RateMapUpdate::Recreate
            : result.right > result.left && result.bottom > result.top ? RateMapUpdate::Upload
            : RateMapUpdate::Unchanged;
        pattern_ = pattern; width_ = width; height_ = height; valid_ = true;
        return result;
    }
    const std::uint8_t* Data() const { return pixels_.data(); }
    std::size_t Size() const { return pixels_.size(); }
    void Reset()
    {
        std::vector<std::uint8_t>().swap(pixels_);
        pattern_ = {}; width_ = height_ = 0; valid_ = false;
    }
private:
    static constexpr std::size_t MaxTiles = 16384 / TileSize;
    using Distances = std::array<float, MaxTiles>;
    struct Span { std::uint32_t left, right; };
    struct Row { Span outer, inner; };
    std::array<Row, MaxTiles> rows_{};

    static std::uint32_t DistancesFor(Distances& distances, std::uint32_t pixels,
        std::uint32_t tiles, float center)
    {
        std::uint32_t nearest = 0;
        for (std::uint32_t i = 0; i < tiles; ++i)
        {
            const float lo = float(i * TileSize) / pixels;
            const float hi = float(std::min((i + 1) * TileSize, pixels)) / pixels;
            const float d = 2.f * (std::clamp(center, lo, hi) - center);
            distances[i] = d * d;
            if (distances[i] < distances[nearest]) nearest = i;
        }
        return nearest;
    }

    static Span Expand(Span& cursor, const Distances& x, std::uint32_t width, float y, float radius)
    {
        while (cursor.left && x[cursor.left - 1] + y <= radius) --cursor.left;
        while (cursor.right < width && x[cursor.right] + y <= radius) ++cursor.right;
        return cursor.left < cursor.right ? cursor : Span{width, 0};
    }

    static bool IncludeChange(RateMapUpdate& result, Span a, Span b)
    {
        if (a.left == b.left && a.right == b.right) return false;
        const auto left = a.left == b.left ? std::min(a.right, b.right) : std::min(a.left, b.left);
        const auto right = a.right == b.right ? std::max(a.left, b.left) : std::max(a.right, b.right);
        result.left = std::min(result.left, left);
        result.right = std::max(result.right, right);
        return true;
    }

    std::vector<std::uint8_t> pixels_;
    Pattern pattern_{};
    std::uint32_t width_ = 0, height_ = 0;
    bool valid_ = false;
};
}
