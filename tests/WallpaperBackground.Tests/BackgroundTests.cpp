#include "../../src/Renderer/WallpaperBackground.h"
#include <cstdio>

int main()
{
    using namespace WallpaperBackground;
    constexpr unsigned width = 512, stride = 528;
    uint32_t pixels[Rows][stride]{};
    auto read = [&] { return Estimate(reinterpret_cast<const uint8_t*>(pixels), sizeof(pixels[0]), width); };
    if (read() || Estimate(nullptr, 0, 0)) return 1;
    for (auto bg : {0xffd7d9ffu, 0xff182041u, 0xff000000u, 0xffffffffu})
    {
        for (auto& row : pixels)
            for (unsigned x=0; x<width; ++x)
                row[x] = x<25 ? 0 : x<120 ? 0xff951234 : bg;
        // Thin progress lines, stripes of text and a flat button.
        for (unsigned x=140; x<245; ++x) pixels[1][x] = 0xff00ff00;
        for (auto& row : pixels)
            for (unsigned x=380; x<420; ++x) row[x] = x%2 ? 0xff444444 : 0xffbbbbbb;
        if (read() != bg) return 2;
    }
    for (auto& row : pixels)
        for (unsigned x=0; x<width; ++x) row[x] = x%2 ? 0xff000000 : 0xffffffff;
    if (read()) return 3;
    if (WithTint(0,0x81ffffff) || WithTint(0xff000000,0x80ffffff) != 0xff808080 ||
        WithTint(0xffd7d9ff,0x00000000) != 0xffd7d9ff) return 4;
    std::puts("PASS wallpaper background, row pitch, controls, transparent borders, unavailable frame and tint");
}
