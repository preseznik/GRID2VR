#include "controller_rumble.h"
#include <cstring>

namespace grid2vr::rumble {
void Mixer::Configure(const Settings& value,bool telemetry) {
    settings=value;g=value.strength/100.0;
    telemetryOn=telemetry && value.Effects();
    engineShare=telemetryOn?value.engine/100.0:0.0;
    brakeShare=telemetryOn?value.brake/100.0:0.0;
}

bool Mixer::InUse(DWORD index,uint64_t now) const {
    return index<XUSER_MAX_COUNT && rumble::InUse(gameRumbled[index].load(),lastInput[index].load(),now);
}

XINPUT_VIBRATION Mixer::Shape(DWORD index,const XINPUT_VIBRATION& game,uint64_t now,Extra& extra) {
    extra={};
    if(index<XUSER_MAX_COUNT && (game.wLeftMotorSpeed || game.wRightMotorSpeed)) gameRumbled[index]=true;
    if(telemetryOn && InUse(index,now)) {
        float f[packetFloats];uint64_t at{},moved{};
        AcquireSRWLockShared(&telemetryLock);
        std::memcpy(f,packet,sizeof(f));at=received;moved=timeMoved;
        ReleaseSRWLockShared(&telemetryLock);
        extra=Compute(f,at,moved,engineShare,brakeShare,now);
    }
    return {Mix(Boost(game.wLeftMotorSpeed,g),extra.heavy),Mix(Boost(game.wRightMotorSpeed,g),extra.light)};
}

void Mixer::Sent(DWORD index,const XINPUT_VIBRATION& game,const XINPUT_VIBRATION& sent,const Extra& extra,DWORD result,uint64_t now) {
    ++sends;
    if(sent.wLeftMotorSpeed!=game.wLeftMotorSpeed || sent.wRightMotorSpeed!=game.wRightMotorSpeed)++changed;
    const bool added=extra.heavy>0.0 || extra.light>0.0;
    if(added)++extraSends;
    if(index>=XUSER_MAX_COUNT) return;
    AcquireSRWLockExclusive(&windowLock);
    if(!first[index].seen) first[index]={true,false,result};
    Window& w=windows[index];
    ++w.sends;
    if(result!=ERROR_SUCCESS) {++w.failed;w.lastError=result;}
    if(game.wLeftMotorSpeed || game.wRightMotorSpeed) {
        ++w.on;
        w.peakLeft=std::max(w.peakLeft,game.wLeftMotorSpeed);w.peakRight=std::max(w.peakRight,game.wRightMotorSpeed);
        w.sumLeft+=game.wLeftMotorSpeed;w.sumRight+=game.wRightMotorSpeed;
    }
    if(added)++w.extra;
    w.engine=std::max(w.engine,extra.engine);w.brake=std::max(w.brake,extra.brake);
    if(extra.locked)++w.locks;
    if(!windowStart) windowStart=now;
    ReleaseSRWLockExclusive(&windowLock);
}

void Mixer::Input(DWORD index,const XINPUT_GAMEPAD& pad,uint64_t now) {
    if(index<XUSER_MAX_COUNT && Moved(pad)) lastInput[index]=now;
}

void Mixer::Packet(const float* floats,int length,uint64_t now) {
    if(!floats || length!=packetBytes) {
        int none=-1;wrongLength.compare_exchange_strong(none,length);
        ++wrongSize;return;
    }
    AcquireSRWLockExclusive(&telemetryLock);
    if(floats[0]!=packet[0]) timeMoved=now;
    std::memcpy(packet,floats,sizeof(packet));received=now;
    if(!firstPacket) {firstPacket=true;firstMax=floats[63];firstIdle=floats[64];firstGears=floats[65];firstRate=floats[37];}
    ReleaseSRWLockExclusive(&telemetryLock);
    ++packets;
}

void Mixer::Report(Log log,uint64_t now,bool samples) {
    if(!log) return;
    First firsts[XUSER_MAX_COUNT]{};Window closed[XUSER_MAX_COUNT]{};
    bool flush{};double seconds{};
    AcquireSRWLockExclusive(&windowLock);
    for(DWORD i=0;i<XUSER_MAX_COUNT;++i)
        if(first[i].seen && !first[i].logged) {first[i].logged=true;firsts[i]=first[i];}
    if(windowStart && now-windowStart>=windowMs) {
        flush=true;seconds=(now-windowStart)/1000.0;windowStart=now;
        for(DWORD i=0;i<XUSER_MAX_COUNT;++i) {closed[i]=windows[i];windows[i]={};}
    }
    ReleaseSRWLockExclusive(&windowLock);
    for(DWORD i=0;i<XUSER_MAX_COUNT;++i)
        if(firsts[i].seen)
            log("Rumble: the game sends vibration to controller %lu, result=%lu%s",i,firsts[i].result,
                firsts[i].result==ERROR_SUCCESS?"":firsts[i].result==ERROR_DEVICE_NOT_CONNECTED?" (no controller connected there)":"");
    float f[packetFloats]{};bool newPacket{},sample{};
    AcquireSRWLockShared(&telemetryLock);
    newPacket=firstPacket && !firstPacketLogged;
    sample=samples && received && now-received<=staleMs && now-sampled>=1000;
    if(sample) std::memcpy(f,packet,sizeof(f));
    ReleaseSRWLockShared(&telemetryLock);
    if(newPacket) {
        firstPacketLogged=true;
        log("Rumble telemetry: first packet on port %d (%s), engine rate=%.1f max=%.1f idle=%.1f, gears=%.0f",settings.port,
            settings.telemetry==Telemetry::Session?"the session's, kept on this PC":"the player's own, passed on",firstRate,firstMax,firstIdle,firstGears);
    }
    if(!wrongSizeLogged && wrongLength.load()!=-1) {
        wrongSizeLogged=true;
        log("Rumble telemetry: %d-byte packets on port %d; engine and braking rumble need extradata=3 (%d bytes)",wrongLength.load(),settings.port,packetBytes);
    }
    if(sample) {
        sampled=now;
        log("Rumble telemetry sample: time=%.2f speed=%.1f wheels=%.1f,%.1f,%.1f,%.1f throttle=%.2f brake=%.2f gear=%.0f rate=%.1f max=%.1f idle=%.1f gears=%.0f",
            f[0],f[7],f[25],f[26],f[27],f[28],f[29],f[31],f[33],f[37],f[63],f[64],f[65]);
    }
    if(!flush) return;
    for(DWORD i=0;i<XUSER_MAX_COUNT;++i) {
        const Window& w=closed[i];
        if(!w.on && w.engine<=0.0 && w.brake<=0.0 && !(w.failed && w.lastError!=ERROR_DEVICE_NOT_CONNECTED)) continue;
        log("Rumble controller %lu, last %.0f s: %u sends, %u vibrating, peak left=%u right=%u, average while on left=%llu right=%llu, "
            "engine peak=%.0f%% braking peak=%.0f%% (%u locked), %u with engine or braking, telemetry packets=%u, failed=%u (last %lu), strength=%.0f%%, %s",
            i,seconds,w.sends,w.on,w.peakLeft,w.peakRight,w.on?w.sumLeft/w.on:0ull,w.on?w.sumRight/w.on:0ull,w.engine*100.0,w.brake*100.0,w.locks,w.extra,
            packets.load(),w.failed,w.lastError,g*100.0,
            gameRumbled[i]?"in use (the game rumbles it)":InUse(i,now)?"in use (input)":"not in use");
    }
}
}
