#pragma once
#include <windows.h>
#include <Xinput.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <istream>
#include <string>

namespace grid2vr::rumble {
// Controller rumble, ported from GRID Autosport VR 0.2.16 (its docs/controller-rumble-port.md).
//
// The game's rumble. GRID 2 drives an Xbox controller's two motors through XInputSetState
// (XINPUT1_3 ordinal 3, imported by grid2_avx.exe and grid2.exe) from its force feedback system.
// forcefeedback/effectsetup.xml scales most effects far down for a pad (surfaces 0.075-0.3,
// scrapes 0.07; collisions 0.9-1.0, gear change 0.65) and devicesetup.xml scales the pad by 0.8
// again, so players feel hard hits and little else. Strength g = PERCENT / 100 (100-400): each
// motor's x (0-1) becomes 1 - (1 - x)^g, weak rumble about g times stronger, strong rumble easing
// towards full. Zero stays zero; a non-zero result is never below 1.
//
// Engine and braking. The game has no rumble for the engine while driving (FFBRevs plays only
// standing still in neutral) or for braking. They are made from the game's own motion telemetry:
// <motion extradata="3"> sends one 264-byte packet of 66 little-endian floats per frame through
// WS2_32 sendto (ordinal 20). Fields used (the Codemasters extradata 3 layout, as in Autosport):
//   [0] game time (stops in the pause menu)  [7] speed m/s  [25-28] wheel speeds m/s
//   [29] throttle 0-1  [31] brake 0-1  [37] engine rate  [63] max rate  [64] idle rate  [65] gears
// Only the ratio between idle and max is used, so the unit of [37] does not matter as long as
// [63] and [64] share it.
// Engine, on the light (right) motor: ENGINE x (0.15 + 0.85 r^2), and at the limiter (r > 0.97
// with the throttle down) an 8 Hz pulse of ENGINE x 0.35 on the heavy (left) motor.
// Braking, on the heavy motor: BRAKE x 0.6 x brake x min(1, speed / 20 m/s); a wheel turning at
// under 60% of the car's speed while braking (a lock, or ABS working) adds a 12 Hz pulse on both.
// Each motor sends the strongest of the game's (with its strength) and these. They stop when no
// packet came for 0.2 s or the game time stood still for 0.25 s (menus, loading, pause), and go
// only to a controller in use: one the game's own rumble has reached this session, or whose
// buttons, triggers or sticks moved in the last 20 s.
enum class Telemetry {None,Session,Own};
struct Settings {
    int strength=100; // percent, 100..400; 100 is the game's own rumble
    int engine=0;     // percent, 0..100
    int brake=0;      // percent, 0..100
    int port=0;       // the telemetry port, 1..65535, with Session or Own
    Telemetry telemetry=Telemetry::None;
    bool operator==(const Settings&) const=default;
    // Engine or braking rumble from telemetry.
    bool Effects() const {return (engine>0 || brake>0) && telemetry!=Telemetry::None;}
};
inline bool ValidSettings(const Settings& value) {
    if(value.strength<100 || value.strength>400 || value.engine<0 || value.engine>100 || value.brake<0 || value.brake>100) return false;
    if(value.telemetry==Telemetry::None) return value.port==0 && value.engine==0 && value.brake==0;
    return value.port>=1 && value.port<=65535;
}
inline const char* TelemetryName(Telemetry value) {
    return value==Telemetry::Session?"session":value==Telemetry::Own?"own":"none";
}
// rumble.request: "<strength> <engine> <brake>" with engine and brake 0, or
// "<strength> <engine> <brake> <port> session|own". Whole numbers only.
inline bool ReadRequest(std::istream& input,Settings& result) {
    Settings candidate;
    if(!(input>>candidate.strength>>candidate.engine>>candidate.brake)) return false;
    input>>std::ws;
    if(!input.eof()) {
        std::string mode;
        if(!(input>>candidate.port>>mode)) return false;
        if(mode=="session") candidate.telemetry=Telemetry::Session;
        else if(mode=="own") candidate.telemetry=Telemetry::Own;
        else return false;
        input>>std::ws;
        if(!input.eof()) return false;
    }
    if(!ValidSettings(candidate)) return false;
    result=candidate;return true;
}

inline constexpr int packetFloats=66,packetBytes=packetFloats*4;
inline constexpr uint64_t staleMs=200,stillMs=250,inputHoldMs=20000,windowMs=10000;

// The game's motor value with strength g (1 = unchanged).
inline WORD Boost(WORD speed,double g) {
    if(!speed || g==1.0) return speed;
    const double x=speed/65535.0;
    return static_cast<WORD>(std::clamp(std::lround((1.0-std::pow(1.0-x,g))*65535.0),1L,65535L));
}
// The stronger of the game's (boosted) value and the extra rumble (0-1).
inline WORD Mix(WORD game,double extra) {
    return std::max(game,static_cast<WORD>(std::clamp(std::lround(extra*65535.0),0L,65535L)));
}

// Engine and braking rumble now: heavy (left) and light (right) motor, 0-1.
struct Extra {double heavy{},light{},engine{},brake{};bool locked{};};
// f: the newest packet; received: when it came; moved: when its game time last changed (ms).
inline Extra Compute(const float* f,uint64_t received,uint64_t moved,double engineShare,double brakeShare,uint64_t now) {
    Extra extra{};
    if(engineShare<=0.0 && brakeShare<=0.0) return extra;
    if(!received || now-received>staleMs || now-moved>stillMs) return extra;
    const double speed=std::fabs(f[7]),throttle=std::clamp(static_cast<double>(f[29]),0.0,1.0),brake=std::clamp(static_cast<double>(f[31]),0.0,1.0);
    const double idle=f[64],max=f[63],rate=f[37];
    if(engineShare>0.0 && max>idle+1.0 && rate>0.0) {
        const double r=std::clamp((rate-idle)/(max-idle),0.0,1.0);
        extra.engine=engineShare*(0.15+0.85*r*r);
        extra.light=extra.engine;
        if(r>0.97 && throttle>0.8 && (now/62)%2) extra.heavy=engineShare*0.35;
    }
    if(brakeShare>0.0 && brake>0.05 && speed>1.0) {
        extra.brake=brakeShare*0.6*brake*std::min(1.0,speed/20.0);
        double slowest=1e9;
        for(int i=25;i<=28;++i) slowest=std::min(slowest,std::fabs(static_cast<double>(f[i])));
        if(brake>0.2 && speed>3.0 && slowest<0.6*speed) {
            extra.locked=true;
            const double pulse=brakeShare*((now/40)%2?1.0:0.35);
            extra.brake=std::max(extra.brake,pulse);
            extra.light=std::max(extra.light,pulse*0.8);
        }
        extra.heavy=std::max(extra.heavy,extra.brake);
    }
    return extra;
}

// A controller in use: the game's own rumble reached it, or its input moved lately.
inline bool Moved(const XINPUT_GAMEPAD& pad) {
    return pad.wButtons || pad.bLeftTrigger>XINPUT_GAMEPAD_TRIGGER_THRESHOLD || pad.bRightTrigger>XINPUT_GAMEPAD_TRIGGER_THRESHOLD ||
           std::abs(pad.sThumbLX)>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE || std::abs(pad.sThumbLY)>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE ||
           std::abs(pad.sThumbRX)>XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE || std::abs(pad.sThumbRY)>XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE;
}
inline bool InUse(bool gameRumbled,uint64_t lastInput,uint64_t now) {
    return gameRumbled || (lastInput && now-lastInput<inputHoldMs);
}

// The live state behind ffb_observer's XInput and sendto detours (controller_rumble.cpp).
// The detours call Shape/Sent, Input and Packet from the game's threads; Report writes the log
// from the controller thread (Present) only. Times are GetTickCount64 milliseconds.
class Mixer {
public:
    using Log=void(*)(const char* format,...);
    // Once, before any other call. telemetry: sendto is watched for settings.port.
    void Configure(const Settings& value,bool telemetry);
    bool Telemetry() const {return telemetryOn;}
    double Strength() const {return g;}
    // The motors to send in place of the game's vibration for controller index; extra receives
    // the engine and braking part.
    XINPUT_VIBRATION Shape(DWORD index,const XINPUT_VIBRATION& game,uint64_t now,Extra& extra);
    // After the send, for the log: the game's values (before the strength), the extra, the result.
    void Sent(DWORD index,const XINPUT_VIBRATION& game,const XINPUT_VIBRATION& sent,const Extra& extra,DWORD result,uint64_t now);
    // XInputGetState read this pad.
    void Input(DWORD index,const XINPUT_GAMEPAD& pad,uint64_t now);
    // A datagram to the telemetry port; floats only when it is packetBytes long.
    void Packet(const float* floats,int length,uint64_t now);
    bool InUse(DWORD index,uint64_t now) const;
    // Pending log lines; samples: also one telemetry line a second (diagnostic logging).
    void Report(Log log,uint64_t now,bool samples=false);
    struct Totals {uint32_t sends{},changed{},extra{},packets{},wrongSize{};};
    Totals Counts() const {return {sends.load(),changed.load(),extraSends.load(),packets.load(),wrongSize.load()};}
private:
    struct Window {uint32_t sends{},on{},failed{},locks{},extra{};DWORD lastError{};WORD peakLeft{},peakRight{};
        uint64_t sumLeft{},sumRight{};double engine{},brake{};};
    struct First {bool seen{},logged{};DWORD result{};};
    Settings settings;
    double g=1.0,engineShare{},brakeShare{};
    bool telemetryOn{};
    std::atomic<bool> gameRumbled[XUSER_MAX_COUNT]{};
    std::atomic<uint64_t> lastInput[XUSER_MAX_COUNT]{};
    mutable SRWLOCK telemetryLock=SRWLOCK_INIT;
    float packet[packetFloats]{};
    uint64_t received{},timeMoved{},sampled{};
    bool firstPacket{},firstPacketLogged{},wrongSizeLogged{};
    float firstMax{},firstIdle{},firstGears{},firstRate{};
    std::atomic<int> wrongLength{-1};
    std::atomic<uint32_t> sends{},changed{},extraSends{},packets{},wrongSize{};
    SRWLOCK windowLock=SRWLOCK_INIT;
    Window windows[XUSER_MAX_COUNT]{};
    First first[XUSER_MAX_COUNT]{};
    uint64_t windowStart{};
};
}
