#pragma once
#include <cstdint>

namespace grid2vr::racepause {
// While the in-game seat panel is open, the offline race is paused the way GRID 2
// itself pauses it: BroadcastMessage_Pause (state 1, then 2 to resume) queued for
// the "game broadcaster", as its own pause request at 0x48adc0 does. No menu opens,
// no code is changed. The panel only opens in a verified local offline race.
enum class Action {None,Pause,Resume};
// A race that was already paused (the pause menu) is left alone, and only a pause
// made here is ever resumed.
class Policy {
public:
    Action Update(bool wanted,bool running) {
        if(wanted==wanted_)return Action::None;
        wanted_=wanted;
        if(wanted)return running?(held_=true,Action::Pause):Action::None;
        if(!held_)return Action::None;
        held_=false;return Action::Resume;
    }
    bool Held() const {return held_;}
private:
    bool wanted_{},held_{};
};
bool InstructionsMatch(uintptr_t base);
class Host {
public:
    // Guards only; nothing is called before the panel opens. Render thread.
    bool Initialize(uintptr_t base);
    void Update(bool panelOpen);
    // We hold the race paused right now.
    bool Held() const {return sent_ && policy_.Held();}
    const char* Reason() const {return reason_;}
    uint64_t Pauses() const {return pauses_;}
    uint64_t Resumes() const {return resumes_;}
private:
    bool Send(uint32_t state);
    uintptr_t base_{};
    void* broadcaster_{}; // Looked up once; the handle's reference is kept for the session.
    Policy policy_;
    bool sent_{};
    const char* reason_="not_requested";
    uint64_t pauses_{},resumes_{};
};
}
