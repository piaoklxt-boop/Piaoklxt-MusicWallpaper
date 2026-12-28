#include "pch.h"
#include "App.h"
#include "WallpaperBackground.h"
#include "CaptureSnapshot.h"

namespace winrt
{
    using namespace Windows::Foundation;
    using namespace Windows::Foundation::Metadata;
    using namespace Windows::Graphics::Capture;
    using namespace Windows::Graphics::DirectX;
    using namespace Windows::Graphics::Imaging;
    using namespace Windows::Storage;
    using namespace Windows::Storage::Pickers;
    using namespace Windows::System;
    using namespace Windows::UI;
    using namespace Windows::UI::Composition;
    using namespace Windows::UI::Popups;
}

namespace util
{
    using namespace robmikh::common::desktop;
    using namespace robmikh::common::uwp;
}

App::App(winrt::ContainerVisual root)
{
    m_mainThread = winrt::DispatcherQueue::GetForCurrentThread();
    WINRT_VERIFY(m_mainThread != nullptr);

    m_compositor = root.Compositor();
    m_root = m_compositor.CreateContainerVisual();
    m_content = m_compositor.CreateSpriteVisual();
    m_brush = m_compositor.CreateSurfaceBrush();

    m_root.RelativeSizeAdjustment({ 1, 1 });
    root.Children().InsertAtTop(m_root);

    m_content.AnchorPoint({ 0.5f, 0.5f });
    m_content.RelativeOffsetAdjustment({ 0.5f, 0.5f, 0 });
    m_content.RelativeSizeAdjustment({ 1, 1 });
    m_content.Size({ 0, 0 });
    m_content.Brush(m_brush);
    m_brush.HorizontalAlignmentRatio(0.5f);
    m_brush.VerticalAlignmentRatio(0.5f);
    m_brush.Stretch(winrt::CompositionStretch::Uniform);
    m_root.Children().InsertAtTop(m_content);

    // The edge is a separate opaque color. Never attach a capture surface to it.
    m_edge = m_compositor.CreateSpriteVisual();
    m_edge.Brush(m_compositor.CreateColorBrush(winrt::Color{ 0, 0, 0, 0 }));
    m_edge.IsVisible(false);
    m_root.Children().InsertAtBottom(m_edge);

    // Clip the player's tint to the work area. Taskbar tint belongs to the shell.
    // Only the player frame contributes to the base. Shell opacity stays independent.
    m_tintBrush = m_compositor.CreateColorBrush(winrt::Color{ 0, 0, 0, 0 });
    m_tint = m_compositor.CreateSpriteVisual();
    m_tint.RelativeSizeAdjustment({ 0, 0 });
    m_tint.Brush(m_tintBrush);
    m_tint.IsVisible(false);
    m_root.Children().InsertAtTop(m_tint);

    auto d3dDevice = util::CreateD3D11Device();
    m_tintDevice = d3dDevice;
    auto dxgiDevice = d3dDevice.as<IDXGIDevice>();
    m_device = CreateDirect3DDevice(dxgiDevice.get());

    // Don't bother with a D2D device if we can't use dirty regions
    if (winrt::ApiInformation::IsPropertyPresent(winrt::name_of<winrt::GraphicsCaptureSession>(), L"DirtyRegionMode"))
    {
        m_dirtyRegionVisualizer = std::make_shared<DirtyRegionVisualizer>(d3dDevice);
    }
}

void App::SetQQMusicTint(uint32_t argb)
{
    m_fieldHash = 0;
    m_tint.Brush(m_tintBrush);
    m_tint.Opacity(1);
    auto alpha = static_cast<uint8_t>(std::min(115u, argb >> 24));
    m_tintBrush.Color(winrt::Color{ alpha, static_cast<uint8_t>(argb >> 16),
        static_cast<uint8_t>(argb >> 8), static_cast<uint8_t>(argb) });
    m_tint.IsVisible(alpha != 0);
    m_edgeTint = QQMusicTint();
    RefreshBackground();
}

void App::SetQQMusicField(uint32_t const* pixels, int strength)
{
    if (!m_tintGraphics)
    {
        auto factory = util::CreateD2DFactory();
        auto device = util::CreateD2DDevice(factory, m_tintDevice);
        auto graphics = util::CreateCompositionGraphicsDevice(m_compositor, device.get());
        auto surface = graphics.CreateDrawingSurface({ 64, 40 }, winrt::DirectXPixelFormat::B8G8R8A8UIntNormalized,
            winrt::DirectXAlphaMode::Premultiplied);
        auto brush = m_compositor.CreateSurfaceBrush(surface);
        brush.Stretch(winrt::CompositionStretch::Fill);
        m_tintGraphics = graphics; m_tintSurface = surface; m_fieldBrush = brush;
    }
    auto context = util::SurfaceBeginDraw(m_tintSurface);
    try
    {
        context->SetDpi(96, 96);
        auto properties = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_NONE,
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE));
        winrt::com_ptr<ID2D1Bitmap1> bitmap;
        winrt::check_hresult(context->CreateBitmap(D2D1::SizeU(64, 40), pixels, 64 * 4, &properties, bitmap.put()));
        context->Clear(D2D1::ColorF(0, 0));
        context->DrawBitmap(bitmap.get(), D2D1::RectF(0, 0, 64, 40), 1, D2D1_INTERPOLATION_MODE_LINEAR);
    }
    catch (...) { util::SurfaceEndDraw(m_tintSurface); throw; }
    util::SurfaceEndDraw(m_tintSurface);
    m_tint.Brush(m_fieldBrush);
    m_tint.Opacity(std::clamp(strength, 0, 45) / 100.0f);
    m_tint.IsVisible(strength > 0);
    // Diagnostic checksum of the generated color map actually drawn. No source
    // image is read back; all pixels came from the shared appearance animation.
    uint32_t hash = 2166136261u;
    hash = (hash ^ static_cast<uint32_t>(strength)) * 16777619u;
    for (int i = 0; i < 64 * 40; ++i) hash = (hash ^ pixels[i]) * 16777619u;
    m_fieldHash = hash;
    // Use the generated field at the lower center, never a player control.
    m_edgeTint = ((std::clamp(strength, 0, 45) * 255u + 50) / 100 << 24) |
        (pixels[39 * 64 + 32] & 0xffffff);
    RefreshBackground();
}

uint32_t App::QQMusicTint() const
{
    auto color = m_tintBrush.Color();
    return (static_cast<uint32_t>(color.A) << 24) | (static_cast<uint32_t>(color.R) << 16) |
        (static_cast<uint32_t>(color.G) << 8) | color.B;
}

void App::RefreshBackground()
{
    auto color = m_capture ? WallpaperBackground::WithTint(m_capture->Background(), m_edgeTint) : 0;
    if (m_extend && color)
    {
        auto brush = m_edge.Brush().as<winrt::CompositionColorBrush>();
        brush.Color(winrt::Color{ 255, static_cast<uint8_t>(color >> 16),
            static_cast<uint8_t>(color >> 8), static_cast<uint8_t>(color) });
    }
    m_edge.IsVisible(m_extend && color != 0);
}

uint32_t App::EdgeColor() const
{
    if (!m_edge.IsVisible()) return 0;
    auto brush = m_edge.Brush().try_as<winrt::CompositionColorBrush>();
    if (!brush) return 0;
    auto c = brush.Color();
    return (uint32_t(c.A) << 24) | (uint32_t(c.R) << 16) | (uint32_t(c.G) << 8) | c.B;
}

void App::SetDesktopViewport(float width, float height, float extension)
{
    // The extension has no surface brush and accepts no player geometry.
    m_content.AnchorPoint({ 0, 0 });
    m_content.RelativeOffsetAdjustment({ 0, 0, 0 });
    m_content.RelativeSizeAdjustment({ 0, 0 });
    m_content.Size({ width, height });
    m_tint.Size({ width, height });
    m_edge.Offset({ 0, height, 0 });
    m_edge.Size({ width, std::max(0.0f, extension) });
    m_extend = extension > 0;
    if (m_capture) m_capture->EnableBackground(m_extend);
    RefreshBackground();
}

winrt::GraphicsCaptureItem App::TryStartCaptureFromWindowHandle(HWND hwnd)
{
    winrt::GraphicsCaptureItem item{ nullptr };
    try
    {
        item = util::CreateCaptureItemForWindow(hwnd);
        StartCaptureFromItem(item);
    }
    catch (winrt::hresult_error const& error)
    {
        MessageBoxW(m_mainWindow,
            error.message().c_str(),
            L"Win32CaptureSample",
            MB_OK | MB_ICONERROR);
    }
    return item;
}

winrt::GraphicsCaptureItem App::TryStartCaptureFromMonitorHandle(HMONITOR hmon)
{
    winrt::GraphicsCaptureItem item{ nullptr };
    try
    {
        item = util::CreateCaptureItemForMonitor(hmon);
        StartCaptureFromItem(item);
    }
    catch (winrt::hresult_error const& error)
    {
        MessageBoxW(m_mainWindow,
            error.message().c_str(),
            L"Win32CaptureSample",
            MB_OK | MB_ICONERROR);
    }
    return item;
}

winrt::IAsyncOperation<winrt::GraphicsCaptureItem> App::StartCaptureWithPickerAsync()
{
    auto capturePicker = winrt::GraphicsCapturePicker();
    InitializeObjectWithWindowHandle(capturePicker);
    auto item = co_await capturePicker.PickSingleItemAsync();
    if (item)
    {
        // We might resume on a different thread, so let's resume execution on the
        // main thread. This is important because SimpleCapture uses 
        // Direct3D11CaptureFramePool::Create, which requires the existence of
        // a DispatcherQueue. See CaptureSnapshot for an example that uses 
        // Direct3D11CaptureFramePool::CreateFreeThreaded, which doesn't now have this
        // requirement. See the README if you're unsure of which version of 'Create' to use.
        co_await wil::resume_foreground(m_mainThread);
        StartCaptureFromItem(item);
    }

    co_return item;
}

winrt::IAsyncOperation<winrt::StorageFile> App::TakeSnapshotAsync()
{
    // Use what we're currently capturing
    if (m_capture == nullptr)
    {
        co_return nullptr;
    }
    auto item = m_capture->CaptureItem();

    // Ask the user where they want to save the snapshot.
    auto savePicker = winrt::FileSavePicker();
    InitializeObjectWithWindowHandle(savePicker);
    savePicker.SuggestedStartLocation(winrt::PickerLocationId::PicturesLibrary);
    savePicker.SuggestedFileName(L"snapshot");
    savePicker.DefaultFileExtension(L".png");
    savePicker.FileTypeChoices().Clear();
    savePicker.FileTypeChoices().Insert(L"PNG image", winrt::single_threaded_vector<winrt::hstring>({ L".png" }));
    savePicker.FileTypeChoices().Insert(L"JPG image", winrt::single_threaded_vector<winrt::hstring>({ L".jpg" }));
    savePicker.FileTypeChoices().Insert(L"JXR image", winrt::single_threaded_vector<winrt::hstring>({ L".jxr" }));
    auto file = co_await savePicker.PickSaveFileAsync();
    if (file == nullptr)
    {
        co_return nullptr;
    }

    // Decide on the pixel format depending on the image type
    auto fileExtension = file.FileType();
    winrt::guid fileFormatGuid = {};
    winrt::guid bitmapPixelFormat = {};
    winrt::DirectXPixelFormat pixelFormat;
    if (fileExtension == L".png")
    {
        fileFormatGuid = GUID_ContainerFormatPng;
        bitmapPixelFormat = GUID_WICPixelFormat32bppBGRA;
        pixelFormat = winrt::DirectXPixelFormat::B8G8R8A8UIntNormalized;
    }
    else if (fileExtension == L".jpg" || fileExtension == L".jpeg")
    {
        fileFormatGuid = GUID_ContainerFormatJpeg;
        bitmapPixelFormat = GUID_WICPixelFormat32bppBGRA;
        pixelFormat = winrt::DirectXPixelFormat::B8G8R8A8UIntNormalized;
    }
    else if (fileExtension == L".jxr")
    {
        fileFormatGuid = GUID_ContainerFormatWmp;
        bitmapPixelFormat = GUID_WICPixelFormat64bppRGBAHalf;
        pixelFormat = winrt::DirectXPixelFormat::R16G16B16A16Float;
    }
    else
    {
        // Unsupported
        co_await wil::resume_foreground(m_mainThread);
        MessageBoxW(nullptr,
            L"Unsupported file format!",
            L"Win32CaptureSample",
            MB_OK | MB_ICONERROR);
        co_return nullptr;
    }

    // Ensure WIC
    if (!m_wicFactory)
    {
        m_wicFactory = util::CreateWICFactory();
    }

    // Take the snapshot
    auto texture = co_await CaptureSnapshot::TakeAsync(m_device, item, pixelFormat);

    {
        // Get the file stream
        auto randomAccessStream = co_await file.OpenAsync(winrt::FileAccessMode::ReadWrite);
        auto streamUnknown = randomAccessStream.as<IUnknown>();
        winrt::com_ptr<IStream> stream;
        winrt::check_hresult(CreateStreamOverRandomAccessStream(streamUnknown.get(), winrt::guid_of<IStream>(), stream.put_void()));

        // Initialize the encoder
        winrt::com_ptr<IWICBitmapEncoder> encoder;
        winrt::check_hresult(m_wicFactory->CreateEncoder(fileFormatGuid, nullptr, encoder.put()));
        winrt::check_hresult(encoder->Initialize(stream.get(), WICBitmapEncoderNoCache));
        winrt::com_ptr<IWICBitmapFrameEncode> frame;
        winrt::com_ptr<IPropertyBag2> props;
        winrt::check_hresult(encoder->CreateNewFrame(frame.put(), props.put()));

        // Encode the image
        D3D11_TEXTURE2D_DESC desc = {};
        texture->GetDesc(&desc);
        auto bytes = util::CopyBytesFromTexture(texture);
        auto bytesPerPixel = util::GetBytesPerPixel(desc.Format);
        auto stride = static_cast<uint32_t>(bytesPerPixel) * desc.Width;
        auto bufferSize = stride * desc.Height;

        winrt::check_hresult(frame->Initialize(props.get()));
        winrt::check_hresult(frame->SetSize(desc.Width, desc.Height));
        winrt::guid targetFormat = bitmapPixelFormat;
        winrt::check_hresult(frame->SetPixelFormat(reinterpret_cast<WICPixelFormatGUID*>(&targetFormat)));
        if (targetFormat != bitmapPixelFormat)
        {
            // We must convert the image, but we should only really be converting to a single format.
            if (targetFormat != winrt::guid(GUID_WICPixelFormat24bppBGR))
            {
                throw winrt::hresult_error(E_FAIL, L"Unsupported pixel format!");
            }
            uint32_t convertedBytesPerPixel = 3;
            uint32_t convertedStride = convertedBytesPerPixel * desc.Width;
            uint32_t convertedBufferSize = convertedStride * desc.Height;

            winrt::com_ptr<IWICFormatConverter> converter;
            winrt::check_hresult(m_wicFactory->CreateFormatConverter(converter.put()));
            winrt::com_ptr<IWICBitmap> bitmap;
            winrt::check_hresult(m_wicFactory->CreateBitmapFromMemory(desc.Width, desc.Height, bitmapPixelFormat, stride, bufferSize, bytes.data(), bitmap.put()));

            winrt::check_hresult(converter->Initialize(bitmap.get(), targetFormat, WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeMedianCut));

            bytes = std::vector<byte>(convertedBufferSize, 0);
            winrt::check_hresult(converter->CopyPixels(nullptr, convertedStride, convertedBufferSize, bytes.data()));
            bytesPerPixel = convertedBytesPerPixel;
            stride = convertedStride;
            bufferSize = convertedBufferSize;
        }
        // TODO: Metadata

        winrt::check_hresult(frame->WritePixels(desc.Height, stride, bufferSize, bytes.data()));
        winrt::check_hresult(frame->Commit());
        winrt::check_hresult(encoder->Commit());
    }

    co_return file;
}

void App::StartCaptureFromItem(winrt::GraphicsCaptureItem item)
{
    m_capture = std::make_unique<SimpleCapture>(m_device, m_dirtyRegionVisualizer, item, m_pixelFormat);

    auto surface = m_capture->CreateSurface(m_compositor);
    m_brush.Surface(surface);

    RefreshBackground();
    m_capture->StartCapture(m_mainWindow);
}

void App::InitializeObjectWithWindowHandle(winrt::Windows::Foundation::IUnknown const& object)
{
    if (m_mainWindow == nullptr)
    {
        throw winrt::hresult_error(E_FAIL, L"App hasn't been properly initialized!");
    }

    // Provide the window handle to the pickers (explicit HWND initialization)
    auto initializer = object.as<util::IInitializeWithWindow>();
    winrt::check_hresult(initializer->Initialize(m_mainWindow));
}

void App::StopCapture()
{
    if (m_capture)
    {
        m_capture->Close();
        m_capture = nullptr;
        RefreshBackground();
        m_brush.Surface(nullptr);
    }
}

void App::InitializeWithWindow(HWND window)
{
    m_mainWindow = window;
}

bool App::IsCursorEnabled()
{
    if (m_capture != nullptr)
    {
        return m_capture->IsCursorEnabled();
    }
    return false;
}

void App::IsCursorEnabled(bool value)
{
    if (m_capture != nullptr)
    {
        m_capture->IsCursorEnabled(value);
    }
}

void App::PixelFormat(winrt::DirectXPixelFormat pixelFormat)
{
    m_pixelFormat = pixelFormat;
    if (m_capture)
    {
        m_capture->SetPixelFormat(pixelFormat);
    }
}


bool App::IsBorderRequired()
{
    if (m_capture != nullptr)
    {
        return m_capture->IsBorderRequired();
    }
    return false;
}

void App::IsBorderRequired(bool value)
{
    if (m_capture != nullptr)
    {
        m_capture->IsBorderRequired(value);
    }
}

bool App::IncludeSecondaryWindows()
{
    if (m_capture != nullptr)
    {
        return m_capture->IncludeSecondaryWindows();
    }
    return false;
}

void App::IncludeSecondaryWindows(bool value)
{
    if (m_capture != nullptr)
    {
        m_capture->IncludeSecondaryWindows(value);
    }
}

bool App::VisualizeDirtyRegions()
{
    if (m_capture != nullptr)
    {
        return m_capture->VisualizeDirtyRegions();
    }
    return false;
}

void App::VisualizeDirtyRegions(bool value)
{
    if (m_capture != nullptr)
    {
        m_capture->VisualizeDirtyRegions(value);
    }
}

winrt::GraphicsCaptureDirtyRegionMode App::DirtyRegionMode()
{
    if (m_capture != nullptr)
    {
        return m_capture->DirtyRegionMode();
    }
    return winrt::GraphicsCaptureDirtyRegionMode::ReportOnly;
}

void App::DirtyRegionMode(winrt::GraphicsCaptureDirtyRegionMode value)
{
    if (m_capture != nullptr)
    {
        m_capture->DirtyRegionMode(value);
    }
}

winrt::TimeSpan App::MinUpdateInterval()
{
    if (m_capture != nullptr)
    {
        return m_capture->MinUpdateInterval();
    }
    return winrt::TimeSpan{ 0 };
}

void App::MinUpdateInterval(winrt::TimeSpan value)
{
    if (m_capture != nullptr)
    {
        m_capture->MinUpdateInterval(value);
    }
}
