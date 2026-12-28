#pragma once
#include "seat_open_input.h"
#include <xinput.h>
#include <array>
#include <functional>
#include <mutex>
#include <vector>

namespace grid2vr::seat {
// The API filters may run on input threads; the render thread publishes only
// menu eligibility/open state. Keys used by the menu remain blocked until up.
// While the panel holds the race paused, the game sees no key or button at all,
// so that its pause menu cannot open behind the panel. Axes are never changed.
class InputPolicy {
public:
    explicit InputPolicy(std::function<bool(unsigned)> key,OpenInputs opener={}):key_(std::move(key)),opener_(std::move(opener)){}
    void Set(bool eligible,bool open,bool desktop,bool paused=false) {std::lock_guard lock(mutex_);eligible_=eligible;open_=open;desktop_=desktop;paused_=open && paused;}
    void Stop() {std::lock_guard lock(mutex_);eligible_=open_=paused_=false;blocked_={};pads_={};devices_.clear();}
    bool BlocksKey(unsigned key) {
        if(key>=256)return false;
        std::lock_guard lock(mutex_);
        bool block=blocked_[key];
        if(eligible_ && key==opener_.key && !key_(VK_CONTROL) && !key_(VK_MENU) && !key_(VK_SHIFT))block=true;
        if(open_ && (key==VK_RETURN || key==VK_ESCAPE || key==VK_SHIFT || key==VK_LSHIFT || key==VK_RSHIFT ||
                     (key>=VK_LEFT && key<=VK_DOWN) || key==VK_PRIOR || key==VK_NEXT || key==VK_BACK || (!desktop_ && HudKey(key))))block=true;
        // Alt combinations (Alt+F4, Alt+Tab) and the mouse buttons keep working.
        if(paused_ && key>VK_XBUTTON2 && key!=VK_MENU && key!=VK_LMENU && key!=VK_RMENU && !key_(VK_MENU))block=true;
        if(block)blocked_[key]=key_(key);
        if(block)++filteredKeys_;
        return block;
    }
    void FilterXbox(unsigned slot,WORD& buttons) {
        if(slot>=pads_.size())return;
        std::lock_guard lock(mutex_);
        WORD mask=pads_[slot];
        if(open_) {
            mask|=XINPUT_GAMEPAD_DPAD_UP|XINPUT_GAMEPAD_DPAD_DOWN|XINPUT_GAMEPAD_DPAD_LEFT|XINPUT_GAMEPAD_DPAD_RIGHT|
                  XINPUT_GAMEPAD_A|XINPUT_GAMEPAD_B|XINPUT_GAMEPAD_X|XINPUT_GAMEPAD_LEFT_SHOULDER|XINPUT_GAMEPAD_RIGHT_SHOULDER;
            if(!desktop_)mask|=XINPUT_GAMEPAD_Y;
        }
        if(eligible_)mask|=opener_.Pad(slot);
        if(paused_)mask=0xffff;
        pads_[slot]=static_cast<WORD>(mask&buttons);
        if(buttons&mask)++filteredPads_;
        buttons=static_cast<WORD>(buttons&~mask);
    }
    // DirectInput wheels, shifters and controllers: only while the race is paused, the button
    // that opens the panel, and the hats while it is open, as they move the seat; then until
    // the button is released or the hat is centred.
    bool BlocksButton(const GUID& device,unsigned button,bool pressed) {return BlocksObject(device,button,pressed,opener_.Button(device,button),false);}
    bool BlocksHat(const GUID& device,unsigned hat,DWORD angle) {return BlocksObject(device,0x10000u+hat,LOWORD(angle)!=0xffff,opener_.Hat(device,hat,angle),true);}
    std::array<uint64_t,2> Filtered() {std::lock_guard lock(mutex_);return {filteredKeys_,filteredPads_};}
private:
    static bool HudKey(unsigned key) {return key=='H' || key==VK_ADD || key==VK_SUBTRACT || key==VK_OEM_PLUS || key==VK_OEM_MINUS;}
    struct Held {GUID device;unsigned object;};
    bool BlocksObject(const GUID& device,unsigned object,bool pressed,bool opens,bool moves) {
        std::lock_guard lock(mutex_);
        const auto at=std::find_if(devices_.begin(),devices_.end(),[&](const Held& held){return held.object==object && IsEqualGUID(held.device,device);});
        const bool block=paused_ || (open_ && moves) || (eligible_ && opens) || at!=devices_.end();
        if(!block)return false;
        if(pressed && at==devices_.end()) {if(devices_.size()<256)devices_.push_back({device,object});}
        else if(!pressed && at!=devices_.end())devices_.erase(at);
        if(pressed)++filteredPads_;
        return true;
    }
    std::mutex mutex_;
    std::function<bool(unsigned)> key_;
    const OpenInputs opener_;
    bool eligible_{},open_{},desktop_{},paused_{};
    std::vector<Held> devices_;
    std::array<bool,256> blocked_{};
    std::array<WORD,4> pads_{};
    uint64_t filteredKeys_{},filteredPads_{};
};
// Keyboard navigation is identical to the reference mods. Windows/Steam
// combinations keep their own meaning; Shift is the sideways modifier.
inline unsigned KeyboardHeld(const std::function<bool(unsigned)>& key,bool& sideways,unsigned opener=VK_TAB) {
    sideways=key(VK_SHIFT);
    unsigned held{};
    if(!key(VK_CONTROL) && !key(VK_MENU) && !sideways && key(opener))held|=Open;
    if(key(VK_RETURN))held|=Save;
    if(key(VK_ESCAPE))held|=Cancel;
    if(key(VK_UP))held|=Up;
    if(key(VK_DOWN))held|=Down;
    if(key(VK_LEFT))held|=sideways?Left:Back;
    if(key(VK_RIGHT))held|=sideways?Right:Forward;
    if(key(VK_PRIOR) || key(VK_ADD) || key(VK_OEM_PLUS))held|=Wider;
    if(key(VK_NEXT) || key(VK_SUBTRACT) || key(VK_OEM_MINUS))held|=Narrower;
    if(key('H'))held|=SwitchPage;
    if(key(VK_BACK))held|=Reset;
    return held;
}
// A hat or D-pad moves as the arrow keys do.
inline unsigned HatHeld(unsigned held,bool sideways) {
    if(!sideways)return held;
    return (held&~(Back|Forward))|(held&Back?Left:0u)|(held&Forward?Right:0u);
}
inline unsigned XboxHeld(WORD buttons,bool& sideways) {
    sideways=(buttons&XINPUT_GAMEPAD_X)!=0;
    unsigned held{};
    if(buttons&XINPUT_GAMEPAD_A)held|=Save;
    if(buttons&XINPUT_GAMEPAD_B)held|=Cancel;
    if(buttons&XINPUT_GAMEPAD_DPAD_UP)held|=Up;
    if(buttons&XINPUT_GAMEPAD_DPAD_DOWN)held|=Down;
    if(buttons&XINPUT_GAMEPAD_DPAD_LEFT)held|=sideways?Left:Back;
    if(buttons&XINPUT_GAMEPAD_DPAD_RIGHT)held|=sideways?Right:Forward;
    if(buttons&XINPUT_GAMEPAD_RIGHT_SHOULDER)held|=Wider;
    if(buttons&XINPUT_GAMEPAD_LEFT_SHOULDER)held|=Narrower;
    if(buttons&XINPUT_GAMEPAD_Y)held|=SwitchPage;
    return held;
}
}
