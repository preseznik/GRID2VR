#include "seat_panel.h"
#include <iostream>
using namespace grid2vr::seat;
int main(int argc,char** argv) {
    if(argc!=2)return 1;
    const auto folder=std::filesystem::path(argv[1]);std::filesystem::create_directories(folder);
    PanelImage panel;Menu menu;
    if(!menu.Select(0,{10,2,-3},10,true,true) || !panel.SavePreview(folder/"seat-panel-desktop.png",L"Honda S2000",menu,false))return 1;
    if(!menu.Select(0,{-50,50,50},0,false,true) || !panel.SavePreview(folder/"seat-panel-vr.png",L"Ariel Atom 3 Supercharged",menu,true,L"Caps Lock / Button 127 / \u2026"))return 1;
    if(!menu.Select(0,{12,2,3},-30,true,false) || !panel.SavePreview(folder/"seat-panel-fov-only.png",L"Caterham-Lola SP/300.R",menu,false))return 1;
    if(!menu.EnableHud({3,85,-6,4}))return 1;
    menu.Select(0,{},0,false,true);for(unsigned keys:{0u,unsigned(Open),0u,unsigned(SwitchPage),0u})menu.Tick(keys,0,true,true,true);
    if(!menu.HudPage() || !panel.SavePreview(folder/"seat-panel-hud.png",L"Honda S2000",menu,false,L"F8 / Left stick button"))return 1;
    std::cout<<"Passive seat-panel captures saved; no window, input or game\n";return 0;
}
