#include "opponent_names.h"
#include "game_executable.h"
#include "guarded_hooks.h"
#include <array>
#include <cstring>
#include <fstream>
#include <iomanip>
#include <string>
#include <string_view>
#include <vector>

namespace grid2vr::opponentnames {
namespace {
struct Guard {uint32_t rva,length;const char* hash;std::vector<uint32_t> relocations;};
// The code that hands out the drivers, and the game's own readers of every field used here.
const std::array<Guard,15> guards{{
    {0x62d590,178,"2f49491a8ae8e10b42e46d56197c2dd04c28dc04fce471419602abd11f6156cc",{0x7,0xa6}}, // Launcher sessions: the table, then one row for the player
    {0x62d891,38,"fcff9af49ee6f6d5f3aa7435ba2e613ee1210764cf4979bf9bb27f9124fb2a13",{}}, // and the next row for each opponent
    {0x2412d0,557,"61a88696de3da05a17c6c1fea8a2833f6d465ef1e3a27898a86a01375c01e278",{0x24,0x35,0x4c,0x55,0x79,0x9a,0xb6,0xdd,0x106,0x117,0x12c,0x13d,0x151,0x15a,0x17f,0x1a3,0x1cc,0x1e2,0x206,0x215}}, // Driver of one car: claims the preset, or keeps its own row
    {0x2c0d20,18,"a3c57f411d187ab356e214e4d9b1db76c300118049499efc7e4b92844178b524",{}}, // Next row
    {0x73d380,106,"55d12c4ba89468abc0f570567ff858cf8845a29a568169cdb887ee513b5f3336",{}}, // Search, row by row
    {0x2780e0,26,"d5c2fc4e53295920d18516cb4ae12869de64f037b5e37ed6727bd70b9fb1a0b3",{}}, // Current row
    {0x579b90,106,"06fa2f373903dd46be2ca7e23fe8702174df0a5241fc4da89945567644e4756a",{}}, // Search for a value
    {0xa5f70,56,"da876d41f2bdadafdd68f7e7d9aef6a4fe7511b68a124513230924960f451efa",{}}, // Row of a table
    {0x376b90,82,"8c63d1422f04d5dc6e84820f6d99a8848404e9f826db0867f12b22e538c89759",{}}, // Column by name
    {0x1c82a0,34,"5bd994d64ff791502cd354a9e2658474484f7a4e958e2695e1f3890001fb3613",{}}, // Column
    {0x121860,135,"4f1229885c8c4e57940ed4f52bbc026f9a46e0119256807e7cb6491ab96ff0de",{}}, // Text of a row
    {0x11daf0,175,"97b3a6381c948aefb125cd43ce6ba630312570632572710017963e3a40d1020a",{0x7b}}, // Writes a row value
    {0x113c0,78,"deba9ece8e51a46df8572eb91ecb2c7b1d576b7d897969ddc7c481e9799a4662",{}}, // Reads a row value
    {0x3927d0,150,"3ffe6b68247cb3bd2e39da1f9a4164f053a1d96775cc32886e88e2a45f889172",{}}, // Field of a row
    {0x478542,51,"8a6de791c907a24a664f4fdea2204038f507603816f67d1394ea0311e8b54f4a",{0x2}}, // The loaded database
}};
constexpr uint32_t databaseGlobal=0xdf9c3c,tableClass=0xd145b8,rowMark=0x2a2d;
constexpr uint32_t aiDriverTable=8,driverTable=89;
constexpr unsigned firstRow=1,racers=8; // The player's row, then up to seven opponents.
constexpr std::string_view preset="dev_1.0";
constexpr unsigned checkEvery=30,eagerAttempts=600;

uintptr_t base{};
std::filesystem::path output;
void (*write)(const char*,...){};
bool requested{},enabled{},failed{},claimed{};
const char* reason="not_requested";
uint64_t frames{},firstFrame{};
unsigned applications{},attempts{};
uint32_t presetId{},nameField{},hiddenName{};
std::array<uint32_t,racers> drivers{},stock{};
std::string signature;

template<class T> bool Read(uintptr_t at,T& value) {return ReadMemory(reinterpret_cast<const void*>(at),&value,sizeof(value));}
bool Pointer(uintptr_t at,uint32_t& value) {return Read(at,value) && value>=0x10000 && value<=UINT32_MAX-0x10000 && value%4==0;}
bool Writable(uintptr_t at) {
    MEMORY_BASIC_INFORMATION info{};
    return at && at%4==0 && VirtualQuery(reinterpret_cast<void*>(at),&info,sizeof(info)) && info.State==MEM_COMMIT && info.Type==MEM_PRIVATE && info.Protect==PAGE_READWRITE;
}
// One aligned value at a time, so the game never sees half of one.
bool Store(uintptr_t at,uint32_t value) {
    SIZE_T written{};return Writable(at) && WriteProcessMemory(GetCurrentProcess(),reinterpret_cast<void*>(at),&value,4,&written) && written==4;
}
bool Text(uintptr_t at,std::string_view wanted) {
    std::array<char,32> text{};
    return wanted.size()<text.size() && ReadMemory(reinterpret_cast<const void*>(at),text.data(),wanted.size()+1) &&
        std::string_view(text.data(),wanted.size())==wanted && !text[wanted.size()];
}
struct Table {uint32_t at{},stride{},pool{},tag{},columns{},columnCount{};};
bool Open(uint32_t database,uint32_t index,Table& table) {
    uint32_t count{},list{},type{};table={};
    return Read(database+0x5c,count) && index<count && count<=1024 && Pointer(database+0x60,list) && Pointer(list+index*4,table.at) &&
        Read(table.at,type) && type==base+tableClass && Read(table.at+0x30,table.stride) && table.stride>=8 && table.stride<=4096 && table.stride%4==0 &&
        Pointer(table.at+0x38,table.pool) && Read(table.at+0x3c,table.tag) && table.tag<=0xffff &&
        Read(table.at+0x28,table.columnCount) && table.columnCount && table.columnCount<=256 && Pointer(table.at+0x2c,table.columns);
}
bool Column(const Table& table,std::string_view name,uint32_t type,uint32_t& offset) {
    for(uint32_t i=0;i<table.columnCount;++i) {
        const auto at=table.columns+i*0x44;uint32_t found{};
        if(Text(at,name))return Read(at+0x20,found) && found==type && Read(at+0x3c,offset) && offset%4==0 && offset+4<=table.stride;
    }
    return false;
}
// 1 found, 0 past the last row, -1 not readable.
int Row(const Table& table,uint32_t index,uint32_t& row) {
    uint32_t block{};if(!Read(table.at+0x34,block))return -1;
    for(unsigned i=0;block && i<256;++i) {
        uint32_t count{},data{},mark{};if(!Read(block+0x14,count))return -1;
        if(index<count) {
            if(!Pointer(block,data))return -1;
            row=data+index*table.stride+4;return Read(row-4,mark) && mark==(rowMark|table.tag<<16)?1:-1;
        }
        index-=count;if(!Read(block+0x10,block))return -1;
    }
    return block?-1:0;
}
bool PoolText(const Table& table,uint32_t offset,uintptr_t& at) {
    uint32_t start{},size{},data{},list{},end{};
    if(!Read(table.pool+0x28,data) || !Read(table.pool+0x2c,size) || !Read(table.pool+4,list) || !Read(table.pool+8,end) || end<list || (end-list)/4>4096)return false;
    for(unsigned i=0;;++i) {
        if(offset-start<size) {at=uintptr_t(data)+(offset-start);return data>=0x10000;}
        uint32_t next{};start+=size;
        if(i>=(end-list)/4 || !Pointer(list+i*4,next) || !Read(next+0x14,data) || !Read(next+0x18,size))return false;
    }
}
// Where the values are and what they hold now. Found again from the game's root each time.
struct Plan {
    uint32_t id{},nameField{},name{};bool nameHidden{};
    std::array<uint32_t,racers> fields{},presets{},drivers{};
};
bool Locate(Plan& plan) {
    plan={};uint32_t manager{},database{},row{},nameAt{},idAt{},presetAt{},driverAt{};uint8_t loaded{};Table presets,people;
    if(!Pointer(base+databaseGlobal,manager) || !Read(manager+0xa0,loaded) || !loaded || !Pointer(manager+0xc,database)) {reason="waiting_for_database";return false;}
    if(!Open(database,aiDriverTable,presets) || !Open(database,driverTable,people) || !Column(presets,"name",3,nameAt) || !Column(presets,"id",2,idAt) ||
       !Column(people,"ai_driver_id",2,presetAt) || !Column(people,"id",2,driverAt)) {reason="tables_not_recognised";return false;}
    unsigned found{};int state{};
    for(uint32_t i=0;i<4096 && (state=Row(presets,i,row))==1;++i) {
        uint32_t offset{};uintptr_t text{};
        if(!Read(row+nameAt,offset) || !PoolText(presets,offset,text)) {reason="preset_name_unreadable";return false;}
        const bool hidden=Text(text,preset.substr(1));
        if(!hidden && !Text(text,preset))continue;
        ++found;plan.nameField=row+nameAt;plan.name=offset;plan.nameHidden=hidden;
        if(!Read(row+idAt,plan.id)) {reason="preset_not_recognised";return false;}
    }
    if(state || found!=1) {reason="preset_not_recognised";return false;}
    for(uint32_t i=0;i<4096 && (state=Row(people,i,row))==1;++i) {
        uint32_t value{};if(!Read(row+presetAt,value)) {reason="drivers_not_recognised";return false;}
        if(i<firstRow || i>=firstRow+racers) {if(value==plan.id) {reason="preset_used_by_another_driver";return false;}continue;}
        const auto n=i-firstRow;plan.fields[n]=row+presetAt;plan.presets[n]=value;
        if(!Read(row+driverAt,plan.drivers[n])) {reason="drivers_not_recognised";return false;}
    }
    if(state || !plan.fields.back()) {reason="drivers_not_recognised";return false;}
    return true;
}
void Apply() {
    Plan plan;if(!Locate(plan))return;
    // The name goes last: until then the game still finds the first of these drivers,
    // which is what it has always done.
    unsigned done{},stores{};bool good=true;
    for(;done<racers && good;++done)if(plan.presets[done]!=plan.id) {good=Store(plan.fields[done],plan.id);++stores;}
    // "ev_1.0": the same text without its first letter.
    if(good && !plan.nameHidden) {good=Store(plan.nameField,plan.name+1);++stores;}
    if(!good) {
        for(unsigned i=0;i<done;++i)if(plan.presets[i]!=plan.id)Store(plan.fields[i],plan.presets[i]);
        failed=true;reason="write_failed";return;
    }
    if(stores) {
        const bool first=plan.presets[0]==plan.id;
        if(!applications) {stock=plan.presets;firstFrame=frames;claimed=first;}
        ++applications;
        if(write)write("opponent names applied frame=%llu preset=%u claimed_before=%u",static_cast<unsigned long long>(frames),plan.id,first);
    }
    presetId=plan.id;drivers=plan.drivers;nameField=plan.nameField;hiddenName=plan.nameHidden?plan.name:plan.name+1;reason="applied";
}
void Receipt(bool force=false) {
    if(output.empty())return;
    const auto key=std::string(reason)+' '+std::to_string(applications)+(failed?" failed":"");
    if(!force && key==signature)return;
    signature=key;
    const auto list=[](std::ostream& file,const std::array<uint32_t,racers>& values) {for(unsigned i=0;i<racers;++i)file<<(i?",":"")<<values[i];};
    std::ofstream file(output/L"opponent-names.json",std::ios::trunc);
    file<<std::boolalpha<<"{\"schema\":1,\"requested\":"<<requested<<",\"enabled\":"<<enabled<<",\"failed\":"<<failed<<",\"reason\":"<<std::quoted(reason)
        <<",\"applications\":"<<applications<<",\"firstFrame\":"<<firstFrame<<",\"presetClaimedBefore\":"<<claimed<<",\"presetId\":"<<presetId<<",\"driverIds\":[";
    list(file,drivers);file<<"],\"stockPresets\":[";list(file,stock);
    file<<"],\"nativeCodePatches\":0,\"archiveWrites\":0,\"saveWrites\":0}\n";
}
}
bool InstructionsMatch(uintptr_t image) {
    if(!image)return false;
    for(const auto& guard:guards) {
        std::vector<uint8_t> bytes(guard.length);
        if(!ReadMemory(reinterpret_cast<const void*>(image+guard.rva),bytes.data(),bytes.size()))return false;
        for(const auto at:guard.relocations) {
            uint32_t value{};std::memcpy(&value,bytes.data()+at,4);
            value-=static_cast<uint32_t>(image-0x400000);std::memcpy(bytes.data()+at,&value,4);
        }
        if(gameexe::Digest(bytes.data(),static_cast<ULONG>(bytes.size()))!=guard.hash)return false;
    }
    return true;
}
void Prepare(uintptr_t image,const std::filesystem::path& folder,void (*log)(const char*,...)) noexcept {
    try {
        if(requested || !std::filesystem::is_regular_file(folder/L"race-launch.request") || !std::filesystem::is_regular_file(folder/L"runtime-session.request"))return;
        requested=true;base=image;output=folder;write=log;
        wchar_t exe[32768]{};const auto length=GetModuleFileNameW(nullptr,exe,32768);
        if(!length || length>=32768 || gameexe::Validate(exe,true).empty())reason="executable_guard";
        else if(!InstructionsMatch(base))reason="instruction_guard";
        else {enabled=true;reason="waiting_for_database";}
        failed=!enabled;
        if(write)write("opponent names enabled=%u reason=%s",enabled,reason);
        Receipt(true);
    }catch(...) {enabled=false;failed=true;}
}
void Present() noexcept {
    if(!enabled || failed)return;
    try {
        ++frames;
        // Every frame until it is in place, because the cars are created soon after the
        // game has loaded its database; then only a look at whether it was loaded again.
        if(frames%checkEvery && (nameField || attempts>=eagerAttempts))return;
        uint32_t now{};if(nameField && Read(nameField,now) && now==hiddenName)return;
        nameField=0;Apply();
        if(!nameField && std::string_view(reason)!="waiting_for_database")++attempts;
        Receipt();
    }catch(...) {failed=true;reason="exception";}
}
#ifdef GRID2VR_OPPONENT_NAMES_TEST
void TestSetup(uintptr_t image) {
    base=image;requested=enabled=true;failed=claimed=false;output.clear();write=nullptr;reason="waiting_for_database";
    frames=firstFrame=0;applications=attempts=0;presetId=nameField=hiddenName=0;drivers=stock={};
}
const char* TestReason() {return reason;}
#endif
}
