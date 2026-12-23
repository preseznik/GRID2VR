#include "race_pause.h"
#include "chase_camera_state.h"
#include "game_executable.h"
#include "guarded_hooks.h"
#include <array>
#include <vector>

namespace grid2vr::racepause {
namespace {
struct Guard {uint32_t rva,length;const char* hash;std::vector<uint32_t> relocations;};
const std::array<Guard,7> guards{{
    {0x48ade5,102,"a42fe637a532c32e1a167e14594ab97c964c0356f43a83760705a94e51581962",{0x5,0x1e,0x2f,0x40}}, // The game's own request.
    {0x343bd0,22,"6511bb69123d999f85fd75954a8e840e756b0725b7d1772c1ec317d68615050b",{}},          // Look up a broadcaster by name.
    {0x446550,48,"0bc659b2ef946ce38268e2c65a6cebc7b602800556174206a53f78daf50c4d1c",{0x8,0x14}},
    {0x32c8f0,184,"a6bab84ef40bf23b7ea982200f5574009007a0fe3ea4fa398a55f93e6e992116",{}},         // Registry lookup, under its lock.
    {0x25b510,3,"19d200194d49b34530548575f37a1bb4203ee60f18d42f0084e86b7a8c899faa",{}},           // Handle -> object.
    {0x446a40,204,"63727e64135174e9c8c7fe928925b2d151da256bf544beca6494dd93b001415c",{0x31,0x3d}}, // Copy and queue, under its lock.
    {0x281b80,6,"bb51390cb0cab29c1e3f9aa9ece1552198d6eac72800a20ff9b5e46672ca4a3e",{0x1}},        // Message name.
}};
constexpr uint32_t messageTable=0xcce6b4,broadcasterName=0xc00e40,registry=0xdd3850,registryTable=0xcffc2c;
bool Read(uintptr_t at,void* value,size_t bytes) {return ReadMemory(reinterpret_cast<const void*>(at),value,bytes);}
bool Word(uintptr_t at,uintptr_t expected) {uint32_t value{};return Read(at,&value,4) && value==expected;}
template<size_t N> bool Text(uintptr_t at,const char (&expected)[N]) {
    std::array<char,N> value{};return Read(at,value.data(),N) && !std::memcmp(value.data(),expected,N);
}
struct Message {uint32_t table,zero,state;};
}
bool InstructionsMatch(uintptr_t base) {
    if(!base)return false;
    for(const auto& guard:guards) {
        std::vector<uint8_t> bytes(guard.length);
        if(!Read(base+guard.rva,bytes.data(),bytes.size()))return false;
        for(const auto at:guard.relocations) {
            uint32_t value{};std::memcpy(&value,bytes.data()+at,4);
            value-=static_cast<uint32_t>(base-0x400000);std::memcpy(bytes.data()+at,&value,4);
        }
        if(gameexe::Digest(bytes.data(),static_cast<ULONG>(bytes.size()))!=guard.hash)return false;
    }
    return Word(base+messageTable+4,base+0x281b80) && Word(base+registryTable+4,base+0x32c8f0) &&
        Text(base+broadcasterName,"game broadcaster") && Text(base+0xc7b56c,"BroadcastMessage_Pause");
}
bool Host::Initialize(uintptr_t base) {
    if(base_)return true;
    if(!InstructionsMatch(base) || !chasecamera::PauseGuardsMatch(base)) {reason_="instruction_guard";return false;}
    base_=base;reason_="ready";return true;
}
bool Host::Send(uint32_t state) {
    if(!broadcaster_) {
        // The registry object is constructed before main; check it is this type.
        if(!Word(base_+registry,base_+registryTable)) {reason_="broadcaster_registry_unavailable";return false;}
        void* handle{};
        using Lookup=void** (__thiscall*)(void**,const char*);
        reinterpret_cast<Lookup>(base_+0x343bd0)(&handle,reinterpret_cast<const char*>(base_+broadcasterName));
        if(!handle) {reason_="broadcaster_not_found";return false;}
        broadcaster_=handle;
    }
    const Message message{static_cast<uint32_t>(base_+messageTable),0,state};
    using Queue=void* (__thiscall*)(void*,const Message*);
    reinterpret_cast<Queue>(base_+0x446a40)(broadcaster_,&message);
    return true;
}
void Host::Update(bool panelOpen) {
    if(!base_)return;
    const auto read=[](uintptr_t at,void* value,size_t bytes) {return Read(at,value,bytes);};
    const bool running=chasecamera::WorldRunning(base_,read);
    switch(policy_.Update(panelOpen,running)) {
    case Action::Pause:
        sent_=Send(1);
        if(sent_) {++pauses_;reason_="paused";}
        break;
    case Action::Resume:
        if(sent_ && Send(2)) {++resumes_;reason_="resumed";}
        sent_=false;break;
    case Action::None:break;
    }
    if(panelOpen && !policy_.Held())reason_="already_paused";
}
}
