#include "wheel_rotation.h"
#include "dlc_cockpit.h"
#include "game_executable.h"
#include "guarded_hooks.h"
#include "solo_race.h"
#include <array>
#include <fstream>
#include <iomanip>
#include <mutex>

namespace grid2vr::wheelrotation {
namespace {
struct Guard {uint32_t rva,length;const char* hash;std::vector<uint32_t> relocations;};
// The game's own readers of every field used here, and the two packet constructors.
const std::array<Guard,20> guards{{
    {0x5db1ff,17,"ad3f7f51c129dd69b6ce689e4c9efacee0235ff8099a3928517d6e34d91a5399",{0x2}},             // Driver manager
    {0x33230c,80,"9d07073525c2cd3ac496c2008fa5ba116bf8ff4056d4f3fc4321c671ebccce34",{}},                // Its drivers and their cars
    {0x332927,100,"6d73832d2ef2ece8eace75a50e9009e2fcdf83b51fcca2aae67119e7970fa94d",{0x44}},          // Steering into the clip; corrections
    {0x79918b,9,"c3ff74aa560fbc9aab4a7f00247dea3283a2b54904e886e71f95284911b8462a",{}},                 // Corrections on by default
    {0x2bc0f,151,"5a3941ca6523feea6640a197ba774a21628cf672e2c2030f0bfd39e4577192ea",{0x41,0x51,0x71}},      // Smoothing curve of a new driver
    {0x63834b,82,"6a748b33e784bd5b30e2fc7dcb49140efda15f7ba69f4b42cd18b51520347579",{}},                // Its use
    {0x6383d5,160,"ae4c3b5bfeee6914a516127050aea4c30e3bec0bf9625e55c60d634aa966afa8",{0x30,0x63}},     // Moves to the steering, never past it
    {0x18c599,60,"1d5bf5e02b519ca085ec52e743be2206cdd71f7b341782fb87a7d60e876ad0d3",{}},                // Driver -> animation
    {0x18c5e2,8,"44285d166ead89868a6e12e578d010b191f33fb011e47092497f53ab5ecb5c12",{}},
    {0x18c6ba,54,"753cdc2854ccfba2be2778111eb32f9ed139398eee852954a30898df094145f1",{0x18,0x20}},       // Steering -> clip time
    {0x8554b0,251,"8933dff75831835cf3f24d592fdc0d0d27286ee818a1fdef76060e9a49559775",{0x2d,0x45,0xa3,0xbf}}, // Clip player
    {0x7e57fc,78,"e31ef14ef09986c5a10c40d04ca0228cf7b5d238daee7d69fa4aab6ef9718880",{}},                // Steering clip of an animation
    {0x7e58b1,21,"dbcb40debe13449330ff17f37bbeb7c012dbedcf8e3886de4ec51e236f3b5b50",{0x7}},             // Its wheel channel, by name
    {0x7cd4f0,4,"4d8bbabf4078fb522f1b7e5fa9e993af5e9c941d53117c673ecfde3a5feca5c7",{}},
    {0x849cc0,16,"3ef164e305a218d63976d5f90237ddbf5e636a72209a29b4a33064817a7eb678",{}},
    {0x855270,66,"151a410cec6719f0a8236ab745359a5ea9176caade493c26c3d1151beeb7ca4f",{0x4,0x15,0x27,0x35}}, // Channel names
    {0x85df7c,151,"a7df2b55e46ad1250343d5b886f9d4c785f9c8cb48b7abd65d3e955ef6fb42c7",{0x78}},           // Rotation keys
    {0x854250,168,"31726504c81365534093a6e9b3081be801c7aa28ed095bb6d9a6fd086c835b09",{0x79}},           // Clamped key lookup
    {0x85cca6,6,"0f3f0e24f21527c5954a3a3dad025422cb113e71d62cfb169105b63a7141d279",{0x2}},              // Rotation packet type
    {0x863da6,6,"56dcf1e2a828152ca4bbc8c4774ceae8fbb4fd8ecc62ac0ea90b55e42139a9ce",{0x2}},              // Translation packet type
}};
constexpr uint32_t rotationPacket=0xd406e0,translationPacket=0xd40a88;
constexpr unsigned settleFrames=30,checkEvery=15;

uintptr_t base{};
std::filesystem::path output;
void (*write)(const char*,...){};
Request request;
bool requested{},enabled{},stopped{},failed{};
const char* reason="not_requested";
std::string signature;

template<class T> bool Read(uintptr_t at,T& value) {return ReadMemory(reinterpret_cast<const void*>(at),&value,sizeof(value));}
bool Pointer(uintptr_t at,uint32_t& value) {return Read(at,value) && value>=0x10000 && value<=UINT32_MAX-0x10000 && value%4==0;}
bool Word(uintptr_t at,uintptr_t expected) {uint32_t value{};return Read(at,value) && value==expected;}
bool Writable(uintptr_t at,size_t bytes) {
    if(!at || !bytes || bytes>UINTPTR_MAX-at)return false;
    for(const auto end=at+bytes;at<end;) {
        MEMORY_BASIC_INFORMATION info{};
        if(!VirtualQuery(reinterpret_cast<void*>(at),&info,sizeof(info)) || info.State!=MEM_COMMIT || info.Type!=MEM_PRIVATE || info.Protect!=PAGE_READWRITE)return false;
        const auto next=reinterpret_cast<uintptr_t>(info.BaseAddress)+info.RegionSize;if(next<=at)return false;at=next;
    }
    return true;
}
bool Store(uintptr_t at,const void* value,size_t bytes) {
    SIZE_T written{};return Writable(at,bytes) && WriteProcessMemory(GetCurrentProcess(),reinterpret_cast<void*>(at),value,bytes,&written) && written==bytes;
}
// The player's driver, its Steering clip player and the wheel's rotation keys.
// Resolved from the game's roots every time; addresses are compared, never kept.
struct Graph {
    uint32_t parent{},car{},manager{},driver{},animation{},player{},record{},times{},values{},keys{};
    bool operator==(const Graph&) const=default;
};
bool NameIs(uint32_t handle,std::string_view wanted) {
    uint32_t table{},entries{},text{};std::array<char,24> name{};
    if(handle>=0x100000 || wanted.size()>=name.size() || !Pointer(base+0xe6d8a8,table) || !Pointer(table+4,entries) ||
       !Read(uintptr_t(entries)+handle*12u,text) || text<0x10000 || !ReadMemory(reinterpret_cast<const void*>(uintptr_t(text)),name.data(),wanted.size()+1))return false;
    return std::string_view(name.data(),wanted.size())==wanted && !name[wanted.size()];
}
bool Resolve(Graph& graph) {
    graph={};uint32_t cars{},carsEnd{},drivers{},driversEnd{};
    if(!Pointer(base+0xd96808,graph.parent) || !Word(graph.parent,base+0xd1266c) || !Pointer(graph.parent+0xa8,cars) || !Pointer(graph.parent+0xac,carsEnd) ||
       carsEnd<=cars || (carsEnd-cars)%4 || (carsEnd-cars)/4>32 || !Pointer(base+0xe30a18,graph.manager) ||
       !Pointer(graph.manager+0x104,drivers) || !Pointer(graph.manager+0x108,driversEnd) || driversEnd<=drivers || (driversEnd-drivers)%4 || (driversEnd-drivers)/4>32)return false;
    unsigned found{};
    for(auto at=drivers;at<driversEnd;at+=4) {
        uint32_t driver{},index{},car{},role{};
        if(!Read(at,driver) || !driver)continue;
        if(!Read(driver+0x2c,index) || index>=(carsEnd-cars)/4 || !Pointer(cars+index*4,car) || !Word(car,base+0xcdfeb4) || !Read(car+0xb0,role))continue;
        if(!role) {graph.driver=driver;graph.car=car;++found;}
    }
    uint32_t body{},holder{},list{},clips{},count{},index{},clip{},packets{},packet{},data{},records{};uint8_t steers{};
    if(found!=1 || !Pointer(graph.driver+0x28,graph.animation) || !Pointer(graph.driver+0xe0,body) || !Word(body+0x12e8,graph.animation) ||
       !Read(graph.animation+0x31,steers) || !steers || !Pointer(graph.animation+0x210,graph.player) ||
       !Pointer(graph.animation+0x1c,holder) || !Pointer(holder+4,list) || !Read(list+0x2c,count) || !count || count>256 || !Pointer(list+0x28,clips) ||
       !Read(graph.animation+0x280,index) || index>=count || !Pointer(clips+index*4,clip) ||
       !Read(clip+0x2c,count) || !count || count>8 || !Pointer(clip+0x28,packets))return false;
    found=0;
    for(unsigned i=0;i<count;++i) {
        uint32_t next{};if(!Pointer(packets+i*4,next))return false;
        if(Word(next,base+rotationPacket)) {packet=next;++found;}
        else if(!Word(next,base+translationPacket))return false;
    }
    if(found!=1 || !Pointer(packet+0x28,data) || !Read(data,count) || !count || count>32 || !Pointer(data+4,records))return false;
    found=0;
    for(unsigned i=0;i<count;++i) {
        uint32_t handle{};if(!Read(records+i*20,handle))return false;
        if(NameIs(handle,"steering_wheel")) {graph.record=records+i*20;++found;}
    }
    return found==1 && Read(graph.record+8,graph.keys) && graph.keys>=3 && graph.keys<=512 && Pointer(graph.record+0xc,graph.times) && Pointer(graph.record+0x10,graph.values);
}
bool Offline(uintptr_t image) {return NormalLocalRaceReady(image) || NormalSoloRaceReady(image) || NativeMenuLocalRaceReady(image);}
bool (*offline)(uintptr_t)=Offline;
// The selected camera hides the driver (its DisableDriver), so no hands can be left behind.
bool DriverHidden() {
    uint32_t root{},state{},owner{},manager{},selected{};uint8_t hidden{};
    return Pointer(base+0xdef810,root) && Pointer(root+0x10,state) && Pointer(state+0x14fc,owner) && Pointer(owner+0x33c,manager) &&
        Pointer(manager+0x748,selected) && Word(selected,base+dlccockpit::mountedTableRva) && Read(selected+dlccockpit::flagOffsets[2],hidden) && hidden==1;
}
// What was found and written per key array and clip player. The game may keep a loaded
// clip for the next race, so our own keys must be recognised there.
struct Keys {uint32_t at{};std::vector<float> times;std::vector<Half4> stock,ours;double end{};};
struct Player {uint32_t at{};Window stock,ours;};
std::vector<Keys> knownKeys;
std::vector<Player> knownPlayers;
Graph seen,applied;
uint32_t offlineParent{},offlineCar{};
unsigned stable{};
bool haveApplied{},appliedFull{},hidden{};
bool noDriver{}; // Practice and Race started from the launcher: the game loads no driver figure at all.
uint64_t frames{},keyWrites{},windowWrites{},correctionWrites{},smoothingWrites{},refusals{};
double end{};

bool ReadKeys(const Graph& graph,std::vector<float>& times,std::vector<Half4>& values) {
    times.resize(graph.keys);values.resize(graph.keys);
    return ReadMemory(reinterpret_cast<const void*>(uintptr_t(graph.times)),times.data(),times.size()*4) &&
        ReadMemory(reinterpret_cast<const void*>(uintptr_t(graph.values)),values.data(),values.size()*8);
}
Keys* StockKeys(const Graph& graph) {
    std::vector<float> times;std::vector<Half4> values;if(!ReadKeys(graph,times,values)) {reason="keys_unreadable";return nullptr;}
    const auto known=std::find_if(knownKeys.begin(),knownKeys.end(),[&](const Keys& item){return item.at==graph.values;});
    if(known!=knownKeys.end() && known->times==times && (values==known->stock || values==known->ours))return &*known;
    const double angle=StockEnd(times,values);
    if(angle==0) {reason="wheel_keys_not_recognised";return nullptr;}
    if(known!=knownKeys.end())knownKeys.erase(known);
    if(knownKeys.size()>=32)knownKeys.erase(knownKeys.begin());
    knownKeys.push_back({graph.values,std::move(times),std::move(values),{},angle});return &knownKeys.back();
}
Player* StockPlayer(const Graph& graph,float clipEnd) {
    Window now;if(!Read(graph.player+0x34,now)) {reason="clip_player_unreadable";return nullptr;}
    const auto known=std::find_if(knownPlayers.begin(),knownPlayers.end(),[&](const Player& item){return item.at==graph.player;});
    if(known!=knownPlayers.end() && (now==known->stock || now==known->ours))return &*known;
    if(!StockWindow(now,clipEnd)) {reason="clip_window_not_recognised";return nullptr;}
    if(known!=knownPlayers.end())knownPlayers.erase(known);
    if(knownPlayers.size()>=32)knownPlayers.erase(knownPlayers.begin());
    knownPlayers.push_back({graph.player,now,now});return &knownPlayers.back();
}
bool Apply(const Graph& graph,bool full) {
    auto* keys=StockKeys(graph);if(!keys) {++refusals;return false;}
    auto* player=StockPlayer(graph,keys->times.back());if(!player) {++refusals;return false;}
    end=keys->end;
    auto wanted=LinearKeys(keys->times,full?std::copysign(request.degrees*.5,keys->end):keys->end);
    const auto window=full?player->stock:Stretch(player->stock,keys->end,request.degrees);
    Graph current;
    if(!Resolve(current) || current!=graph) {reason="graph_changed";return false;}
    std::vector<float> times;std::vector<Half4> values;if(!ReadKeys(graph,times,values))return false;
    if(values!=wanted) {
        if(!Store(graph.values,wanted.data(),wanted.size()*8)) {reason="keys_write_failed";failed=true;return false;}
        ++keyWrites;
    }
    keys->ours=std::move(wanted);
    Window now;if(!Read(graph.player+0x34,now))return false;
    if(now!=window) {
        if(!Store(graph.player+0x34,&window,sizeof(window))) {reason="clip_window_write_failed";failed=true;return false;}
        ++windowWrites;
    }
    player->ours=window;
    // The game's own twitches on top of the player's steering would break the match.
    std::array<uint8_t,2> corrections{};const std::array<uint8_t,2> off{};
    if(Read(graph.manager+0x833c,corrections) && corrections!=off && corrections[0]<=1 && corrections[1]<=1) {
        if(!Store(graph.manager+0x833c,off.data(),2)) {reason="corrections_write_failed";failed=true;return false;}
        ++correctionWrites;
    }
    // The game lets the driver's hands trail the steering by about 0.11 s, which a wheel
    // in the player's own hands makes obvious. This speed curve reaches it every frame.
    std::array<float,3> speeds{};const std::array<float,3> stockSpeeds{.9f,2.f,5.f},direct{1000.f,1000.f,1000.f};
    if(Read(graph.driver+0x4e6c,speeds) && speeds==stockSpeeds) {
        if(!Store(graph.driver+0x4e6c,direct.data(),sizeof(direct))) {reason="smoothing_write_failed";failed=true;return false;}
        ++smoothingWrites;
    }
    applied=graph;haveApplied=true;appliedFull=full;reason=full?"turns_all_the_way":"turns_with_the_hands";return true;
}
void Receipt(bool force=false) {
    if(output.empty())return;
    float time{},duration{},input{};uint32_t vehicle{};
    const bool live=enabled && haveApplied && Read(applied.player+0x28,time) && Read(applied.player+0x2c,duration) && duration>0;
    std::ostringstream key;key<<reason<<' '<<keyWrites<<' '<<windowWrites<<' '<<correctionWrites<<' '<<smoothingWrites<<' '<<refusals<<' '<<hidden<<' '<<failed<<stopped;
    if(!force && key.str()==signature && frames%120)return;
    signature=key.str();
    std::ofstream file(output/L"wheel-rotation.json",std::ios::trunc);
    file<<std::boolalpha<<"{\"schema\":1,\"requested\":"<<requested<<",\"enabled\":"<<enabled<<",\"failed\":"<<failed<<",\"stopped\":"<<stopped<<",\"reason\":"<<std::quoted(reason)
        <<",\"degrees\":"<<request.degrees<<",\"driverHidden\":"<<hidden<<",\"driverLoaded\":"<<!noDriver<<",\"stockEndDegrees\":"<<end
        <<",\"applied\":"<<(haveApplied?std::quoted(appliedFull?"full":"follow"):std::quoted("none"))<<",\"keyWrites\":"<<keyWrites<<",\"windowWrites\":"<<windowWrites
        <<",\"correctionWrites\":"<<correctionWrites<<",\"smoothingWrites\":"<<smoothingWrites<<",\"refusals\":"<<refusals<<",\"steering\":";
    if(live)file<<2*time/duration-1;else file<<"null";
    file<<",\"carSteering\":";
    if(live && Pointer(applied.car+0x30,vehicle) && Read(vehicle+0x12ec,input))file<<-input;else file<<"null";
    file<<",\"nativeCodePatches\":0,\"archiveWrites\":0,\"saveWrites\":0,\"headsetValidated\":false}\n";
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
        if(requested || !std::filesystem::is_regular_file(folder/L"wheel-rotation.request") || !std::filesystem::is_regular_file(folder/L"runtime-session.request"))return;
        requested=true;base=image;output=folder;write=log;
        noDriver=!std::filesystem::exists(folder/L"normal-launch.request");
        std::array<char,65> text{};std::ifstream input(folder/L"wheel-rotation.request",std::ios::binary);input.read(text.data(),text.size());
        wchar_t exe[32768]{};const auto length=GetModuleFileNameW(nullptr,exe,32768);
        if(!ParseRequest(std::string_view(text.data(),static_cast<size_t>(input.gcount())),request))reason="invalid_request";
        else if(!length || length>=32768 || gameexe::Validate(exe,true).empty())reason="executable_guard";
        else if(!InstructionsMatch(base))reason="instruction_guard";
        else {enabled=true;reason="waiting_for_local_race";}
        failed=!enabled;
        if(write)write("wheel rotation enabled=%u reason=%s degrees=%d",enabled,reason,request.degrees);
        Receipt(true);
    }catch(...) {enabled=false;failed=true;}
}
void Present() noexcept {
    if(!enabled || stopped || failed)return;
    try {
        ++frames;
        const bool view=noDriver || DriverHidden(),changed=view!=hidden;hidden=view;
        if(!changed && frames%checkEvery && stable>=settleFrames)return Receipt();
        Graph graph;
        if(!Resolve(graph)) {stable=0;seen={};reason="waiting_for_local_race";return Receipt();}
        stable=graph==seen?stable+1:0;seen=graph;
        if(offline(base)) {offlineParent=graph.parent;offlineCar=graph.car;}
        // A replay of that same race may restore the hands; no other session is touched.
        else if(!offlineParent || graph.parent!=offlineParent || graph.car!=offlineCar) {reason="waiting_for_local_race";return Receipt();}
        if(stable<settleFrames)return Receipt();
        Apply(graph,hidden);
        Receipt();
    }catch(...) {failed=true;reason="exception";}
}
void Stop() noexcept {
    if(!requested || stopped)return;
    // The keys and the clip player belong to the game, which is closing.
    try {stopped=true;enabled=false;haveApplied=false;Receipt(true);}catch(...){ }
}
#ifdef GRID2VR_WHEEL_ROTATION_TEST
void TestSetup(uintptr_t image,Request value,bool (*ready)(uintptr_t),bool direct) {
    base=image;request=value;noDriver=direct;offline=ready;requested=enabled=true;stopped=failed=false;output.clear();reason="waiting_for_local_race";
    knownKeys.clear();knownPlayers.clear();seen=applied={};offlineParent=offlineCar=0;stable=0;haveApplied=hidden=false;frames=0;
}
const char* TestReason() {return reason;}
#endif
}
