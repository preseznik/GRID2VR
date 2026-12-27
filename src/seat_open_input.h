#pragma once
#include "driving_controls_input_model.h"
#include "seat_menu.h"
#include <windows.h>
#include <xinput.h>
#include <sstream>
#include <utility>

namespace grid2vr::seat {
// What opens the panel, and saves and closes it again: one key, Tab unless the player chose
// another, and any controller or wheel buttons beside it. The launcher keeps the choice and the
// session passes it in seat-panel-input.request.
struct OpenButton {
    drivingcontrols::Binding binding;
    drivingcontrols::InputControl control;
    GUID device{};      // A wheel or other DirectInput device,
    unsigned slot{};    // or the slot of an Xbox controller.
    bool Pad() const {return binding.device=="xinput_pad";}
};
struct OpenInputs {
    unsigned key{VK_TAB};
    std::vector<OpenButton> buttons;
    WORD Pad(unsigned slot) const {
        WORD mask{};
        for(const auto& button:buttons)if(button.Pad() && button.slot==slot)mask|=static_cast<WORD>(1u<<button.control.index);
        return mask;
    }
    bool Button(const GUID& device,unsigned index) const {
        return std::any_of(buttons.begin(),buttons.end(),[&](const OpenButton& button){
            return !button.Pad() && button.control.kind==drivingcontrols::InputKind::Button && button.control.index==index && IsEqualGUID(button.device,device);});
    }
    bool Hat(const GUID& device,unsigned hat,DWORD angle) const {
        return std::any_of(buttons.begin(),buttons.end(),[&](const OpenButton& button){
            return !button.Pad() && button.control.kind==drivingcontrols::InputKind::Hat && button.control.index==hat && IsEqualGUID(button.device,device) &&
                drivingcontrols::HatValue(angle,button.control.direction)>0;});
    }
};
// Keys that cannot open the panel: the open panel uses them itself, or they belong to
// combinations. The launcher and tools/seat_session.py refuse the same ones.
inline bool OpenKey(unsigned key) {
    return key>=8 && key<=254 && key!=VK_RETURN && key!=VK_ESCAPE && key!=VK_BACK && (key<VK_PRIOR || key>VK_NEXT) && (key<VK_LEFT || key>VK_DOWN) && key!='H' &&
        key!=VK_ADD && key!=VK_SUBTRACT && key!=VK_OEM_PLUS && key!=VK_OEM_MINUS && (key<VK_SHIFT || key>VK_MENU) && (key<VK_LSHIFT || key>VK_RMENU) && (key<VK_LWIN || key>VK_APPS);
}
// Buttons and hat directions only. The panel uses the other buttons of an Xbox controller.
inline bool OpenControl(const drivingcontrols::Binding& binding,const drivingcontrols::InputControl& control) {
    if(binding.device=="xinput_pad")return control.kind==drivingcontrols::InputKind::Button && ((1u<<control.index)&(XINPUT_GAMEPAD_START|XINPUT_GAMEPAD_BACK|XINPUT_GAMEPAD_LEFT_THUMB|XINPUT_GAMEPAD_RIGHT_THUMB));
    return control.kind==drivingcontrols::InputKind::Button || control.kind==drivingcontrols::InputKind::Hat;
}
inline bool ParseOpenInputs(std::string_view text,OpenInputs& output) {
    if(text.empty() || text.size()>4096)return false;
    std::istringstream input{std::string(text)};std::string line,protocol,extra;unsigned key{};
    if(!std::getline(input,line))return false;
    std::istringstream header(line);
    if(!(header>>protocol>>key) || protocol!="grid2vr-seat-panel-input-v1" || (header>>extra) || !OpenKey(key))return false;
    OpenInputs next;next.key=key;
    while(std::getline(input,line)) {
        std::istringstream row(line);OpenButton button;auto& binding=button.binding;
        if(next.buttons.size()==16 || !(row>>binding.device>>binding.deviceId>>binding.input) || (row>>extra) || binding.device=="keyboard")return false;
        binding.action="Seat and HUD panel";binding.saturation=1;
        const auto control=drivingcontrols::ParseInputControl(binding);if(!control || !OpenControl(binding,*control))return false;
        button.control=*control;
        if(button.Pad()) {
            if(binding.deviceId.size()!=8 || !binding.deviceId.starts_with("xinput:") || binding.deviceId[7]<'0' || binding.deviceId[7]>'3')return false;
            button.slot=static_cast<unsigned>(binding.deviceId[7]-'0');
        } else if(!drivingcontrols::Guid(binding.device) || !drivingcontrols::ReadGuid(binding.deviceId,button.device))return false;
        for(const auto& other:next.buttons)if(drivingcontrols::EqualId(other.binding.deviceId,binding.deviceId))return false;
        next.buttons.push_back(std::move(button));
    }
    output=std::move(next);return true;
}
// The names the launcher shows.
inline std::wstring KeyName(unsigned key) {
    if((key>='0' && key<='9') || (key>='A' && key<='Z'))return std::wstring(1,static_cast<wchar_t>(key));
    if(key>=VK_F1 && key<=VK_F24)return L"F"+std::to_wstring(key-VK_F1+1);
    if(key>=VK_NUMPAD0 && key<=VK_NUMPAD9)return L"Num "+std::to_wstring(key-VK_NUMPAD0);
    constexpr std::pair<unsigned,const wchar_t*> names[]{{VK_TAB,L"Tab"},{VK_SPACE,L"Space"},{VK_INSERT,L"Insert"},{VK_DELETE,L"Delete"},{VK_HOME,L"Home"},{VK_END,L"End"},
        {VK_PAUSE,L"Pause"},{VK_CAPITAL,L"Caps Lock"},{VK_NUMLOCK,L"Num Lock"},{VK_SCROLL,L"Scroll Lock"},{VK_SNAPSHOT,L"Print Screen"},{VK_MULTIPLY,L"Num *"},{VK_DIVIDE,L"Num /"},{VK_DECIMAL,L"Num ."}};
    for(const auto& [code,name]:names)if(code==key)return name;
    // Punctuation is named by what the keyboard layout prints on it.
    const auto letter=static_cast<wchar_t>(MapVirtualKeyW(key,MAPVK_VK_TO_CHAR)&0xffff);
    return letter>L' '?std::wstring(1,letter):L"Key "+std::to_wstring(key);
}
inline std::wstring ButtonName(const OpenButton& button) {
    constexpr const wchar_t* pad[]{L"Start button",L"Back button",L"Left stick button",L"Right stick button"},*directions[]{L"up",L"right",L"down",L"left"};
    const auto number=std::to_wstring(button.control.index);
    if(button.Pad())return pad[button.control.index-4];
    return button.control.kind==drivingcontrols::InputKind::Hat?L"D-pad "+number+L" "+directions[button.control.direction]:L"Button "+number;
}
// For the panel's one line: a second or third device is only hinted at when it does not fit.
inline std::wstring OpenLabel(const OpenInputs& inputs) {
    auto label=KeyName(inputs.key);
    for(const auto& button:inputs.buttons) {
        const auto next=label+L" / "+ButtonName(button);
        if(next.size()>38)return label+L" / \u2026";
        label=next;
    }
    return label;
}
}
