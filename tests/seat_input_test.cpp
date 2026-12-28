#include "seat_input_policy.h"
#include "seat_input_filter.h"
#include <iostream>
#include <stdexcept>
#include <string>
using namespace grid2vr::seat;
#define CHECK(value) do {if(!(value))throw std::runtime_error("Failed line "+std::to_string(__LINE__)+": " #value);} while(false)
// The player's own key and buttons: hidden from the game while the panel can open, and nothing else is.
void Opener() {
    const std::string header="grid2vr-seat-panel-input-v1 ",family="{C24F046D-0000-0000-0000-504944564944}",wheel="{00000001-0000-0000-0000-000000000000}",shifter="{00000002-0000-0000-0000-000000000000}";
    const std::string text=header+"119\n"+family+' '+wheel+" di_button_11\n"+family+' '+shifter+" di_dpad_0_right\nxinput_pad xinput:1 xinput_button_left_stick\n";
    OpenInputs open;CHECK(ParseOpenInputs(text,open) && open.key==VK_F8 && open.buttons.size()==3);
    CHECK(OpenLabel(open)==L"F8 / Button 11 / D-pad 0 right / \u2026");
    CHECK(OpenLabel({})==L"Tab" && KeyName('K')==L"K" && KeyName(VK_NUMPAD7)==L"Num 7" && KeyName(VK_SPACE)==L"Space");
    std::array<bool,256> keys{};auto key=[&](unsigned code){return keys[code];};InputPolicy policy(key,open);bool sideways{};
    keys[VK_F8]=true;CHECK(KeyboardHeld(key,sideways,open.key)==Open && KeyboardHeld(key,sideways)==0);
    CHECK(!policy.BlocksKey(VK_F8));policy.Set(true,false,true);CHECK(policy.BlocksKey(VK_F8) && !policy.BlocksKey(VK_TAB));
    keys[VK_CONTROL]=true;CHECK(!policy.BlocksKey(VK_F7) && KeyboardHeld(key,sideways,open.key)==0);keys={};
    const GUID device{1},other{2},third{3};constexpr DWORD centred=0xffffffff;
    CHECK(policy.BlocksButton(device,11,true) && !policy.BlocksButton(device,12,true) && !policy.BlocksButton(other,11,true) && !policy.BlocksButton(third,11,true));
    // Held while the race is left: hidden until it is let go.
    policy.Set(false,false,true);CHECK(policy.BlocksButton(device,11,true) && policy.BlocksButton(device,11,false) && !policy.BlocksButton(device,11,true));
    policy.Set(true,false,true);CHECK(!policy.BlocksHat(other,0,0) && !policy.BlocksHat(other,0,centred) && policy.BlocksHat(other,0,9000) && policy.BlocksHat(other,0,0) && policy.BlocksHat(other,0,centred) && !policy.BlocksHat(other,0,0));
    CHECK(!policy.BlocksHat(other,1,9000) && !policy.BlocksHat(device,0,9000));
    // The hats move the open panel, also over a race that could not be paused, and stay hidden until they are centred.
    policy.Set(true,true,true);CHECK(policy.BlocksHat(device,0,9000) && !policy.BlocksButton(device,12,true));
    policy.Set(true,false,true);CHECK(policy.BlocksHat(device,0,9000) && policy.BlocksHat(device,0,centred) && !policy.BlocksHat(device,0,9000));
    CHECK(HatHeld(Up|Forward,false)==(Up|Forward) && HatHeld(Up|Forward,true)==(Up|Right) && HatHeld(Back,true)==Left && HatHeld(0,true)==0);
    WORD buttons=XINPUT_GAMEPAD_LEFT_THUMB|XINPUT_GAMEPAD_A;policy.FilterXbox(0,buttons);CHECK(buttons==(XINPUT_GAMEPAD_LEFT_THUMB|XINPUT_GAMEPAD_A));
    policy.FilterXbox(1,buttons);CHECK(buttons==XINPUT_GAMEPAD_A);
    // Whatever cannot open the panel is refused, and Tab stays.
    const auto refused=[&](const std::string& value){OpenInputs result;return !ParseOpenInputs(value,result) && result.key==VK_TAB && result.buttons.empty();};
    for(const unsigned code:{0u,7u,unsigned(VK_RETURN),unsigned(VK_ESCAPE),unsigned(VK_BACK),unsigned(VK_SHIFT),unsigned(VK_LCONTROL),unsigned(VK_MENU),unsigned(VK_UP),unsigned(VK_PRIOR),unsigned('H'),unsigned(VK_ADD),unsigned(VK_OEM_MINUS),unsigned(VK_LWIN),255u})
        CHECK(!OpenKey(code) && refused(header+std::to_string(code)+"\n"));
    for(const auto* row:{"xinput_pad xinput:0 xinput_button_a","xinput_pad xinput:0 xinput_dpad_up","xinput_pad xinput:0 xinput_left_trigger","xinput_pad xinput:4 xinput_button_back","keyboard keyboard vk_code_0x77","xinput_pad xinput:0"})
        CHECK(refused(header+"9\n"+row+"\n"));
    for(const auto* input:{" di_x_axis"," di_button_128"," di_button_1 1"})CHECK(refused(header+"9\n"+family+' '+wheel+input+"\n"));
    CHECK(refused("") && refused("grid2vr-seat-panel-input-v2 9\n") && refused(header+"9 1\n") && refused(text+text.substr(text.find('\n')+1)) && refused(header+"9\n"+family+" wheel di_button_1\n"));
    CHECK(ParseOpenInputs(header+"9\n",open) && open.key==VK_TAB && open.buttons.empty());
    // A blocked key's character is blocked by the key it is typed with.
    CHECK(LOBYTE(VkKeyScanW(L'\t'))==VK_TAB && LOBYTE(VkKeyScanW(L'\r'))==VK_RETURN && LOBYTE(VkKeyScanW(L'\x1b'))==VK_ESCAPE);
}
int main() {
    try {
        std::array<bool,256> keys{};auto key=[&](unsigned code){return keys[code];};InputPolicy policy(key);
        keys[VK_TAB]=true;CHECK(!policy.BlocksKey(VK_TAB));policy.Set(true,false,true);CHECK(policy.BlocksKey(VK_TAB));
        policy.Set(false,false,true);CHECK(policy.BlocksKey(VK_TAB));keys[VK_TAB]=false;CHECK(policy.BlocksKey(VK_TAB));CHECK(!policy.BlocksKey(VK_TAB));
        policy.Set(true,false,true);keys[VK_TAB]=keys[VK_MENU]=true;CHECK(!policy.BlocksKey(VK_TAB));keys={};
        bool sideways{};keys[VK_LEFT]=true;CHECK(KeyboardHeld(key,sideways)==Back && !sideways);keys[VK_SHIFT]=true;CHECK(KeyboardHeld(key,sideways)==Left && sideways);
        policy.Set(true,true,false);CHECK(policy.BlocksKey(VK_LEFT) && policy.BlocksKey(VK_PRIOR) && policy.BlocksKey('H') && !policy.BlocksKey(VK_F10));
        policy.Set(true,true,true);CHECK(policy.BlocksKey(VK_PRIOR) && !policy.BlocksKey('H'));
        WORD buttons=XINPUT_GAMEPAD_DPAD_UP|XINPUT_GAMEPAD_RIGHT_SHOULDER|XINPUT_GAMEPAD_Y;policy.FilterXbox(0,buttons);CHECK(buttons==XINPUT_GAMEPAD_Y);
        policy.Set(true,false,true);buttons=XINPUT_GAMEPAD_DPAD_UP|XINPUT_GAMEPAD_Y;policy.FilterXbox(0,buttons);CHECK(buttons==XINPUT_GAMEPAD_Y);
        buttons=0;policy.FilterXbox(0,buttons);buttons=XINPUT_GAMEPAD_DPAD_UP;policy.FilterXbox(0,buttons);CHECK(buttons==XINPUT_GAMEPAD_DPAD_UP);
        CHECK(XboxHeld(XINPUT_GAMEPAD_DPAD_LEFT|XINPUT_GAMEPAD_X,sideways)==Left && sideways);
        grid2vr::seatinput::KeyboardFilter keyboard;bool blocked{};auto block=[&](unsigned){return blocked;};
        RAWKEYBOARD event{};event.VKey=VK_UP;event.Message=WM_KEYDOWN;CHECK(!keyboard.Apply(event,block) && keyboard.Held(VK_UP));
        blocked=true;event.Message=WM_KEYDOWN;CHECK(keyboard.Apply(event,block) && event.Message==WM_KEYUP && !keyboard.Held(VK_UP));
        event.VKey=VK_UP;event.Message=WM_KEYDOWN;CHECK(keyboard.Apply(event,block) && event.VKey==0xff);
        blocked=false;event.VKey=VK_UP;event.Message=WM_KEYDOWN;CHECK(!keyboard.Apply(event,block));
        blocked=true;event.Message=WM_KEYUP;CHECK(!keyboard.Apply(event,block) && !keyboard.Held(VK_UP));
        CHECK(XboxHeld(XINPUT_GAMEPAD_Y,sideways)==SwitchPage);
        keys={};keys['H']=true;CHECK(KeyboardHeld(key,sideways)==SwitchPage);keys={};keys[VK_OEM_MINUS]=true;CHECK(KeyboardHeld(key,sideways)==Narrower);
        keys={};keys[VK_BACK]=true;CHECK(KeyboardHeld(key,sideways)==Reset);keys={};
        // While the panel holds the race paused, nothing can open the pause menu behind it.
        const GUID wheel{1},shifter{2};constexpr DWORD centred=0xffffffff;
        policy.Set(true,true,true);CHECK(!policy.BlocksKey('P') && !policy.BlocksButton(wheel,7,true));
        policy.Set(true,true,true,true);CHECK(policy.BlocksKey('P') && !policy.BlocksKey(VK_LBUTTON) && !policy.BlocksKey(VK_MENU));
        keys[VK_MENU]=true;CHECK(!policy.BlocksKey(VK_F4));keys={};
        buttons=XINPUT_GAMEPAD_START|XINPUT_GAMEPAD_BACK;policy.FilterXbox(1,buttons);CHECK(!buttons);
        CHECK(policy.BlocksButton(wheel,7,true) && policy.BlocksButton(wheel,8,false) && policy.BlocksHat(wheel,0,9000));
        policy.Set(true,false,true);
        // A button held across the resume stays hidden until it is released; others are free.
        buttons=XINPUT_GAMEPAD_START|XINPUT_GAMEPAD_Y;policy.FilterXbox(1,buttons);CHECK(buttons==XINPUT_GAMEPAD_Y);
        CHECK(policy.BlocksButton(wheel,7,true) && !policy.BlocksButton(wheel,8,true) && !policy.BlocksButton(shifter,7,true));
        CHECK(policy.BlocksButton(wheel,7,false) && !policy.BlocksButton(wheel,7,true));
        CHECK(policy.BlocksHat(wheel,0,centred) && !policy.BlocksHat(wheel,0,9000));
        policy.Set(true,false,true,true);CHECK(!policy.BlocksKey('P')); // Paused only counts with the panel open.
        policy.Stop();CHECK(!policy.BlocksKey(VK_LEFT));
        Opener();
        std::cout<<"Seat input policy: hotkey modifiers, held release, keyboard translation, pad masks and unrelated keys, and the player's own key and buttons passed\n";return 0;
    }catch(const std::exception& error){std::cerr<<error.what()<<'\n';return 1;}
}
