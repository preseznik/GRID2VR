#pragma once
#ifndef DIRECTINPUT_VERSION
#define DIRECTINPUT_VERSION 0x0800
#endif
#include "driving_controls_input.h"
#include "seat_open_input.h"
#include <dinput.h>
#include <atomic>
#include <cstdio>
#include <mutex>

namespace grid2vr::seat {
// A connected wheel, button box or controller: its product and itself, as a binding names them.
struct HatDevice {std::string family,id;bool operator==(const HatDevice&) const=default;};
struct HatBindings {std::vector<drivingcontrols::Binding> bindings;std::vector<unsigned> moves;};
// Any hat moves the seat and the HUD like the arrow keys, except a direction that opens the panel.
inline HatBindings BindHats(const std::vector<HatDevice>& devices,const std::vector<OpenButton>& openers) {
    constexpr std::pair<const char*,unsigned> directions[]{{"up",Up},{"right",Forward},{"down",Down},{"left",Back}};
    HatBindings result;
    for(size_t i=0;i<devices.size() && i<16;++i)for(char hat='0';hat<'4';++hat)for(const auto& [name,move]:directions) {
        drivingcontrols::Binding binding;binding.device=devices[i].family;binding.deviceId=devices[i].id;
        binding.action="Seat and HUD panel";binding.input=std::string("di_dpad_")+hat+'_'+name;binding.saturation=1;
        if(std::any_of(openers.begin(),openers.end(),[&](const OpenButton& button){return button.binding.input==binding.input && drivingcontrols::EqualId(button.binding.deviceId,binding.deviceId);}))continue;
        result.bindings.push_back(std::move(binding));result.moves.push_back(move);
    }
    return result;
}
// The controllers that are connected now. This can take Windows a few tenths of a second.
struct ConnectedDevices {
    std::vector<HatDevice> operator()() const {
        std::vector<HatDevice> devices;IDirectInput8W* input{};
        if(FAILED(DirectInput8Create(GetModuleHandleW(nullptr),DIRECTINPUT_VERSION,IID_IDirectInput8W,reinterpret_cast<void**>(&input),nullptr)))return devices;
        input->EnumDevices(DI8DEVCLASS_GAMECTRL,[](const DIDEVICEINSTANCEW* device,void* list)->BOOL {
            try {static_cast<std::vector<HatDevice>*>(list)->push_back({Name(device->guidProduct),Name(device->guidInstance)});return DIENUM_CONTINUE;}
            catch(...) {return DIENUM_STOP;}
        },&devices,DIEDFL_ATTACHEDONLY);
        input->Release();return devices;
    }
    static std::string Name(const GUID& id) {
        char text[39]{};
        std::snprintf(text,sizeof(text),"{%08lX-%04X-%04X-%02X%02X-%02X%02X%02X%02X%02X%02X}",static_cast<unsigned long>(id.Data1),id.Data2,id.Data3,
            id.Data4[0],id.Data4[1],id.Data4[2],id.Data4[3],id.Data4[4],id.Data4[5],id.Data4[6],id.Data4[7]);
        return text;
    }
};
// Reads the hats while the panel is open, away from the render thread as OpenWatch does: the
// first opening lists the controllers, and they are listed again only while none answers.
// Tests supply their own devices.
template<class Input=drivingcontrols::BindingInput,class List=ConnectedDevices> class HatWatch {
public:
    void Start(std::vector<OpenButton> openers) {
        if(thread_)return;
        openers_=std::move(openers);
        stop_=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if(stop_)thread_=CreateThread(nullptr,0,[](void* self)->DWORD{static_cast<HatWatch*>(self)->Run();return 0;},this,0,nullptr);
    }
    void Watch(bool on) {watching_=on;if(!on)held_=0;}
    // Up, Down, Back and Forward.
    unsigned Held() const {return watching_?held_.load():0u;}
    // On the normal stop path, not under the loader lock.
    void Stop() {
        watching_=false;held_=0;
        if(!thread_)return;
        SetEvent(stop_);
        if(WaitForSingleObject(thread_,1000)==WAIT_OBJECT_0){CloseHandle(thread_);CloseHandle(stop_);}
        thread_=stop_=nullptr;
    }
    // One word for each controller, for the session report; empty until they are listed.
    std::vector<const char*> Status() const {std::lock_guard lock(mutex_);return status_;}
    unsigned Lists() const {return lists_;}
private:
    void Run() {
        const auto stop=stop_;
        try {
            Input input;List list;std::vector<HatDevice> devices;HatBindings hats;bool connected{};ULONGLONG listed{};
            while(WaitForSingleObject(stop,watching_?8:50)==WAIT_TIMEOUT) {
                if(!watching_)continue;
                if(!connected && (!lists_ || GetTickCount64()-listed>=3000)) {
                    auto found=list();
                    if(!lists_ || found!=devices){devices=std::move(found);hats=BindHats(devices,openers_);input.Configure(hats.bindings);}
                    listed=GetTickCount64();++lists_;
                }
                input.Poll();
                unsigned held{};std::vector<const char*> status;connected=false;const auto& samples=input.Samples();
                for(size_t i=0;i<samples.size() && i<hats.moves.size();++i) {
                    connected=connected || samples[i].connected;if(samples[i].state.held)held|=hats.moves[i];
                    if(!i || hats.bindings[i].deviceId!=hats.bindings[i-1].deviceId)status.push_back(samples[i].status);
                }
                held_=held;
                std::lock_guard lock(mutex_);status_=std::move(status);
            }
            input.Release();
        }catch(...){}
        held_=0;
    }
    std::vector<OpenButton> openers_;
    HANDLE stop_{},thread_{};
    std::atomic<bool> watching_{};
    std::atomic<unsigned> held_{},lists_{};
    mutable std::mutex mutex_;
    std::vector<const char*> status_;
};
}
