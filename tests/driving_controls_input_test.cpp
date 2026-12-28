#include "driving_controls_input_model.h"
#include "driving_controls_input.h"
#include "seat_open_watch.h"
#include "seat_hat_watch.h"
#include "seat_input_policy.h"
#include <cstdio>
#include <limits>

using namespace grid2vr::drivingcontrols;
#define CHECK(value) do {if(!(value)){std::fprintf(stderr,"Input test failed at line %d: %s\n",__LINE__,#value);return 1;}}while(false)
bool Near(float a,float b){return std::abs(a-b)<1e-5f;}
bool Zero(const State& state){return state.value==0 && !state.held && !state.pressed && !state.released;}
// Two buttons that a test presses, in place of the devices.
struct Buttons {
    static inline std::atomic<bool> held{};
    static inline std::atomic<unsigned> polls{},configured{},released{};
    static inline std::atomic<DWORD> thread{};
    std::vector<BindingSample> samples;
    void Configure(const std::vector<Binding>& bindings){samples.resize(bindings.size());configured=unsigned(bindings.size());}
    void Poll(){thread=GetCurrentThreadId();samples[0].status="connected";samples[1].status="device_open_failed";samples[0].state.held=held;++polls;}
    const std::vector<BindingSample>& Samples() const {return samples;}
    void Release(){++released;}
};
template<class Test> bool Soon(Test test){for(unsigned i=0;i<300;++i){if(test())return true;Sleep(10);}return false;}
// What reads the button that opens the seat panel, away from the render thread.
int OpenerWatch(const std::string& family) {
    using grid2vr::seat::OpenInputs;using grid2vr::seat::OpenWatch;
    OpenInputs open;CHECK(grid2vr::seat::ParseOpenInputs("grid2vr-seat-panel-input-v1 9\n"+family+" {01234567-0000-0000-0000-504944564944} di_button_11\nxinput_pad xinput:3 xinput_button_back\n",open) && open.buttons.size()==2);
    {
        OpenWatch<Buttons> watch;watch.Start(open.buttons);Sleep(120);CHECK(!Buttons::polls && !watch.Held() && watch.Status().empty()); // Nothing is read before the race.
        watch.Watch(true);CHECK(Soon([&]{return watch.Status().size()==2;}) && Buttons::configured==2 && Buttons::thread!=GetCurrentThreadId());
        CHECK(std::string(watch.Status()[0])=="connected" && std::string(watch.Status()[1])=="device_open_failed" && !watch.Held());
        Buttons::held=true;CHECK(Soon([&]{return watch.Held();}));Buttons::held=false;CHECK(Soon([&]{return !watch.Held();}));
        // Out of the cockpit nothing is held and reading stops.
        Buttons::held=true;CHECK(Soon([&]{return watch.Held();}));watch.Watch(false);CHECK(!watch.Held());Sleep(120);const unsigned before=Buttons::polls;Sleep(120);CHECK(Buttons::polls==before && !watch.Held());
        watch.Watch(true);CHECK(Soon([&]{return watch.Held();}));watch.Stop();CHECK(!watch.Held() && Buttons::released==1);watch.Stop();
    }
    OpenWatch<Buttons> none;none.Start({});none.Watch(true);Sleep(50);CHECK(!none.Held() && Buttons::released==1);none.Stop();
    // The real devices: this test has no window in front, so they are left alone.
    OpenWatch<> real;real.Start(open.buttons);real.Watch(true);CHECK(Soon([&]{return real.Status().size()==2;}));
    for(const char* status:real.Status())CHECK(std::string(status)=="unfocused" || std::string(status)=="waiting_for_focus");
    CHECK(!real.Held());real.Stop();return 0;
}
// Two controllers in place of the real ones: a wheel whose hat a test turns, and one that does not open.
struct Hats {
    static inline std::atomic<uint32_t> angle{UINT32_MAX};
    static inline std::atomic<bool> connected{true};
    static inline std::atomic<unsigned> polls{},configured{},released{};
    std::vector<Binding> bindings;std::vector<BindingInputState> history;std::vector<BindingSample> samples;
    void Configure(const std::vector<Binding>& next){bindings=next;history.assign(next.size(),{});samples.assign(next.size(),{});++configured;}
    void Poll() {
        for(size_t i=0;i<bindings.size();++i) {
            const auto control=ParseInputControl(bindings[i]);const bool wheel=bindings[i].deviceId.starts_with("{01234567") && connected;
            samples[i].connected=wheel;samples[i].status=wheel?"active":"device_open_failed";
            samples[i].state=history[i].Update(wheel,control && !control->index?HatValue(angle,control->direction):0);
        }
        ++polls;
    }
    const std::vector<BindingSample>& Samples() const {return samples;}
    void Release(){++released;}
};
struct Listed {
    static inline std::atomic<unsigned> calls{};
    std::vector<grid2vr::seat::HatDevice> operator()() const {
        ++calls;const std::string family="{C262046D-0000-0000-0000-504944564944}";
        return {{family,"{01234567-0000-0000-0000-504944564944}"},{family,"{01234568-0000-0000-0000-504944564944}"}};
    }
};
// What reads the hats that move the seat.
int HatsWatch(const std::string& family) {
    using namespace grid2vr::seat;
    OpenInputs open;CHECK(ParseOpenInputs("grid2vr-seat-panel-input-v1 9\n"+family+" {01234567-0000-0000-0000-504944564944} di_dpad_0_left\n",open));
    const auto bound=BindHats(Listed{}(),open.buttons);CHECK(bound.bindings.size()==31 && bound.moves.size()==31 && BindHats(Listed{}(),{}).bindings.size()==32);
    for(const auto& binding:bound.bindings)CHECK(ParseInputControl(binding)->kind==InputKind::Hat);
    CHECK(ConnectedDevices::Name({0x01234567,0x89ab,0xcdef,{1,2,3,4,5,6,7,0xf8}})=="{01234567-89AB-CDEF-0102-0304050607F8}");
    Listed::calls=0;
    {
        HatWatch<Hats,Listed> watch;watch.Start(open.buttons);Sleep(120);CHECK(!Hats::polls && !Listed::calls && !watch.Held() && watch.Status().empty()); // Nothing is read or listed before the panel opens.
        Hats::angle=0;watch.Watch(true);CHECK(Soon([&]{return watch.Status().size()==2 && Hats::polls>3;}));
        CHECK(std::string(watch.Status()[0])=="active" && std::string(watch.Status()[1])=="device_open_failed" && !watch.Held()); // A hat held since before moves nothing.
        const auto held=[&](unsigned expected){return Soon([&]{return watch.Held()==expected;});};
        Hats::angle=UINT32_MAX;const unsigned before=Hats::polls;CHECK(Soon([&]{return Hats::polls>before+2;}));
        Hats::angle=0;CHECK(held(Up));Hats::angle=4500;CHECK(held(Up|Forward));Hats::angle=9000;CHECK(held(Forward));Hats::angle=18000;CHECK(held(Down));
        Hats::angle=22500;CHECK(held(Down));Hats::angle=27000;CHECK(held(0)); // Left opens the panel here, so it does not move.
        // The menu takes it like an arrow key: one centimetre for a press, and more while it is held.
        Menu menu;CHECK(menu.Select(0,{},0,true,true));menu.Tick(0,0,true,true,true);menu.Tick(Open,10,true,true,true);menu.Tick(0,20,true,true,true);
        Hats::angle=0;CHECK(held(Up));menu.Tick(HatHeld(watch.Held(),false),30,true,true,true);CHECK(menu.Current()==(Position{1,0,0}));
        menu.Tick(HatHeld(watch.Held(),false),300,true,true,true);CHECK(menu.Current().height==1);menu.Tick(HatHeld(watch.Held(),false),400,true,true,true);CHECK(menu.Current().height==2);
        CHECK(Listed::calls==1 && Hats::configured==1);
        // Reading stops with the panel, and the next opening uses the same list.
        watch.Watch(false);CHECK(!watch.Held());Sleep(120);const unsigned polls=Hats::polls;Sleep(120);CHECK(Hats::polls==polls);
        watch.Watch(true);CHECK(held(Up) && Listed::calls==1);
        // A wheel that was unplugged is looked for again, and the same list opens nothing anew.
        Hats::connected=false;CHECK(held(0));for(unsigned i=0;i<500 && Listed::calls==1;++i)Sleep(10);CHECK(Listed::calls==2 && Hats::configured==1);
        watch.Stop();CHECK(!watch.Held() && Hats::released==1);watch.Stop();
    }
    // The real devices: they are listed, but this test has no window in front, so none is read.
    HatWatch<> real;real.Start({});real.Watch(true);CHECK(Soon([&]{return real.Lists()!=0;}));CHECK(!real.Held());real.Stop();return 0;
}
int main() {
    const std::string family="{C262046D-0000-0000-0000-504944564944}";
    Binding pedal{family,"Clutch","di_y_axis",1,.03f,1,"{01234567-0000-0000-0000-504944564944}"};
    const auto source=ParseInputControl(pedal);CHECK(source && source->kind==InputKind::SignedAxis && source->index==1);
    CHECK(CalibrateInput(1,source->kind,pedal)==0); // G920 released pedal.
    CHECK(CalibrateInput(-1,source->kind,pedal)==1); // Full depression.
    CHECK(Near(CalibrateInput(0,source->kind,pedal),(.5f-.03f)/.97f));
    pedal.dead=.1f;pedal.saturation=.9f;
    CHECK(CalibrateInput(.8f,source->kind,pedal)<1e-6f);
    CHECK(CalibrateInput(-.8f,source->kind,pedal)==1);
    pedal.calibration=0;
    CHECK(CalibrateInput(-1,source->kind,pedal)==0 && CalibrateInput(1,source->kind,pedal)==1);
    pedal.calibration=2;pedal.dead=0;pedal.saturation=1;
    CHECK(CalibrateInput(-1,source->kind,pedal)==0 && CalibrateInput(0,source->kind,pedal)==0 && CalibrateInput(.4f,source->kind,pedal)==.4f);
    pedal.calibration=3;
    CHECK(CalibrateInput(1,source->kind,pedal)==0 && CalibrateInput(0,source->kind,pedal)==0 && CalibrateInput(-.4f,source->kind,pedal)==.4f);
    CHECK(CalibrateInput(std::numeric_limits<float>::quiet_NaN(),source->kind,pedal)==0);
    pedal.dead=pedal.saturation;CHECK(CalibrateInput(-1,source->kind,pedal)==0);

    Binding trigger{"xinput_pad","Accelerate","xinput_right_trigger",0,0,1,"xinput:3"};
    const auto rightTrigger=ParseInputControl(trigger);CHECK(rightTrigger && rightTrigger->kind==InputKind::PositiveAxis && rightTrigger->index==5);
    CHECK(CalibrateInput(0,rightTrigger->kind,trigger)==0 && CalibrateInput(.6f,rightTrigger->kind,trigger)==.6f && CalibrateInput(1,rightTrigger->kind,trigger)==1);
    trigger.input="xinput_left_stick_y";const auto stick=ParseInputControl(trigger);CHECK(stick && stick->kind==InputKind::SignedAxis && stick->index==1);
    trigger.input="xinput_dpad_right";CHECK(ParseInputControl(trigger)->index==3);
    trigger.input="xinput_button_y";CHECK(ParseInputControl(trigger)->index==15);
    trigger.input="xinput_invented";CHECK(!ParseInputControl(trigger));
    Binding button{family,"Gear 1","di_button_127",0,0,1,pedal.deviceId};
    CHECK(ParseInputControl(button)->kind==InputKind::Button && ParseInputControl(button)->index==127);
    CHECK(CalibrateInput(0,InputKind::Button,button)==0 && CalibrateInput(1,InputKind::Button,button)==1);
    button.input="di_button_128";CHECK(!ParseInputControl(button));
    button.input="di_dpad_3_left";const auto hat=ParseInputControl(button);CHECK(hat && hat->kind==InputKind::Hat && hat->index==3 && hat->direction==3);
    CHECK(HatValue(UINT32_MAX,0)==0 && HatValue(65535,0)==0 && HatValue(36000,0)==0);
    CHECK(HatValue(0,0)==1 && HatValue(9000,1)==1 && HatValue(18000,2)==1 && HatValue(27000,3)==1);
    CHECK(HatValue(4500,0)==1 && HatValue(4500,1)==1 && HatValue(4500,2)==0);
    CHECK(HatValue(31500,3)==1 && HatValue(31500,0)==1);
    Binding key{"keyboard","Gear Up","vk_code_0x57",0,0,1,"keyboard"};
    CHECK(ParseInputControl(key)->kind==InputKind::Key && ParseInputControl(key)->index==87);

    BindingInputState clutch;
    CHECK(Zero(clutch.Update(true,1)) && !clutch.armed);
    CHECK(Zero(clutch.Update(true,.2f)) && !clutch.armed); // Still partly depressed.
    CHECK(Zero(clutch.Update(true,0)) && clutch.armed);
    const auto pressed=clutch.Update(true,1);CHECK(pressed.value==1 && pressed.held && pressed.pressed && !pressed.released);
    const auto held=clutch.Update(true,1);CHECK(held.held && !held.pressed && !held.released);
    const auto released=clutch.Update(true,0);CHECK(released.released && !released.pressed && !released.held && released.value==0);
    CHECK(Zero(clutch.Update(true,0)));
    CHECK(clutch.Update(true,1).pressed);
    CHECK(Zero(clutch.Update(false,1)) && !clutch.armed); // Focus loss/disconnect clears all edges.
    CHECK(Zero(clutch.Update(true,1)) && !clutch.armed); // Held through reconnect cannot drive.
    CHECK(Zero(clutch.Update(true,0)) && clutch.armed);
    CHECK(clutch.Update(true,1).pressed);
    CHECK(Zero(clutch.Update(true,std::numeric_limits<float>::quiet_NaN())) && !clutch.armed);
    CHECK(Zero(clutch.Update(true,1)) && !clutch.armed);

    BindingInputState gearOne,gearTwo;
    CHECK(Zero(gearOne.Update(true,1)) && !gearOne.armed);
    CHECK(Zero(gearTwo.Update(true,0)) && gearTwo.armed);
    CHECK(gearTwo.Update(true,1).pressed && !gearOne.armed); // Independent shifter actions.

    // Configure never touches hardware; protocol v2 remains supported even
    // while missing, so callers cannot silently sample a different instance.
    BindingInput input;
    pedal.calibration=1;pedal.dead=.03f;pedal.saturation=1;
    auto legacy=pedal;legacy.deviceId.clear();
    auto other=pedal;other.deviceId="{01234568-0000-0000-0000-504944564944}";
    input.Configure({pedal,other,legacy,key});
    CHECK(input.Samples().size()==4);
    CHECK(input.Samples()[0].supported && input.Samples()[1].supported && !input.Samples()[2].supported && input.Samples()[3].supported);
    for(const auto& sample:input.Samples())CHECK(!sample.connected && Zero(sample.state));
    input.Configure({});CHECK(input.Samples().empty());
    input.Release();input.Poll();CHECK(input.Samples().empty());
    if(OpenerWatch(family) || HatsWatch(family))return 1;
    std::puts("driving_controls_input: calibration, mapping, neutral rearm and protocol identity tests passed");
    return 0;
}
