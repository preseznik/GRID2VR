#include "seat_menu.h"
#include <iostream>
#include <stdexcept>
#include <string>
using namespace grid2vr::seat;
#define CHECK(value) do {if(!(value))throw std::runtime_error("Failed line "+std::to_string(__LINE__)+": " #value);} while(false)
int main() {
    try {
        Menu menu;uint64_t now{};
        auto tick=[&](unsigned keys,bool foreground=true,bool eligible=true,bool ready=true) {menu.Tick(keys,now,foreground,eligible,ready);now+=10;};
        auto press=[&](unsigned key) {tick(0);tick(key);tick(0);};
        CHECK(menu.Select(2,{10,2,3},10,true,true));
        tick(Open);CHECK(!menu.Opened()); // A key held before activation must be released.
        press(Open);CHECK(menu.Opened());
        press(Up);press(Forward);press(Left);press(Wider);
        CHECK((menu.Current()==Position{11,3,2}) && menu.Fov()==11 && !menu.TakeCommit());
        press(Cancel);CHECK(!menu.Opened() && (menu.Current()==Position{10,2,3}) && menu.Fov()==10);
        press(Open);press(Down);press(Narrower);press(Save);
        auto saved=menu.TakeCommit();CHECK(saved && saved->car==2 && saved->position.height==9 && saved->fov==9 && saved->positions && saved->desktop);
        CHECK(!menu.TakeCommit() && !menu.Opened());
        // A failed disk save reopens the edited preview. Cancel returns to the
        // last persisted values; retry emits the same change once.
        press(Open);press(Up);press(Save);CHECK(menu.TakeCommit());
        menu.RejectSave({9,2,3},9);CHECK(menu.Opened() && menu.Current().height==10 && !menu.TakeCommit());
        press(Cancel);CHECK(!menu.Opened() && menu.Current().height==9);
        press(Open);press(Up);press(Save);CHECK(menu.TakeCommit());
        menu.RejectSave({9,2,3},9);press(Save);
        saved=menu.TakeCommit();CHECK(saved && saved->position.height==10 && !menu.Opened());
        CHECK(menu.Select(2,{9,2,3},9,true,true));
        press(Open);press(Up);press(Open);CHECK(!menu.Opened() && menu.TakeCommit());
        press(Open);press(Up);tick(0,false);CHECK(!menu.Opened() && menu.Current().height==10 && !menu.TakeCommit());
        press(Open);press(Up);tick(0,true,false);CHECK(!menu.Opened() && menu.Current().height==10);
        press(Open);press(Up);tick(0,true,true,false);CHECK(!menu.Opened() && menu.Current().height==10);
        press(Open);press(Up);CHECK(menu.Select(3,{-4,0,0},9,true,true));CHECK(!menu.Opened() && menu.Current().height==-4 && !menu.TakeCommit());
        tick(0);tick(Up);tick(Open|Up);CHECK(menu.Opened() && menu.Current().height==-4);
        tick(Up);CHECK(menu.Current().height==-4);tick(0);tick(Up);CHECK(menu.Current().height==-3);
        now+=340;tick(Up);CHECK(menu.Current().height==-2); // 350 ms since the press.
        now+=10000;tick(Up);CHECK(menu.Current().height==-1); // One repeat, no catch-up jump.
        press(Up|Down|Forward|Back|Left|Right|Wider|Narrower);CHECK((menu.Current()==Position{-1,0,0}) && menu.Fov()==9);
        CHECK(menu.Select(0,{50,-50,50},30,true,true));press(Open);press(Up|Back|Right|Wider);
        CHECK((menu.Current()==Position{50,-50,50}) && menu.Fov()==30);
        CHECK(menu.Select(0,{-50,50,-50},-30,true,true));press(Open);press(Down|Forward|Left|Narrower);
        CHECK((menu.Current()==Position{-50,50,-50}) && menu.Fov()==-30);
        CHECK(menu.Select(1,{12,0,0},10,true,false));press(Open);press(Up);press(Wider);press(Save);
        saved=menu.TakeCommit();CHECK(saved && !saved->positions && saved->desktop && saved->position.height==12 && saved->fov==11);
        CHECK(menu.Select(1,{12,0,0},10,false,true));press(Open);press(Wider);press(Save);CHECK(menu.Fov()==0 && !menu.TakeCommit());
        // The HUD page: VR only, one placement for every car, saved and cancelled with the seat.
        using grid2vr::HudPlacement;Menu hud;
        auto hudPress=[&](unsigned key) {for(unsigned held:{0u,key,0u}) {hud.Tick(held,now,true,true,true);now+=10;}};
        CHECK(hud.Select(2,{10,0,0},0,false,true));hudPress(Open);hudPress(SwitchPage);CHECK(!hud.HudPage()); // Not enabled.
        CHECK(!hud.EnableHud({1,100,0,0}) && !hud.EnableHud({2,103,0,0}) && !hud.EnableHud({2,100,31,0}) && !hud.EnableHud({2,100,0,-31}));
        CHECK(hud.EnableHud({2,100,0,0}) && !hud.Opened());hudPress(Open);CHECK(!hud.HudPage());hudPress(Up);hudPress(SwitchPage);CHECK(hud.HudPage());
        hudPress(Up);hudPress(Up);hudPress(Right);hudPress(Forward);hudPress(Narrower);
        CHECK((hud.Hud()==HudPlacement{3,95,2,1}) && hud.Current().height==11 && !hud.TakeHudCommit());
        hudPress(Cancel);CHECK(!hud.Opened() && (hud.Hud()==HudPlacement{}) && hud.Current().height==10 && !hud.TakeHudCommit());
        hudPress(Open);CHECK(hud.HudPage());hudPress(Back);CHECK(hud.Hud().distance==2);hudPress(Down);hudPress(SwitchPage);hudPress(Up);hudPress(Save);
        auto placed=hud.TakeHudCommit();saved=hud.TakeCommit();CHECK(placed && placed->height==-1 && saved && saved->position.height==11 && !hud.TakeHudCommit());
        // The placement stays while the car changes; another car's seat does not.
        CHECK(hud.Select(3,{},0,false,true) && hud.Hud().height==-1);hudPress(Open);hudPress(SwitchPage);hudPress(Reset);CHECK((hud.Hud()==HudPlacement{}));
        hudPress(Save);CHECK(hud.TakeHudCommit() && !hud.TakeCommit());
        hud.RejectHudSave({2,100,-1,0});CHECK(hud.Opened() && hud.Hud().height==0);hudPress(Cancel);CHECK(hud.Hud().height==-1);
        hudPress(Open);for(unsigned i=0;i<45;++i) {hudPress(Forward|Up|Right|Wider);}CHECK((hud.Hud()==HudPlacement{40,200,30,30}));
        for(unsigned i=0;i<70;++i)hudPress(Back|Down|Left|Narrower);CHECK((hud.Hud()==HudPlacement{2,50,-30,-30}));hudPress(Cancel);
        CHECK(hud.Select(1,{4,0,0},5,true,true));hudPress(Open);hudPress(SwitchPage);CHECK(!hud.HudPage());hudPress(Reset);
        CHECK((hud.Current()==Position{}) && hud.Fov()==0);hudPress(Save);CHECK(!hud.TakeHudCommit() && hud.TakeCommit());
        for(auto bad: {Position{51,0,0},Position{0,-51,0},Position{0,0,51}})CHECK(!menu.Select(0,bad,0,true,true));
        CHECK(!menu.Select(96,{},0,true,true) && !menu.Select(0,{},31,true,true));press(Open);CHECK(!menu.Opened());
        std::cout<<"Seat menu: save/cancel, fresh input, eligibility/focus loss, car change, bounded repeat, limits and Desktop/VR separation passed\n";
        return 0;
    } catch(const std::exception& error) {std::cerr<<error.what()<<'\n';return 1;}
}
