#include "pch.h"
#include "App.h"
#include "SampleWindow.h"
#include "WindowList.h"
#include "MonitorList.h"

namespace winrt
{
    using namespace Windows::Foundation;
    using namespace Windows::Foundation::Metadata;
    using namespace Windows::Graphics::Capture;
    using namespace Windows::Graphics::DirectX;
    using namespace Windows::System;
    using namespace Windows::UI;
    using namespace Windows::UI::Composition;
    using namespace Windows::UI::Composition::Desktop;
}

namespace util
{
    using namespace robmikh::common::desktop::controls;
}

const std::wstring SampleWindow::ClassName = L"Win32CaptureSample.SampleWindow";
std::once_flag SampleWindowClassRegistration;

const std::wstring WindowsUniversalContract = L"Windows.Foundation.UniversalApiContract";

extern void RuntimeLog(wchar_t const* message);

void SampleWindow::RegisterWindowClass()
{
    auto instance = winrt::check_pointer(GetModuleHandleW(nullptr));
    WNDCLASSEX wcex = {};
    wcex.cbSize = sizeof(wcex);
    wcex.style = CS_HREDRAW | CS_VREDRAW;
    wcex.lpfnWndProc = WndProc;
    wcex.hInstance = instance;
    wcex.hIcon = LoadIconW(instance, IDI_APPLICATION);
    wcex.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wcex.hbrBackground = (HBRUSH)(COLOR_WINDOW + 1);
    wcex.lpszClassName = ClassName.c_str();
    wcex.hIconSm = LoadIconW(wcex.hInstance, IDI_APPLICATION);
    winrt::check_bool(RegisterClassExW(&wcex));
}

SampleWindow::SampleWindow(int width, int height, std::shared_ptr<App> app)
{
    auto instance = winrt::check_pointer(GetModuleHandleW(nullptr));

    std::call_once(SampleWindowClassRegistration, []() { RegisterWindowClass(); });

    auto exStyle = WS_EX_TOOLWINDOW | WS_EX_LAYERED;
    // Stay hidden until the first captured frame is ready.  Showing this window
    // during WGC startup was the white desktop flash seen after logon.
    auto style = WS_POPUP;

    RECT rect = { 0, 0, width, height };
    winrt::check_bool(AdjustWindowRectEx(&rect, style, false, exStyle));
    auto adjustedWidth = rect.right - rect.left;
    auto adjustedHeight = rect.bottom - rect.top;

    winrt::check_bool(CreateWindowExW(exStyle, ClassName.c_str(), L"Win32CaptureSample", style,
        CW_USEDEFAULT, CW_USEDEFAULT, adjustedWidth, adjustedHeight, nullptr, nullptr, instance, this));
    WINRT_ASSERT(m_window);

    m_app = app;
    m_app->InitializeWithWindow(m_window);
    m_width = width;
    m_height = height;
    wchar_t option[16] = {};
    if (GetEnvironmentVariableW(L"QQMUSIC_WALLPAPER_EXTEND_BOTTOM", option, ARRAYSIZE(option)) == 1)
        m_extendBottom = option[0] == L'1';

    // A layered window remains invisible until its alpha has been initialized.
    SetLayeredWindowAttributes(m_window, 0, 255, LWA_ALPHA);
}

bool SampleWindow::AttachToDesktop()
{
    auto progman = FindWindowW(L"Progman", nullptr);
    if (!progman)
    {
        RuntimeLog(L"desktop attach failed: Progman not found");
        return false;
    }

    // Windows 11 24H2+ uses a "raised desktop": SHELLDLL_DefView is a
    // transparent layered child of Progman, and WorkerW paints the static
    // wallpaper below it.  0x052C (0xD, 1) creates/enables that layout.  Do
    // not follow it with (0xD, 0): that tears the layout back down and was the
    // reason an earlier renderer disappeared a few seconds after startup.
    DWORD_PTR messageResult = 0;
    SendMessageTimeoutW(progman, 0x052C, 0xD, 1, SMTO_NORMAL, 1000, &messageResult);

    auto shellView = FindWindowExW(progman, nullptr, L"SHELLDLL_DefView", nullptr);
    auto worker = FindWindowExW(progman, nullptr, L"WorkerW", nullptr);
    if (!shellView || !worker)
    {
        RuntimeLog(L"desktop attach failed: raised desktop children not found");
        return false;
    }

    // Keep the renderer owned by persistent Progman.  WorkerW may be recreated
    // after an Explorer/theme transition, so parenting to WorkerW would let the
    // shell destroy the renderer along with that background host.
    SetParent(m_window, progman);
    auto style = GetWindowLongPtrW(m_window, GWL_STYLE);
    style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_POPUP);
    style |= WS_CHILD | WS_VISIBLE;
    SetWindowLongPtrW(m_window, GWL_STYLE, style);

    RECT desktopRect = {};
    GetWindowRect(progman, &desktopRect);
    if (!SetWindowPos(m_window, shellView, -desktopRect.left, -desktopRect.top,
        m_width, m_height, SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOACTIVATE))
    {
        RuntimeLog(L"desktop attach failed: renderer z-order update failed");
        return false;
    }

    // A captured frame alone cannot establish that the desktop can display it.
    BYTE alpha = 0;
    DWORD flags = 0;
    COLORREF key = 0;
    if (!GetLayeredWindowAttributes(m_window, &key, &alpha, &flags) ||
        !(flags & LWA_ALPHA) || alpha != 255)
    {
        RuntimeLog(L"desktop attach failed: layered window alpha unavailable");
        return false;
    }

    // Exact child order, front to back: icons, live renderer, static wallpaper.
    if (!SetWindowPos(worker, m_window, 0, 0, 0, 0,
        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE))
    {
        RuntimeLog(L"desktop attach failed: WorkerW z-order update failed");
        return false;
    }

    wchar_t detail[256] = {};
    swprintf_s(detail, ARRAYSIZE(detail),
        L"renderer attached between shell view=%p and WorkerW=%p under Progman=%p",
        shellView, worker, progman);
    RuntimeLog(detail);
    UpdateDesktopViewport();
    return true;
}

void SampleWindow::UpdateDesktopViewport()
{
    RECT work = {};
    if (!SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0)) return;
    MONITORINFO monitor{ sizeof(monitor) };
    if (!GetMonitorInfoW(MonitorFromRect(&work, MONITOR_DEFAULTTOPRIMARY), &monitor)) return;
    int extension = m_extendBottom ? std::max(0L, monitor.rcMonitor.bottom - work.bottom) : 0;
    m_width = work.right - work.left;
    m_height = work.bottom - work.top + extension;
    m_app->SetDesktopViewport(static_cast<float>(m_width), static_cast<float>(work.bottom - work.top),
        static_cast<float>(extension));
    auto parent = GetParent(m_window);
    if (!parent) return;
    POINT origin{ work.left, work.top };
    ScreenToClient(parent, &origin);
    SetWindowPos(m_window, nullptr, origin.x, origin.y, m_width, m_height, SWP_NOZORDER | SWP_NOACTIVATE);
}

SampleWindow::~SampleWindow()
{
    m_windows.reset();
}

LRESULT SampleWindow::MessageHandler(UINT const message, WPARAM const wparam, LPARAM const lparam)
{
    static const UINT edgeSettings = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.EdgeSettings.v1");
    static const UINT edgeColor = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.EdgeColor.v1");
    static const UINT edgeQuery = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.EdgeColor.Query.v1");
    if (edgeQuery && message == edgeQuery && m_app) return static_cast<LRESULT>(m_app->EdgeColor());
    if (edgeColor && message == edgeColor && m_app)
    {
        m_app->SetEdgeColor(static_cast<uint32_t>(wparam));
        return 0;
    }
    static const UINT tintSettings = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.QQMusicTint.v1");
    static const UINT tintQuery = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.QQMusicTint.Query.v1");
    static const UINT fieldQuery = RegisterWindowMessageW(L"PiaoklxtMusicWallpaper.QQMusicTint.FieldHash.v1");
    if (message == fieldQuery && m_app) return static_cast<LRESULT>(m_app->QQMusicFieldHash());
    if (message == WM_COPYDATA && m_app && lparam)
    {
        auto packet = reinterpret_cast<COPYDATASTRUCT const*>(lparam);
        if (packet->dwData != 0x51544631 || packet->cbData != 4 + 64 * 40 * 4 || !packet->lpData) return FALSE;
        auto values = static_cast<uint32_t const*>(packet->lpData);
        if (values[0] > 45) return FALSE;
        try { m_app->SetQQMusicField(values + 1, static_cast<int>(values[0])); return TRUE; }
        catch (winrt::hresult_error const&) { return FALSE; }
    }
    if (message == tintSettings && m_app)
    {
        m_app->SetQQMusicTint(static_cast<uint32_t>(wparam));
        return 0;
    }
    // Read-only diagnostic reports the actual composition brush, not a receipt.
    if (message == tintQuery && m_app) return static_cast<LRESULT>(m_app->QQMusicTint());
    if (message == edgeSettings && m_app)
    {
        m_extendBottom = wparam != 0;
        UpdateDesktopViewport();
        return 0;
    }
    if ((message == WM_DISPLAYCHANGE || message == WM_SETTINGCHANGE) && m_app)
        UpdateDesktopViewport();
    if (message == WM_CLOSE)
    {
        // The controller owns renderer lifetime through its job object.  Ignore
        // shell cleanup broadcasts that are not an explicit controller exit.
        RuntimeLog(L"ignored WM_CLOSE");
        return 0;
    }
    if (message == WM_DESTROY) RuntimeLog(L"received WM_DESTROY");
    if (message == WM_NCDESTROY)
    {
        RuntimeLog(L"received WM_NCDESTROY; exiting renderer for controller recovery");
        PostQuitMessage(0);
    }
    switch (message)
    {
    case WM_COMMAND:
    {
        auto command = HIWORD(wparam);
        auto hwnd = (HWND)lparam;
        switch (command)
        {
        case CBN_SELCHANGE:
            {
                auto index = SendMessageW(hwnd, CB_GETCURSEL, 0, 0);
                if (hwnd == m_windowComboBox)
                {
                    auto window = m_windows->GetCurrentWindows()[index];
                    auto item = m_app->TryStartCaptureFromWindowHandle(window.WindowHandle);
                    if (item != nullptr)
                    {
                        OnCaptureStarted(item, CaptureType::ProgrammaticWindow);
                    }
                    else
                    {
                        StopCapture();
                    }
                }
                else if (hwnd == m_monitorComboBox)
                {
                    auto monitor = m_monitors->GetCurrentMonitors()[index];
                    auto item = m_app->TryStartCaptureFromMonitorHandle(monitor.MonitorHandle);
                    if (item != nullptr)
                    {
                        OnCaptureStarted(item, CaptureType::ProgrammaticMonitor);
                    }
                    else
                    {
                        StopCapture();
                    }
                }
                else if (hwnd == m_pixelFormatComboBox)
                {
                    auto pixelFormatData = m_pixelFormats[index];
                    m_app->PixelFormat(pixelFormatData.PixelFormat);
                }
                else if (hwnd == m_dirtyRegionModeComboBox)
                {
                    auto mode = m_dirtyRegionModes[index];
                    m_app->DirtyRegionMode(mode.Mode);
                }
                else if (hwnd == m_minUpdateIntervalComboBox)
                {
                    auto interval = m_updateIntervals[index];
                    m_app->MinUpdateInterval(interval.Interval);
                }
            }
            break;
        case BN_CLICKED:
            {
                if (hwnd == m_pickerButton)
                {
                    OnPickerButtonClicked();
                }
                else if (hwnd == m_stopButton)
                {
                    StopCapture();
                }
                else if (hwnd == m_snapshotButton)
                {
                    OnSnapshotButtonClicked();
                }
                else if (hwnd == m_cursorCheckBox)
                {
                    auto value = SendMessageW(m_cursorCheckBox, BM_GETCHECK, 0, 0) == BST_CHECKED;
                    m_app->IsCursorEnabled(value);
                }
                else if (hwnd == m_captureExcludeCheckBox)
                {
                    auto value = SendMessageW(m_captureExcludeCheckBox, BM_GETCHECK, 0, 0) == BST_CHECKED;
                    winrt::check_bool(SetWindowDisplayAffinity(m_window, value ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE));
                }
                else if (hwnd == m_borderRequiredCheckBox)
                {
                    auto value = SendMessageW(m_borderRequiredCheckBox, BM_GETCHECK, 0, 0) == BST_CHECKED;
                    m_app->IsBorderRequired(value);
                }
                else if (hwnd == m_secondaryWindowsCheckBox)
                {
                    auto value = SendMessageW(m_secondaryWindowsCheckBox, BM_GETCHECK, 0, 0) == BST_CHECKED;
                    m_app->IncludeSecondaryWindows(value);
                }
                else if (hwnd == m_visualizeDirtyRegionCheckBox)
                {
                    auto value = SendMessageW(m_visualizeDirtyRegionCheckBox, BM_GETCHECK, 0, 0) == BST_CHECKED;
                    m_app->VisualizeDirtyRegions(value);
                }
            }
            break;
        }
    }
    break;
    case WM_DISPLAYCHANGE:
        if (m_monitors)
        {
            m_monitors->Update();
        }
        break;
    case WM_CTLCOLORSTATIC:
        return util::StaticControlColorMessageHandler(wparam, lparam);
    default:
        return base_type::MessageHandler(message, wparam, lparam);
    }

    return 0;
}

void SampleWindow::OnCaptureStarted(winrt::GraphicsCaptureItem const& item, CaptureType captureType)
{
    m_itemClosedRevoker.revoke();
    m_itemClosedRevoker = item.Closed(winrt::auto_revoke, { this, &SampleWindow::OnCaptureItemClosed });
    SetSubTitle(std::wstring(item.DisplayName()));
    switch (captureType)
    {
    case CaptureType::ProgrammaticWindow:
        SendMessageW(m_monitorComboBox, CB_SETCURSEL, -1, 0);
        if (m_isSecondaryWindowsFeaturePresent)
        {
            EnableWindow(m_secondaryWindowsCheckBox, true);
        }
        break;
    case CaptureType::ProgrammaticMonitor:
        SendMessageW(m_windowComboBox, CB_SETCURSEL, -1, 0);
        if (m_isSecondaryWindowsFeaturePresent)
        {
            EnableWindow(m_secondaryWindowsCheckBox, false);
        }
        break;
    case CaptureType::Picker:
        SendMessageW(m_windowComboBox, CB_SETCURSEL, -1, 0);
        SendMessageW(m_monitorComboBox, CB_SETCURSEL, -1, 0);
        if (m_isSecondaryWindowsFeaturePresent)
        {
            // Check to see if the item is a window
            if (auto windowItem = item.try_as<IWindowGraphicsCaptureItemInterop>())
            {
                EnableWindow(m_secondaryWindowsCheckBox, true);
            }
            else
            {
                EnableWindow(m_secondaryWindowsCheckBox, false);
            }
        }
        break;
    }
    SendMessageW(m_cursorCheckBox, BM_SETCHECK, BST_CHECKED, 0);
    SendMessageW(m_borderRequiredCheckBox, BM_SETCHECK, BST_CHECKED, 0);
    SendMessageW(m_visualizeDirtyRegionCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);
    SendMessageW(m_dirtyRegionModeComboBox, CB_SETCURSEL, 0, 0);
    SendMessageW(m_minUpdateIntervalComboBox, CB_SETCURSEL, 0, 0);
    EnableWindow(m_stopButton, true);
    EnableWindow(m_snapshotButton, true);
}

winrt::fire_and_forget SampleWindow::OnPickerButtonClicked()
{
    auto selectedItem = co_await m_app->StartCaptureWithPickerAsync();

    if (selectedItem)
    {
        OnCaptureStarted(selectedItem, CaptureType::Picker);
    }
}

winrt::fire_and_forget SampleWindow::OnSnapshotButtonClicked()
{
    auto file = co_await m_app->TakeSnapshotAsync();
    if (file != nullptr)
    {
        co_await winrt::Launcher::LaunchFileAsync(file);
    }
}

// Not DPI aware but could be by multiplying the constants based on the monitor scale factor
void SampleWindow::CreateControls(HINSTANCE instance)
{
    // Programmatic capture
    auto isWin32ProgrammaticPresent = winrt::ApiInformation::IsApiContractPresent(WindowsUniversalContract, 8);
    auto win32ProgrammaticStyle = isWin32ProgrammaticPresent ? 0 : WS_DISABLED;

    // Cursor capture
    auto isCursorEnablePresent = winrt::ApiInformation::IsApiContractPresent(WindowsUniversalContract, 9);
    auto cursorEnableStyle = isCursorEnablePresent ? 0 : WS_DISABLED;

    // Window exclusion
    auto isWin32CaptureExcludePresent = winrt::ApiInformation::IsApiContractPresent(WindowsUniversalContract, 9);

    // Border configuration
    auto isBorderRequiredPresent = winrt::ApiInformation::IsPropertyPresent(winrt::name_of<winrt::GraphicsCaptureSession>(), L"IsBorderRequired");
    auto borderEnableSytle = isBorderRequiredPresent ? 0 : WS_DISABLED;

    // Dirty region mode
    auto isDirtyRegionModePresent = winrt::ApiInformation::IsPropertyPresent(winrt::name_of<winrt::GraphicsCaptureSession>(), L"DirtyRegionMode");
    auto dirtyRegionStyle = isDirtyRegionModePresent ? 0 : WS_DISABLED;

    // Min update interval
    auto isMinUpdateIntervalPresent = winrt::ApiInformation::IsPropertyPresent(winrt::name_of<winrt::GraphicsCaptureSession>(), L"MinUpdateInterval");
    auto minUpdateIntervalStyle = isMinUpdateIntervalPresent ? 0 : WS_DISABLED;

    // Secondary windows configuration
    m_isSecondaryWindowsFeaturePresent = winrt::ApiInformation::IsPropertyPresent(winrt::name_of<winrt::GraphicsCaptureSession>(), L"IncludeSecondaryWindows");

    auto controls = util::StackPanel(m_window, instance, 10, 10, 40, 200, 30);

    auto windowLabel = controls.CreateControl(util::ControlType::Label, L"Windows:");

    // Create window combo box
    m_windowComboBox = controls.CreateControl(util::ControlType::ComboBox, L"", win32ProgrammaticStyle);

    // Populate window combo box and register for updates
    m_windows->RegisterComboBoxForUpdates(m_windowComboBox);

    auto monitorLabel = controls.CreateControl(util::ControlType::Label, L"Displays:");

    // Create monitor combo box
    m_monitorComboBox = controls.CreateControl(util::ControlType::ComboBox, L"", win32ProgrammaticStyle);

    // Populate monitor combo box
    m_monitors->RegisterComboBoxForUpdates(m_monitorComboBox);

    // Create picker button
    m_pickerButton = controls.CreateControl(util::ControlType::Button, L"Open Picker");

    // Create stop capture button
    m_stopButton = controls.CreateControl(util::ControlType::Button, L"Stop Capture", WS_DISABLED);

    // Create independent snapshot button
    m_snapshotButton = controls.CreateControl(util::ControlType::Button, L"Take Snapshot", WS_DISABLED);

    auto pixelFormatLabel = controls.CreateControl(util::ControlType::Label, L"Pixel Format:");

    // Create pixel format combo box
    m_pixelFormatComboBox = controls.CreateControl(util::ControlType::ComboBox, L"");

    // Populate pixel format combo box
    for (auto& pixelFormat : m_pixelFormats)
    {
        SendMessageW(m_pixelFormatComboBox, CB_ADDSTRING, 0, (LPARAM)pixelFormat.Name.c_str());
    }
    
    // The default pixel format is BGRA8
    SendMessageW(m_pixelFormatComboBox, CB_SETCURSEL, 0, 0);
  
    // Create cursor checkbox
    m_cursorCheckBox = controls.CreateControl(util::ControlType::CheckBox, L"Enable Cursor", cursorEnableStyle);

    // The default state is true for cursor rendering
    SendMessageW(m_cursorCheckBox, BM_SETCHECK, BST_CHECKED, 0);

    // Create capture exclude checkbox
    // NOTE: We don't version check this feature because setting WDA_EXCLUDEFROMCAPTURE is the same as
    //       setting WDA_MONITOR on older builds of Windows. We're changing the label here to try and 
    //       limit any user confusion.
    std::wstring excludeCheckBoxLabel = isWin32CaptureExcludePresent ? L"Exclude this window" : L"Block this window";
    m_captureExcludeCheckBox = controls.CreateControl(util::ControlType::CheckBox, excludeCheckBoxLabel.c_str());

    // The default state is false for capture exclusion
    SendMessageW(m_captureExcludeCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);

    // Border required checkbox
    m_borderRequiredCheckBox = controls.CreateControl(util::ControlType::CheckBox, L"Border required", borderEnableSytle);

    // The default state is true for border required checkbox
    SendMessageW(m_borderRequiredCheckBox, BM_SETCHECK, BST_CHECKED, 0);

    // Include secondary windows checkbox
    // NOTE: We always start disabled until a window capture is started
    m_secondaryWindowsCheckBox = controls.CreateControl(util::ControlType::CheckBox, L"Include secondary windows", WS_DISABLED);

    // The default state is false for the secondary windows checkbox
    SendMessageW(m_secondaryWindowsCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);

    // Border required checkbox
    m_visualizeDirtyRegionCheckBox = controls.CreateControl(util::ControlType::CheckBox, L"Visualize dirty region", dirtyRegionStyle);

    // The default state is false for dirty region checkbox
    SendMessageW(m_visualizeDirtyRegionCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);

    auto dirtyRegionModeLabel = controls.CreateControl(util::ControlType::Label, L"Dirty region mode:");

    // Create the dirty region mode combo box
    m_dirtyRegionModeComboBox = controls.CreateControl(util::ControlType::ComboBox, L"", dirtyRegionStyle);

    // Populate the dirty region mode combo box
    for (auto& mode : m_dirtyRegionModes)
    {
        SendMessageW(m_dirtyRegionModeComboBox, CB_ADDSTRING, 0, (LPARAM)mode.Name.c_str());
    }

    // The default dirty region mode is ReportOnly (index 0)
    SendMessageW(m_dirtyRegionModeComboBox, CB_SETCURSEL, 0, 0);

    auto minUpdateIntervalLabel = controls.CreateControl(util::ControlType::Label, L"Min update interval:");

    // Create the min update interval combo box
    m_minUpdateIntervalComboBox = controls.CreateControl(util::ControlType::ComboBox, L"", minUpdateIntervalStyle);

    // Populate the min update interval mode combo box
    for (auto& data : m_updateIntervals)
    {
        SendMessageW(m_minUpdateIntervalComboBox, CB_ADDSTRING, 0, (LPARAM)data.Name.c_str());
    }

    // The default min update interval is None (index 0)
    SendMessageW(m_minUpdateIntervalComboBox, CB_SETCURSEL, 0, 0);
}

void SampleWindow::SetSubTitle(std::wstring const& text)
{
    std::wstring titleText(L"Win32CaptureSample");
    if (!text.empty())
    {
        titleText += (L" - " + text);
    }
    SetWindowTextW(m_window, titleText.c_str());
}

void SampleWindow::StopCapture()
{
    m_app->StopCapture();
    SetSubTitle(L"");
    SendMessageW(m_windowComboBox, CB_SETCURSEL, -1, 0);
    SendMessageW(m_monitorComboBox, CB_SETCURSEL, -1, 0);
    SendMessageW(m_cursorCheckBox, BM_SETCHECK, BST_CHECKED, 0);
    SendMessageW(m_borderRequiredCheckBox, BM_SETCHECK, BST_CHECKED, 0);
    SendMessageW(m_secondaryWindowsCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);
    SendMessageW(m_visualizeDirtyRegionCheckBox, BM_SETCHECK, BST_UNCHECKED, 0);
    SendMessageW(m_dirtyRegionModeComboBox, CB_SETCURSEL, 0, 0);
    SendMessageW(m_minUpdateIntervalComboBox, CB_SETCURSEL, 0, 0);
    EnableWindow(m_stopButton, false);
    EnableWindow(m_snapshotButton, false);
}

void SampleWindow::OnCaptureItemClosed(winrt::GraphicsCaptureItem const&, winrt::IInspectable const&)
{
    RuntimeLog(L"capture item closed");
    StopCapture();
}
