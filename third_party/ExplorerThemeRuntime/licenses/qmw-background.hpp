// GPL-3.0. Session-local palette, never text, surfaces, or native pointers.
// Matches ShellBackground.cs. Each reader owns its view for the brush lifetime.
#pragma once
#include <array>
#include <chrono>
namespace qmw {
using Color = winrt::Windows::UI::Color;
#ifdef QMW_EXPLORER
namespace comp = winrt::Microsoft::UI::Composition;
namespace queue = winrt::Microsoft::UI::Dispatching;
#else
namespace comp = winrt::Windows::UI::Composition;
namespace queue = winrt::Windows::System;
#endif
struct Frame {
    DWORD words[14]{};
    bool enabled(DWORD bit) const { return (words[1] & bit) != 0; }
    Color at(int i, BYTE alpha) const {
        DWORD v = words[i];
        return {alpha, BYTE(v >> 16), BYTE(v >> 8), BYTE(v)};
    }
};

class Palette {
    volatile DWORD* data = nullptr;
    queue::DispatcherQueueTimer timer{nullptr};
    winrt::event_token token{};
    DWORD revision = 0;
    std::array<comp::CompositionColorGradientStop,5> stops{
        nullptr,nullptr,nullptr,nullptr,nullptr};
public:
    Palette() = default;
    Palette(const Palette&) = delete;
    Palette& operator=(const Palette&) = delete;
    ~Palette() { stop(); if(data) UnmapViewOfFile((const void*)data); }
    void stop() noexcept {
        try {
            if(timer) {timer.Stop(); timer.Tick(token); timer=nullptr;}
        } catch(...) {}
        for(auto& s:stops) s=nullptr;
        revision=0;
    }
    template<class Weak>
    comp::CompositionLinearGradientBrush start(comp::Compositor compositor, Weak weak) {
        stop();
        auto brush = compositor.CreateLinearGradientBrush();
        brush.StartPoint({0,0}); brush.EndPoint({1,0});
        for(int i=0;i<5;i++) {
            stops[i]=compositor.CreateColorGradientStop();
            stops[i].Offset(i*.25f);
            brush.ColorStops().Append(stops[i]);
        }
        if(auto dispatcher=queue::DispatcherQueue::GetForCurrentThread()) {
            timer=dispatcher.CreateTimer();
            timer.Interval(std::chrono::milliseconds(100));
            timer.IsRepeating(true);
            token=timer.Tick([weak](auto&&,auto&&) noexcept {
                try { if(auto self=weak.get()) self->UpdateBackground(false); }
                catch(...) { /* disconnected XAML target */ }
            });
            timer.Start();
        }
        return brush;
    }
    bool read(Frame& f, bool force) {
        if(!data) {
            auto h=OpenFileMappingW(FILE_MAP_READ|FILE_MAP_WRITE,FALSE,L"Local\\Piaoklxt.MusicWallpaper.Background.v1");
            if(h) {
                data=(volatile DWORD*)MapViewOfFile(h, FILE_MAP_READ|FILE_MAP_WRITE,0,0,80);
                CloseHandle(h);
            }
        }
        if(data) {
            DWORD id=data[0];
            if(id & 1) return force;
            MemoryBarrier();
            for(int i=0;i<14;i++) f.words[i]=data[i];
            MemoryBarrier();
            if(data[0]!=id) {f={};return force;}
            if(GetTickCount()-f.words[2]>3500) f={};
        }
        if(!force && revision==f.words[0]) return false;
        revision=f.words[0];
        return true;
    }
    void set(int i, Color color) {
        if(stops[i]) stops[i].Color(color);
    }
    void applied(int channel, DWORD rgb) {
        if(data) {data[17+channel]=rgb & 0xFFFFFF; data[14+channel]=GetTickCount();}
    }
};
}
