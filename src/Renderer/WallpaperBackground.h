#pragma once
#include <algorithm>
#include <array>
#include <cstdint>

// One representative opaque color from a narrow band just inside the player.
// Reject transparent margins, high contrast glyphs and isolated bright patches.
// Return zero (no update) if there is too little usable background.
namespace WallpaperBackground
{
    constexpr unsigned Rows = 5;
    constexpr unsigned Inset = 4;

    inline uint32_t Estimate(const uint8_t* data, unsigned pitch, unsigned width) noexcept
    {
        constexpr unsigned columns = 63;
        if (!data || width < 128 || pitch / 4 < width) return 0;
        std::array<uint32_t, columns> colors{};
        unsigned count = 0;
        const unsigned margin = width / 16;
        for (unsigned i = 0; i < columns; ++i)
        {
            unsigned x = margin + i * (width - 2 * margin) / (columns - 1);
            unsigned sum[3]{}, low[3]{255,255,255}, high[3]{};
            bool flat = true;
            for (unsigned y = 0; y < Rows && flat; ++y)
            {
                auto pixel = data + y * pitch + (x - 2) * 4;
                for (unsigned j = 0; j < 5; ++j, pixel += 4)
                {
                    if (pixel[3] < 250) { flat = false; break; }
                    for (unsigned k = 0; k < 3; ++k)
                    {
                        unsigned v = pixel[k];
                        sum[k] += v;
                        low[k] = std::min(low[k], v);
                        high[k] = std::max(high[k], v);
                        if (high[k] - low[k] > 12) flat = false;
                    }
                }
            }
            if (!flat) continue;
            uint32_t rgb = 0xff000000u;
            for (unsigned k = 0; k < 3; ++k) rgb |= ((sum[k] + 12) / 25) << (8 * k);
            colors[count++] = rgb;
        }
        if (count < columns / 3) return 0;
        // Pick a real patch minimizing total RGB distance. Never synthesize
        // a gray midpoint between an album cover and the background.
        unsigned best = ~0u;
        uint32_t selected = 0;
        for (unsigned i = 0; i < count; ++i)
        {
            unsigned score = 0;
            for (unsigned j = 0; j < count; ++j)
                for (unsigned shift = 0; shift < 24; shift += 8)
                {
                    unsigned a = (colors[i] >> shift) & 255, b = (colors[j] >> shift) & 255;
                    score += a > b ? a - b : b - a;
                }
            if (score < best) { best = score; selected = colors[i]; }
        }
        return selected;
    }

    inline uint32_t WithTint(uint32_t base, uint32_t tint) noexcept
    {
        if (!base) return 0;
        const unsigned a = tint >> 24;
        uint32_t result = 0xff000000u;
        for (unsigned shift = 0; shift < 24; shift += 8)
            result |= ((((base >> shift) & 255) * (255 - a) +
                ((tint >> shift) & 255) * a + 127) / 255) << shift;
        return result;
    }
}
