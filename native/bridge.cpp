#include <windows.h>
#include <cfgmgr32.h>
#include <atomic>
#include <dinput.h>
#include <algorithm>
#include <array>
#include <cstddef>
#include <string>
#include <vector>
#include <memory>
#include <condition_variable>
#include <mutex>
#include <thread>
#include <functional>
#include <future>
#include <chrono>

#define API extern "C" __declspec(dllexport)
namespace {
struct Device {
    GUID guid{};
    std::wstring id, name;
    IDirectInputDevice8W* input = nullptr;
    IDirectInputEffect* effect = nullptr;
    DWORD axes = 0, actuator = MAXDWORD;
    std::array<LONG,8> minimum{}, maximum{};
    bool seen = false, constant = false, exclusive = false;
    ULONGLONG deadline=0;
    int lastMagnitude=0;
    unsigned startCount=0;
    bool restoreCenter = false;
    DWORD oldCenter = DIPROPAUTOCENTER_ON;
    void resetCenter() {
        if (!restoreCenter) return;
        input->Unacquire();
        DIPROPDWORD center{{sizeof(center),sizeof(DIPROPHEADER),0,DIPH_DEVICE},oldCenter};
        input->SetProperty(DIPROP_AUTOCENTER,&center.diph);
        restoreCenter=false;
    }
    HRESULT status = S_OK;
    ~Device() {
        if (effect) { effect->Stop(); effect->Release(); }
        if (input) { resetCenter(); input->Unacquire(); input->Release(); }
    }
};
IDirectInput8W* api;
HWND window;
HCMNOTIFICATION deviceNotifications{};
std::atomic<ULONGLONG> rescanAfter{0};
DWORD CALLBACK deviceChanged(HCMNOTIFICATION, void*, CM_NOTIFY_ACTION action,
                             PCM_NOTIFY_EVENT_DATA, DWORD) {
    if (action == CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL ||
        action == CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL)
        rescanAfter.store(GetTickCount64() + 300);
    return ERROR_SUCCESS;
}
std::vector<std::unique_ptr<Device>> devices;
Device* at(int i) {
    return i >= 0 && static_cast<size_t>(i) < devices.size() ? devices[i].get() : nullptr;
}
void readAxes(Device& d) {
    // EnumObjects reports native offsets, while DIJOYSTATE2 uses our selected data format.
    // Ask DirectInput which object is mapped to each offset in that format.
    for (unsigned index=0; index<8; ++index) {
        DWORD offset=index*sizeof(LONG);
        DIDEVICEOBJECTINSTANCEW object{};
        object.dwSize=sizeof(object);
        if (FAILED(d.input->GetObjectInfo(&object,offset,DIPH_BYOFFSET))) continue;
        DIPROPRANGE range{};
        range.diph={sizeof(range),sizeof(DIPROPHEADER),object.dwType,DIPH_BYID};
        range.lMin=-32767; range.lMax=32767;
        if ((SUCCEEDED(d.input->SetProperty(DIPROP_RANGE,&range.diph)) ||
             SUCCEEDED(d.input->GetProperty(DIPROP_RANGE,&range.diph))) && range.lMax>range.lMin) {
            d.minimum[index]=range.lMin; d.maximum[index]=range.lMax; d.axes|=1u<<index;
        }
        if ((object.dwFlags & DIDOI_FFACTUATOR) && (d.actuator==MAXDWORD || object.guidType==GUID_XAxis))
            d.actuator=object.dwType;
    }
}
BOOL CALLBACK discover(const DIDEVICEINSTANCEW* item, void*) {
    for (auto& d : devices) if (d->guid == item->guidInstance) {
        d->seen = true; return DIENUM_CONTINUE;
    }
    auto d = std::make_unique<Device>();
    d->guid = item->guidInstance; d->name = item->tszProductName;
    wchar_t guid[40]; StringFromGUID2(d->guid, guid, 40); d->id = guid;
    if (FAILED(api->CreateDevice(d->guid, &d->input, nullptr)) ||
        FAILED(d->input->SetDataFormat(&c_dfDIJoystick2)) ||
        FAILED(d->input->SetCooperativeLevel(window, DISCL_BACKGROUND | DISCL_NONEXCLUSIVE)))
        return DIENUM_CONTINUE;
    readAxes(*d);
    DIEFFECTINFOW info{}; info.dwSize = sizeof(info);
    d->constant = d->actuator != MAXDWORD && SUCCEEDED(d->input->GetEffectInfo(&info, GUID_ConstantForce));
    d->seen = true; devices.push_back(std::move(d));
    return DIENUM_CONTINUE;
}
void shared(Device& d) {
    d.deadline=0;
    if (d.effect) { d.effect->Stop(); d.effect->Release(); d.effect = nullptr; }
    if (d.exclusive) {
        d.resetCenter();
        d.input->Unacquire();
        if (SUCCEEDED(d.input->SetCooperativeLevel(window, DISCL_BACKGROUND | DISCL_NONEXCLUSIVE))) {
            d.exclusive = false;
            d.input->Acquire();
        }
    }
}
}
static BOOL CALLBACK findWindow(HWND hwnd, LPARAM result) {
    DWORD pid=0;
    GetWindowThreadProcessId(hwnd,&pid);
    if (pid != GetCurrentProcessId()) return TRUE;
    wchar_t cls[64]{};
    GetClassNameW(hwnd,cls,64);
    if (wcscmp(cls,L"UnityWndClass")!=0) return TRUE;
    *reinterpret_cast<HWND*>(result)=hwnd;
    return FALSE;
}
static int hw_init(HWND hwnd) {
    if (api) return 1;
    HWND gameWindow=nullptr;
    EnumWindows(findWindow,reinterpret_cast<LPARAM>(&gameWindow));
    if (gameWindow) hwnd=gameWindow;
    if (!hwnd) return 0;
    window = hwnd;
    if (FAILED(DirectInput8Create(GetModuleHandle(nullptr), DIRECTINPUT_VERSION,
        IID_IDirectInput8W, reinterpret_cast<void**>(&api), nullptr))) return 0;
    CM_NOTIFY_FILTER filter{};
    filter.cbSize = sizeof(filter);
    filter.FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE;
    filter.Flags = CM_NOTIFY_FILTER_FLAG_ALL_INTERFACE_CLASSES;
    return CM_Register_Notification(&filter, nullptr, deviceChanged, &deviceNotifications)
        == CR_SUCCESS ? 1 : 2;
}
static int hw_scan() {
    for (auto& d : devices) d->seen = false;
    if (api && SUCCEEDED(api->EnumDevices(DI8DEVCLASS_GAMECTRL, discover, nullptr, DIEDFL_ATTACHEDONLY)))
        devices.erase(std::remove_if(devices.begin(), devices.end(), [](auto& d){return !d->seen;}), devices.end());
    return static_cast<int>(devices.size());
}
static const wchar_t* hw_id(int i) { return at(i) ? at(i)->id.c_str() : L""; }
static const wchar_t* hw_name(int i) { return at(i) ? at(i)->name.c_str() : L""; }
static int hw_axes(int i) { return at(i) ? at(i)->axes : 0; }
static int hw_capable(int i) { return at(i) && at(i)->constant; }
static int hw_poll(int i, int* axis, unsigned char* buttons) {
    auto d = at(i); if (!d) return 0;
    DIJOYSTATE2 s{};
    HRESULT hr = d->input->Poll();
    if (SUCCEEDED(hr)) hr = d->input->GetDeviceState(sizeof(s), &s);
    if (FAILED(hr)) {
        hr=d->input->Acquire();
        if (SUCCEEDED(hr)) hr=d->input->Poll();
        if (SUCCEEDED(hr)) hr=d->input->GetDeviceState(sizeof(s), &s);
    }
    if (FAILED(hr)) { shared(*d); d->status = hr; return 0; }
    CopyMemory(axis, &s.lX, 8*sizeof(LONG)); CopyMemory(buttons, s.rgbButtons, 128);
    for (int n=0; n<8; ++n) {
        if (!(d->axes & (1u<<n))) { axis[n]=0; continue; }
        const long long span=static_cast<long long>(d->maximum[n])-d->minimum[n];
        const long long offset=std::clamp(static_cast<long long>(axis[n])-d->minimum[n],0LL,span);
        axis[n]=static_cast<int>(offset*65534/span)-32767;
    }
    for (int h=0; h<4; ++h) {
        DWORD a = s.rgdwPOV[h];
        for (int k=0;k<4;++k) {
            int delta = (static_cast<int>(a) - k*9000 + 36000) % 36000;
            buttons[128+h*4+k] = LOWORD(a)!=0xffff && (delta<=4500 || delta>=31500) ? 128 : 0;
        }
    }
    d->status = S_OK;
    return 1;
}
static long hw_status(int i) { return at(i) ? at(i)->status : E_INVALIDARG; }
static long hw_force(int i, int value) {
    auto d = at(i); if (!d || !d->constant) return DIERR_UNSUPPORTED;
    LONG direction = DI_FFNOMINALMAX;
    DICONSTANTFORCE magnitude{std::clamp(value,-10000,10000)};
    DIEFFECT e{}; e.dwSize=sizeof(e); e.dwFlags=DIEFF_CARTESIAN|DIEFF_OBJECTIDS;
    e.dwDuration=INFINITE; e.dwGain=DI_FFNOMINALMAX; e.dwTriggerButton=DIEB_NOTRIGGER;
    e.cAxes=1; e.rgdwAxes=&d->actuator; e.rglDirection=&direction;
    e.cbTypeSpecificParams=sizeof(magnitude); e.lpvTypeSpecificParams=&magnitude;
    HRESULT hr=S_OK;
    if (!d->effect) {
        d->deadline=0;
        d->input->Unacquire();
        hr=d->input->SetCooperativeLevel(window,DISCL_FOREGROUND|DISCL_EXCLUSIVE);
        if (SUCCEEDED(hr)) {
            d->exclusive=true;
            DIPROPDWORD center{{sizeof(center),sizeof(DIPROPHEADER),0,DIPH_DEVICE},DIPROPAUTOCENTER_OFF};
            if (SUCCEEDED(d->input->GetProperty(DIPROP_AUTOCENTER,&center.diph))) {
                d->oldCenter=center.dwData;
                center.dwData=DIPROPAUTOCENTER_OFF;
                d->restoreCenter=SUCCEEDED(d->input->SetProperty(DIPROP_AUTOCENTER,&center.diph));
            }
            hr=d->input->Acquire();
        }
        if (SUCCEEDED(hr)) hr=d->input->CreateEffect(GUID_ConstantForce,&e,&d->effect,nullptr);
    }
    if (SUCCEEDED(hr)) {
        if (!d->deadline) { hr=d->effect->SetParameters(&e,DIEP_TYPESPECIFICPARAMS|DIEP_START); if(SUCCEEDED(hr)) ++d->startCount; }
        else if (magnitude.lMagnitude!=d->lastMagnitude) {
            hr=d->effect->SetParameters(&e,DIEP_TYPESPECIFICPARAMS|DIEP_NORESTART);
            if (hr==DIERR_EFFECTPLAYING) {
                hr=d->effect->SetParameters(&e,DIEP_TYPESPECIFICPARAMS|DIEP_START);
                if(SUCCEEDED(hr)) ++d->startCount;
            }
        }
        if (SUCCEEDED(hr)) {
            d->lastMagnitude=magnitude.lMagnitude;
            d->deadline=GetTickCount64()+120;
        }
    }
    if (FAILED(hr)) { shared(*d); d->input->Acquire(); }
    return hr;
}
static void hw_stop(int i) { if (auto d=at(i)) shared(*d); }
static void hw_closeHardware() {
    if (deviceNotifications) {
        CM_Unregister_Notification(deviceNotifications);
        deviceNotifications = nullptr;
    }
    rescanAfter.store(0);
    devices.clear();
    if (api) { api->Release(); api=nullptr; }
}








// Own DirectInput on one thread. Its force timeout also runs when Unity stops calling us.
class InputWorker {
    std::mutex mutex;
    std::condition_variable wake;
    std::function<void()> pending;
    bool closing=false;
    std::thread thread;
    void run() {
        HRESULT apartment=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
        for (;;) {
            ULONGLONG now=GetTickCount64(), next=0;
            for(auto& d:devices) if(d->deadline) {
                if(now>=d->deadline) shared(*d);
                else if(!next || d->deadline<next) next=d->deadline;
            }
            std::function<void()> task;
            {
                std::unique_lock<std::mutex> lock(mutex);
                auto ready=[this]{return closing || bool(pending);};
                if(next) wake.wait_for(lock,std::chrono::milliseconds(next-now),ready);
                else wake.wait(lock,ready);
                if(closing) break;
                task.swap(pending);
            }
            if(task) task();
        }
        hw_closeHardware();
        if(SUCCEEDED(apartment)) CoUninitialize();
    }
public:
    InputWorker():thread([this]{run();}) {}
    ~InputWorker() {
        { std::lock_guard<std::mutex> lock(mutex); closing=true; }
        wake.notify_one();
        thread.join();
    }
    template<class F> auto call(F fn) -> decltype(fn()) {
        auto task=std::make_shared<std::packaged_task<decltype(fn())()>>(std::move(fn));
        auto result=task->get_future();
        { std::lock_guard<std::mutex> lock(mutex); pending=[task]{(*task)();}; }
        wake.notify_one();
        return result.get();
    }
};
// Unity calls the exports serially on its main thread.
static InputWorker* worker=nullptr;
API int init(HWND hwnd) {
    if(!worker) worker=new InputWorker;
    int result = worker->call([=]{return hw_init(hwnd);});
    if(result) return result;
    delete worker; worker=nullptr; return 0;
}
API int scan() { return worker?worker->call(hw_scan):0; }
API int takeDeviceChange() {
    auto due = rescanAfter.load();
    return due && GetTickCount64() >= due && rescanAfter.compare_exchange_strong(due, 0);
}
API const wchar_t* id(int i) { return worker?worker->call([=]{return hw_id(i);}):L""; }
API const wchar_t* name(int i) { return worker?worker->call([=]{return hw_name(i);}):L""; }
API int axes(int i) { return worker?worker->call([=]{return hw_axes(i);}):0; }
API int capable(int i) { return worker?worker->call([=]{return hw_capable(i);}):0; }
API long status(int i) { return worker?worker->call([=]{return hw_status(i);}):E_INVALIDARG; }
API int poll(int i,int* a,unsigned char* b) { return worker?worker->call([=]{return hw_poll(i,a,b);}):0; }
API long force(int i,int value) { return worker?worker->call([=]{return hw_force(i,value);}):E_FAIL; }
API void stop(int i) { if(worker) worker->call([=]{hw_stop(i);}); }
API void closeHardware() { delete worker; worker=nullptr; }

// Read-only diagnostics for device checks. Both values are sampled on the driver thread.
API unsigned forceStarts(int i) { return worker?worker->call([=]{auto d=at(i); return d?d->startCount:0u;}):0; }
API int forceActive(int i) { return worker?worker->call([=]{auto d=at(i); return d && d->effect && d->deadline;}):0; }
