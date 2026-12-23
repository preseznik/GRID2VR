#include "race_pause.h"
#include <windows.h>
#include <array>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <vector>

using namespace grid2vr::racepause;
#define CHECK(value) do {if(!(value)){printf("Failed line %d: %s\n",__LINE__,#value);return 1;}} while(false)
namespace {
uint8_t* image{};
uint32_t broadcaster[2]{};
struct Sent {void* target;uint32_t table,zero,state;};
std::vector<Sent> sent;
unsigned lookups{};
const char* wantedName{};
void Jump(uint32_t at,void* function) {
    image[at]=0xe9;const auto displacement=static_cast<uint32_t>(reinterpret_cast<uintptr_t>(function)-reinterpret_cast<uintptr_t>(image+at+5));
    std::memcpy(image+at+1,&displacement,4);
}
void** __fastcall Lookup(void** handle,void*,const char* name) {++lookups;wantedName=name;*handle=broadcaster;return handle;}
void* __fastcall Queue(void* target,void*,const uint32_t* message) {sent.push_back({target,message[0],message[1],message[2]});return nullptr;}
void Put(uintptr_t at,uint32_t value) {std::memcpy(reinterpret_cast<void*>(at),&value,4);}
}
int wmain(int argc,wchar_t** argv) {
    // A pause that was already there is never taken over or lifted.
    Policy policy;
    CHECK(policy.Update(false,true)==Action::None);
    CHECK(policy.Update(true,true)==Action::Pause && policy.Held());
    for(unsigned i=0;i<100;++i)CHECK(policy.Update(true,false)==Action::None && policy.Held());
    CHECK(policy.Update(false,false)==Action::Resume && !policy.Held());
    CHECK(policy.Update(false,true)==Action::None);
    CHECK(policy.Update(true,false)==Action::None && !policy.Held());
    CHECK(policy.Update(true,true)==Action::None && !policy.Held());
    CHECK(policy.Update(false,true)==Action::None);

    CHECK(argc==2);
    std::ifstream input(argv[1],std::ios::binary);CHECK(input);
    struct Fixture {uint32_t rva;std::vector<uint8_t> bytes;std::vector<uint32_t> relocations;};
    std::vector<Fixture> fixtures;
    while(input.peek()!=std::char_traits<char>::eof()) {
        std::array<uint32_t,3> row{};CHECK(input.read(reinterpret_cast<char*>(row.data()),sizeof(row)));CHECK(row[1]<=256 && row[2]<=16);
        Fixture item{row[0],std::vector<uint8_t>(row[1]),std::vector<uint32_t>(row[2])};
        CHECK(input.read(reinterpret_cast<char*>(item.bytes.data()),item.bytes.size()));
        if(row[2])CHECK(input.read(reinterpret_cast<char*>(item.relocations.data()),item.relocations.size()*4));
        fixtures.push_back(std::move(item));
    }
    CHECK(fixtures.size()==23);
    constexpr size_t size=0xe40000;
    image=static_cast<uint8_t*>(VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_EXECUTE_READWRITE));CHECK(image);
    const auto base=reinterpret_cast<uintptr_t>(image);
    for(const auto& item:fixtures) {
        CHECK(item.rva+item.bytes.size()<size);std::memcpy(image+item.rva,item.bytes.data(),item.bytes.size());
        for(auto at:item.relocations) {
            CHECK(at+4<=item.bytes.size());uint32_t address{};std::memcpy(&address,item.bytes.data()+at,4);
            Put(base+item.rva+at,address+static_cast<uint32_t>(base-0x400000));
        }
    }
    CHECK(InstructionsMatch(base) && !InstructionsMatch(0));
    for(size_t i=0;i<7;++i)for(size_t at=0;at<fixtures[i].bytes.size();++at) {
        image[fixtures[i].rva+at]^=1;CHECK(!InstructionsMatch(base));image[fixtures[i].rva+at]^=1;
    }
    for(uint32_t at:{0xcce6b8u,0xcffc30u,0xc00e40u,0xc7b56cu}) {
        image[at]^=1;Host host;CHECK(!host.Initialize(base));CHECK(!std::strcmp(host.Reason(),"instruction_guard"));
        host.Update(true);CHECK(!host.Held());image[at]^=1;
    }
    Host host;CHECK(host.Initialize(base));
    // The guarded functions are only replaced after the checks above.
    Jump(0x343bd0,reinterpret_cast<void*>(Lookup));Jump(0x446a40,reinterpret_cast<void*>(Queue));
    uint8_t* owner=image+0xe30000;const auto pause=owner+0x2f6;
    Put(base+0xd98014,static_cast<uint32_t>(reinterpret_cast<uintptr_t>(owner)));Put(reinterpret_cast<uintptr_t>(owner),static_cast<uint32_t>(base+0xccaf10));
    host.Update(false);CHECK(sent.empty() && !lookups);
    // No registry yet: nothing is called, and the panel still works.
    host.Update(true);CHECK(sent.empty() && !lookups && !host.Held() && !std::strcmp(host.Reason(),"broadcaster_registry_unavailable"));
    host.Update(false);CHECK(sent.empty());
    Put(base+0xdd3850,static_cast<uint32_t>(base+0xcffc2c));
    for(unsigned round=1;round<=3;++round) {
        host.Update(true);CHECK(sent.size()==round*2-1 && lookups==1 && host.Held() && !std::strcmp(wantedName,"game broadcaster"));
        CHECK(sent.back().target==broadcaster && sent.back().table==base+0xcce6b4 && !sent.back().zero && sent.back().state==1);
        *pause=1;host.Update(true);CHECK(host.Held() && sent.size()==round*2-1);
        host.Update(false);CHECK(sent.size()==round*2 && sent.back().state==2 && !host.Held() && host.Pauses()==round && host.Resumes()==round);
        *pause=0;host.Update(false);CHECK(sent.size()==round*2);
    }
    // The pause menu was open first.
    *pause=1;host.Update(true);CHECK(sent.size()==6 && !host.Held() && !std::strcmp(host.Reason(),"already_paused"));
    host.Update(false);CHECK(sent.size()==6);
    CHECK(VirtualFree(image,0,MEM_RELEASE));
    puts("Panel pause: guards, one lookup, pause/resume messages, an earlier pause left alone and a missing registry pass.");
    return 0;
}
