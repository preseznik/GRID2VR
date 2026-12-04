#include "controller_rumble.h"
#include <cmath>
#include <cstdarg>
#include <cstdio>
#include <sstream>
#include <string>
#include <vector>

using namespace grid2vr::rumble;
#define CHECK(value) do {if(!(value)){std::printf("controller rumble check line %d: %s\n",__LINE__,#value);return 1;}} while(false)

namespace {
bool Parses(const char* text,Settings* out=nullptr) {std::istringstream in(text);Settings s;const bool ok=ReadRequest(in,s);if(out)*out=s;return ok;}
bool Near(double a,double b) {return std::fabs(a-b)<1e-9;}
std::vector<std::string> lines;
void Capture(const char* format,...) {
    char text[1024]{};va_list args;va_start(args,format);vsnprintf(text,sizeof(text),format,args);va_end(args);lines.emplace_back(text);
}
bool Logged(const char* part) {for(const auto& l:lines) if(l.find(part)!=std::string::npos) return true;return false;}
// A packet: game time t, speed, all four wheels at wheel, throttle, brake, engine rate, max 733, idle 115.2, 6 gears.
struct Packet {float f[packetFloats]{};};
Packet Make(float t,float speed,float wheel,float throttle,float brake,float rate) {
    Packet p;p.f[0]=t;p.f[7]=speed;for(int i=25;i<=28;++i)p.f[i]=wheel;p.f[29]=throttle;p.f[31]=brake;p.f[33]=3;p.f[37]=rate;
    p.f[63]=733.0f;p.f[64]=115.2f;p.f[65]=6;return p;
}
}

int main() {
    // rumble.request
    Settings s;
    CHECK(Parses("300 0 0",&s) && s==(Settings{300,0,0,0,Telemetry::None}) && !s.Effects());
    CHECK(Parses("300 40 60 20799 session",&s) && s==(Settings{300,40,60,20799,Telemetry::Session}) && s.Effects());
    CHECK(Parses("100 0 60 20777 own\r\n",&s) && s==(Settings{100,0,60,20777,Telemetry::Own}) && s.Effects());
    CHECK(Parses("100 0 0 20799 session",&s) && !s.Effects());
    for(const char* bad:{"","99 0 0","401 0 0","300 -1 0","300 0 101","300 40 60","300 40 60 0 session","300 40 60 65536 own",
                         "300 40 60 20799 other","300 40 60 20799 session x","300.5 0 0","300 40 60 20799","300 0 0 20799"})
        CHECK(!Parses(bad));

    // Strength: 1 - (1 - x)^g; zero stays zero, non-zero never below 1, 100% unchanged.
    CHECK(Boost(0,3.0)==0 && Boost(1,3.0)>=1 && Boost(65535,3.0)==65535 && Boost(12345,1.0)==12345);
    CHECK(Boost(6554,3.0)==static_cast<WORD>(std::lround((1.0-std::pow(1.0-6554/65535.0,3.0))*65535.0)));
    CHECK(Boost(6554,3.0)>2*6554 && Boost(60000,3.0)<65535 && Boost(60000,3.0)>60000);
    for(int v=1,last=0;v<=65535;v+=97) {const int b=Boost(static_cast<WORD>(v),4.0);CHECK(b>=v && b>=last);last=b;}
    CHECK(Mix(1000,0.0)==1000 && Mix(1000,0.5)==32768 && Mix(40000,0.5)==40000 && Mix(0,1.5)==65535);

    // Engine: ENGINE x (0.15 + 0.85 r^2) on the light motor.
    const uint64_t now=100000;
    auto idle=Make(10,0,0,0,0,115.2f);
    auto e=Compute(idle.f,now,now,0.4,0.6,now);
    CHECK(Near(e.engine,0.4*0.15) && Near(e.light,0.4*0.15) && e.heavy==0 && e.brake==0 && !e.locked);
    auto half=Make(10,10,10,0.5f,0,115.2f+0.5f*(733.0f-115.2f));
    e=Compute(half.f,now,now,0.4,0.0,now);
    CHECK(std::fabs(e.engine-0.4*(0.15+0.85*0.25))<1e-6 && e.heavy==0);
    // The limiter: an 8 Hz pulse of ENGINE x 0.35 on the heavy motor with the throttle down.
    auto limiter=Make(10,30,30,1.0f,0,740.0f);
    const uint64_t on=62*1001,off=62*1000;
    CHECK(Near(Compute(limiter.f,on,on,0.4,0,on).heavy,0.4*0.35) && Compute(limiter.f,off,off,0.4,0,off).heavy==0);
    CHECK(Near(Compute(limiter.f,on,on,0.4,0,on).engine,0.4));
    auto lifted=Make(10,30,30,0.5f,0,740.0f);
    CHECK(Compute(lifted.f,on,on,0.4,0,on).heavy==0);
    // No engine without a usable idle..max range, or with the engine off.
    auto flat=idle;flat.f[63]=flat.f[64];
    CHECK(Compute(flat.f,now,now,0.4,0,now).engine==0);
    auto stalled=idle;stalled.f[37]=0;
    CHECK(Compute(stalled.f,now,now,0.4,0,now).engine==0);
    // Braking: BRAKE x 0.6 x brake x min(1, speed / 20) on the heavy motor.
    auto braking=Make(10,30,30,0,1.0f,400);
    e=Compute(braking.f,now,now,0.0,0.6,now);
    CHECK(Near(e.brake,0.6*0.6) && Near(e.heavy,0.6*0.6) && e.light==0 && !e.locked);
    auto slow=Make(10,10,10,0,0.5f,400);
    CHECK(Near(Compute(slow.f,now,now,0,0.6,now).brake,0.6*0.6*0.5*0.5));
    auto light=Make(10,30,30,0,0.04f,400);auto parked=Make(10,0.5f,0.5f,0,1,400);
    CHECK(Compute(light.f,now,now,0,0.6,now).brake==0 && Compute(parked.f,now,now,0,0.6,now).brake==0);
    // A wheel under 60% of the car's speed: a 12 Hz pulse on both motors.
    auto locked=braking;locked.f[27]=5;
    const uint64_t high=40*1001,low=40*1000;
    e=Compute(locked.f,high,high,0.0,0.6,high);
    CHECK(e.locked && Near(e.heavy,0.6) && Near(e.light,0.6*0.8));
    e=Compute(locked.f,low,low,0.0,0.6,low);
    CHECK(e.locked && Near(e.heavy,std::max(0.6*0.6,0.6*0.35)) && Near(e.light,0.6*0.35*0.8));
    // Stopping: no packet for 0.2 s, or the game time still for 0.25 s (pause).
    CHECK(Compute(braking.f,now-200,now,0,0.6,now).brake>0 && Compute(braking.f,now-201,now,0,0.6,now).brake==0);
    CHECK(Compute(braking.f,now,now-250,0,0.6,now).brake>0 && Compute(braking.f,now,now-251,0,0.6,now).brake==0);
    CHECK(Compute(braking.f,0,0,0,0.6,now).brake==0 && Compute(braking.f,now,now,0,0,now).heavy==0);

    // In use: the game's rumble reached it, or input moved in the last 20 s.
    XINPUT_GAMEPAD pad{};
    CHECK(!Moved(pad));
    pad.bLeftTrigger=XINPUT_GAMEPAD_TRIGGER_THRESHOLD;CHECK(!Moved(pad));
    pad.bLeftTrigger=XINPUT_GAMEPAD_TRIGGER_THRESHOLD+1;CHECK(Moved(pad));pad={};
    pad.sThumbLX=XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE;CHECK(!Moved(pad));
    pad.sThumbLX=-XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE-1;CHECK(Moved(pad));pad={};
    pad.sThumbRY=XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE+1;CHECK(Moved(pad));pad={};
    pad.sThumbRY=-32768;CHECK(Moved(pad));pad={};
    pad.wButtons=XINPUT_GAMEPAD_A;CHECK(Moved(pad));
    CHECK(InUse(true,0,now) && !InUse(false,0,now) && InUse(false,now-19999,now) && !InUse(false,now-20000,now));

    // The live mixer, as the detours drive it.
    {
        Mixer mixer;
        mixer.Configure({300,40,60,20799,Telemetry::Session},true);
        CHECK(mixer.Telemetry() && Near(mixer.Strength(),3.0));
        Extra extra{};
        // Fresh telemetry at idle, but a keyboard player: the game sends zeros to pad 0.
        uint64_t t=1000000;
        auto p=Make(1.0f,0,0,0,0,115.2f);
        mixer.Packet(p.f,packetBytes,t);
        XINPUT_VIBRATION zero{};
        auto sent=mixer.Shape(0,zero,t+10,extra);
        CHECK(sent.wLeftMotorSpeed==0 && sent.wRightMotorSpeed==0 && !mixer.InUse(0,t+10));
        mixer.Sent(0,zero,sent,extra,ERROR_SUCCESS,t+10);
        // The pad's input moves: it is in use for 20 s and gets the idle hum on the light motor.
        pad={};pad.wButtons=XINPUT_GAMEPAD_A;mixer.Input(0,pad,t+20);
        sent=mixer.Shape(0,zero,t+30,extra);
        CHECK(sent.wLeftMotorSpeed==0 && sent.wRightMotorSpeed==Mix(0,0.4*0.15) && Near(extra.engine,0.4*0.15));
        // The game's own rumble is boosted, and the stronger value wins on each motor.
        XINPUT_VIBRATION kerb{8000,20000};
        sent=mixer.Shape(0,kerb,t+40,extra);
        CHECK(sent.wLeftMotorSpeed==Boost(8000,3.0) && sent.wRightMotorSpeed==Boost(20000,3.0));
        mixer.Sent(0,kerb,sent,extra,ERROR_SUCCESS,t+40);
        // Paused: game time still for more than 0.25 s; only the boosted game rumble is left.
        mixer.Packet(p.f,packetBytes,t+240);
        sent=mixer.Shape(0,zero,t+260,extra);
        CHECK(sent.wRightMotorSpeed==0 && extra.engine==0);
        // Resumed, then no packets (menus, loading): nothing after 0.2 s.
        auto q=Make(2.0f,0,0,0,0,115.2f);mixer.Packet(q.f,packetBytes,t+300);
        CHECK(mixer.Shape(0,zero,t+500,extra).wRightMotorSpeed>0 && mixer.Shape(0,zero,t+501,extra).wRightMotorSpeed==0);
        // Pad 1 never moved and the game never rumbled it.
        CHECK(mixer.Shape(1,zero,t+310,extra).wRightMotorSpeed==0 && !mixer.InUse(1,t+310));
        // Pad 2 got the game's rumble once: in use for the session.
        sent=mixer.Shape(2,XINPUT_VIBRATION{100,0},t+320,extra);
        mixer.Sent(2,XINPUT_VIBRATION{100,0},sent,extra,ERROR_DEVICE_NOT_CONNECTED,t+320);
        CHECK(mixer.InUse(2,t+400000));
        // Wrong-size packets do not replace the last good one and are logged once.
        mixer.Packet(nullptr,100,t+330);mixer.Packet(nullptr,100,t+340);
        lines.clear();
        mixer.Report(Capture,t+350);
        CHECK(Logged("Rumble: the game sends vibration to controller 0, result=0") &&
              Logged("Rumble: the game sends vibration to controller 2, result=1167 (no controller connected there)"));
        CHECK(Logged("Rumble telemetry: first packet on port 20799 (the session's, kept on this PC), engine rate=115.2 max=733.0 idle=115.2, gears=6"));
        CHECK(Logged("Rumble telemetry: 100-byte packets on port 20799; engine and braking rumble need extradata=3 (264 bytes)"));
        CHECK(!Logged("Rumble controller"));
        lines.clear();mixer.Report(Capture,t+360);CHECK(lines.empty());
        // The 10 s line, for a controller that vibrated or failed, with the game's values before the strength.
        mixer.Report(Capture,t+10+windowMs);
        CHECK(Logged("Rumble controller 0, last 10 s: 2 sends, 1 vibrating, peak left=8000 right=20000, average while on left=8000 right=20000, "
                     "engine peak=6% braking peak=0% (0 locked), 1 with engine or braking, telemetry packets=3, failed=0 (last 0), strength=300%, in use (the game rumbles it)"));
        CHECK(Logged("Rumble controller 2, last 10 s: 1 sends, 1 vibrating") && !Logged("Rumble controller 1"));
        const auto counts=mixer.Counts();
        // Pad 2 is in use once the game rumbles it, so its send also carries the engine.
        CHECK(counts.sends==3 && counts.changed==2 && counts.extra==2 && counts.packets==3 && counts.wrongSize==2);
        // Diagnostic samples: one line a second while packets are fresh.
        lines.clear();mixer.Packet(q.f,packetBytes,t+20000);mixer.Report(Capture,t+20001,true);mixer.Report(Capture,t+20100,true);
        CHECK(lines.size()==1 && Logged("Rumble telemetry sample: time=2.00 speed=0.0"));
    }
    {
        // Strength only: no telemetry, no input watching, no extra.
        Mixer mixer;
        mixer.Configure({200,0,0,0,Telemetry::None},false);
        CHECK(!mixer.Telemetry());
        Extra extra{};
        auto p=Make(1.0f,0,0,0,0,400);mixer.Packet(p.f,packetBytes,5000);
        pad={};pad.wButtons=XINPUT_GAMEPAD_A;mixer.Input(0,pad,5000);
        const auto sent=mixer.Shape(0,XINPUT_VIBRATION{0,0},5001,extra);
        CHECK(sent.wLeftMotorSpeed==0 && sent.wRightMotorSpeed==0 && extra.engine==0);
        CHECK(mixer.Shape(0,XINPUT_VIBRATION{30000,0},5002,extra).wLeftMotorSpeed==Boost(30000,2.0));
        // Engine and braking asked for, but sendto could not be watched.
        Mixer unwatched;unwatched.Configure({300,40,60,20799,Telemetry::Own},false);
        CHECK(!unwatched.Telemetry());
    }
    std::puts("PASS: rumble request, strength curve, engine/braking formulas, stop and in-use rules, mixer and its log lines");
    return 0;
}
