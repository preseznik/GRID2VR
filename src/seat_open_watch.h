#pragma once
#include "driving_controls_input.h"
#include "seat_open_input.h"
#include <atomic>
#include <mutex>

namespace grid2vr::seat {
// Reads the controllers whose button opens the panel. Opening a device can take longer than a
// frame, and one that is missing is tried again every second, so the render thread never does it.
// Tests supply their own devices.
template<class Input=drivingcontrols::BindingInput> class OpenWatch {
public:
    void Start(const std::vector<OpenButton>& buttons) {
        if(buttons.empty() || thread_)return;
        for(const auto& button:buttons)bindings_.push_back(button.binding);
        stop_=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if(stop_)thread_=CreateThread(nullptr,0,[](void* self)->DWORD{static_cast<OpenWatch*>(self)->Run();return 0;},this,0,nullptr);
    }
    // While the panel can be opened. Otherwise nothing is read.
    void Watch(bool on) {watching_=on;if(!on)held_=false;}
    bool Held() const {return watching_ && held_;}
    // On the normal stop path, not under the loader lock.
    void Stop() {
        watching_=held_=false;
        if(!thread_)return;
        SetEvent(stop_);
        if(WaitForSingleObject(thread_,1000)==WAIT_OBJECT_0){CloseHandle(thread_);CloseHandle(stop_);}
        thread_=stop_=nullptr;
    }
    // One word for each button's device, for the session report.
    std::vector<const char*> Status() const {std::lock_guard lock(mutex_);return status_;}
private:
    void Run() {
        const auto stop=stop_;
        try {
            Input input;input.Configure(bindings_);
            while(WaitForSingleObject(stop,watching_?8:50)==WAIT_TIMEOUT) {
                if(!watching_)continue;
                input.Poll();
                bool held{};std::vector<const char*> status;
                for(const auto& sample:input.Samples()){held=held || sample.state.held;status.push_back(sample.status);}
                held_=held;
                std::lock_guard lock(mutex_);status_=std::move(status);
            }
            input.Release();
        }catch(...){}
        held_=false;
    }
    std::vector<drivingcontrols::Binding> bindings_;
    HANDLE stop_{},thread_{};
    std::atomic<bool> watching_{},held_{};
    mutable std::mutex mutex_;
    std::vector<const char*> status_;
};
}
