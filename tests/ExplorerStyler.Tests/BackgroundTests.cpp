// GPL-3.0. Run in a disposable STA with its own mapping, never the user's channel.
#include <windows.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Composition.h>
#include <cstdio>
#include <memory>
static std::wstring testName;
static HANDLE OpenTestMapping(DWORD access,BOOL inherit,LPCWSTR name) {
    if(wcscmp(name,L"Local\\Piaoklxt.MusicWallpaper.Background.v1")) return nullptr;
    return OpenFileMappingW(access,inherit,testName.c_str());
}
#define OpenFileMappingW OpenTestMapping
#include "../../third_party/ExplorerThemeRuntime/licenses/qmw-background.hpp"
#undef OpenFileMappingW

struct Options { DWORD size, thread, apartment; };
struct Target {
    qmw::Palette background;
    int updates=0;
    void UpdateBackground(bool force) {
        qmw::Frame f;
        if(!background.read(f,force)) return;
        for(int i=0;i<5;i++) background.set(i,f.at(8+i,f.enabled(2)?89:0));
        background.applied(1,f.words[10]);
        ++updates;
    }
};
struct Weak {
    std::weak_ptr<Target> target;
    auto get() const {return target.lock();}
};
void pump(int ms) {
    DWORD t=GetTickCount();
    while(GetTickCount()-t<(DWORD)ms) {
        MSG msg;
        while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
        Sleep(3);
    }
}
int main() try {
    winrt::init_apartment(winrt::apartment_type::single_threaded);
    using CreateQueue = HRESULT(WINAPI*)(Options,void**);
    auto fn = reinterpret_cast<CreateQueue>(GetProcAddress(LoadLibraryW(L"CoreMessaging.dll"),"CreateDispatcherQueueController"));
    if(!fn) return 1;
    winrt::Windows::System::DispatcherQueueController queue{nullptr};
    winrt::check_hresult(fn({sizeof(Options),2,0},winrt::put_abi(queue)));
    testName=L"Local\\QmwBrushRegression."+std::to_wstring(GetCurrentProcessId());
    auto mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,80,testName.c_str());
    if(!mapping || GetLastError()==ERROR_ALREADY_EXISTS) return 2;
    auto p=(DWORD*)MapViewOfFile(mapping,FILE_MAP_WRITE,0,0,80);
    if(!p) return 3;
    p[1]=3;p[2]=GetTickCount();p[8]=0xff0000;p[10]=0x1199ff;p[12]=255;p[0]=2;
    qmw::comp::Compositor compositor;
    auto target=std::make_shared<Target>();
    auto brush=target->background.start(compositor,Weak{target});
    target->UpdateBackground(true);
    auto stops=brush.ColorStops();
    if(stops.Size()!=5 || stops.GetAt(0).Color().R!=255 || stops.GetAt(4).Color().B!=255 ||
       stops.GetAt(2).Color().A!=89 || p[18]!=0x1199ff) return 4;
    p[0]=3;p[10]=0xff33aa;p[2]=GetTickCount();pump(260);
    if(target->updates!=1 || p[18]!=0x1199ff) return 5;
    p[0]=4;pump(360);
    if(target->updates!=2 || stops.GetAt(2).Color().G!=0x33 || p[18]!=0xff33aa) return 6;
    p[2]=GetTickCount()-5000;pump(300);
    if(target->updates!=3 || stops.GetAt(2).Color().A) return 7;
    p[2]=GetTickCount();pump(300);
    if(target->updates!=4 || stops.GetAt(2).Color().A!=89) return 8;
    target->background.stop();p[0]=6;pump(300);
    if(target->updates!=4) return 9;
    UnmapViewOfFile(p);CloseHandle(mapping);
    puts("PASS native five-stop brush, timer, torn frame, expiry, recovery and disconnect");
    return 0;
} catch(winrt::hresult_error const& e) {
    printf("WinRT error %08x\n",(unsigned)e.code().value);return 10;
}