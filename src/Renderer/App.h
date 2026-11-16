#pragma once
#include "SimpleCapture.h"
#include "DirtyRegionVisualizer.h"

class App
{
public:
    App(winrt::Windows::UI::Composition::ContainerVisual root);
    ~App() {}

    winrt::Windows::Graphics::Capture::GraphicsCaptureItem TryStartCaptureFromWindowHandle(HWND hwnd);
    winrt::Windows::Graphics::Capture::GraphicsCaptureItem TryStartCaptureFromMonitorHandle(HMONITOR hmon);
    winrt::Windows::Foundation::IAsyncOperation<winrt::Windows::Graphics::Capture::GraphicsCaptureItem> StartCaptureWithPickerAsync();
    winrt::Windows::Foundation::IAsyncOperation<winrt::Windows::Storage::StorageFile> TakeSnapshotAsync();
    winrt::Windows::Graphics::DirectX::DirectXPixelFormat PixelFormat() { return m_pixelFormat; }
    void PixelFormat(winrt::Windows::Graphics::DirectX::DirectXPixelFormat pixelFormat);

    bool IsCursorEnabled();
    void IsCursorEnabled(bool value);
    bool IsBorderRequired();
    winrt::fire_and_forget IsBorderRequired(bool value);
    bool IncludeSecondaryWindows();
    void IncludeSecondaryWindows(bool value);

    bool VisualizeDirtyRegions();
    void VisualizeDirtyRegions(bool value);
    winrt::Windows::Graphics::Capture::GraphicsCaptureDirtyRegionMode DirtyRegionMode();
    void DirtyRegionMode(winrt::Windows::Graphics::Capture::GraphicsCaptureDirtyRegionMode value);

    winrt::Windows::Foundation::TimeSpan MinUpdateInterval();
    void MinUpdateInterval(winrt::Windows::Foundation::TimeSpan value);

    void StopCapture();
    void InitializeWithWindow(HWND window);
    void SetDesktopViewport(float width, float height, float extension, int edgeDepth);
    void SetQQMusicTint(uint32_t argb);
    uint32_t QQMusicTint() const;
    void SetQQMusicField(uint32_t const* pixels, int strength);
    uint32_t QQMusicFieldHash() const { return m_fieldHash; }

private:
    void StartCaptureFromItem(winrt::Windows::Graphics::Capture::GraphicsCaptureItem item);
    void InitializeObjectWithWindowHandle(winrt::Windows::Foundation::IUnknown const& object);

private:
    winrt::Windows::System::DispatcherQueue m_mainThread{ nullptr };
    winrt::Windows::UI::Composition::Compositor m_compositor{ nullptr };
    winrt::Windows::UI::Composition::ContainerVisual m_root{ nullptr };
    winrt::Windows::UI::Composition::SpriteVisual m_content{ nullptr };
    winrt::Windows::UI::Composition::CompositionSurfaceBrush m_brush{ nullptr };
    winrt::Windows::UI::Composition::SpriteVisual m_edge{ nullptr };
    winrt::Windows::UI::Composition::CompositionVisualSurface m_edgeSurface{ nullptr };
    winrt::Windows::UI::Composition::SpriteVisual m_tint{ nullptr };
    winrt::Windows::UI::Composition::CompositionColorBrush m_tintBrush{ nullptr };
    winrt::com_ptr<ID3D11Device> m_tintDevice;
    winrt::Windows::UI::Composition::CompositionGraphicsDevice m_tintGraphics{ nullptr };
    winrt::Windows::UI::Composition::CompositionDrawingSurface m_tintSurface{ nullptr };
    winrt::Windows::UI::Composition::CompositionSurfaceBrush m_fieldBrush{ nullptr };
    uint32_t m_fieldHash = 0;

    HWND m_mainWindow = nullptr;

    winrt::Windows::Graphics::DirectX::Direct3D11::IDirect3DDevice m_device{ nullptr };
    std::unique_ptr<SimpleCapture> m_capture{ nullptr };
    winrt::Windows::Graphics::DirectX::DirectXPixelFormat m_pixelFormat = winrt::Windows::Graphics::DirectX::DirectXPixelFormat::B8G8R8A8UIntNormalized;
    std::shared_ptr<DirtyRegionVisualizer> m_dirtyRegionVisualizer;

    winrt::com_ptr<IWICImagingFactory2> m_wicFactory;
};
