#include "wheel_rotation.h"
#include <windows.h>
#include <array>
#include <cstdio>
#include <cstring>
#include <fstream>

using namespace grid2vr::wheelrotation;
#define CHECK(value) do {if(!(value)){printf("Failed line %d: %s\n",__LINE__,#value);return 1;}} while(false)
namespace {
uint8_t* image{};
uintptr_t base{};
bool local=true;
bool Local(uintptr_t) {return local;}
template<class T> void Put(uintptr_t at,T value) {std::memcpy(reinterpret_cast<void*>(at),&value,sizeof(value));}
template<class T> T Get(uintptr_t at) {T value;std::memcpy(&value,reinterpret_cast<void*>(at),sizeof(value));return value;}
double Angle(const Half4& key) {return 2*std::atan2(double(FromHalf(key.z)),double(FromHalf(key.w)))*180/pi;}
// The rotation the game shows for a steering value: its clip player's time formula, a clamped key search and a blend.
double Shown(std::span<const float> times,std::span<const Half4> keys,Window window,double steering) {
    const double at=std::clamp((steering+1)*.5*window.length+window.start,double(times.front()),double(times.back()));
    size_t i=0;while(i+2<times.size() && times[i+1]<at)++i;
    const double f=(at-times[i])/(times[i+1]-times[i]);
    const double z=FromHalf(keys[i].z)*(1-f)+FromHalf(keys[i+1].z)*f,w=FromHalf(keys[i].w)*(1-f)+FromHalf(keys[i+1].w)*f;
    return 2*std::atan2(z,w)*180/pi;
}
double Wrapped(double value) {while(value>180)value-=360;while(value<=-180)value+=360;return value;}
}
int wmain(int argc,wchar_t** argv) {
    Request request;
    CHECK(ParseRequest("grid2vr-wheel-rotation-v1 900\n",request) && request.degrees==900);
    CHECK(ParseRequest("grid2vr-wheel-rotation-v1 180",request) && ParseRequest("grid2vr-wheel-rotation-v1 2520",request));
    for(const auto bad:{"","grid2vr-wheel-rotation-v1","grid2vr-wheel-rotation-v1 179","grid2vr-wheel-rotation-v1 2521","grid2vr-wheel-rotation-v1 +900","grid2vr-wheel-rotation-v1 900 1","grid2vr-wheel-rotation-v2 900","grid2vr-wheel-rotation-v1 90"}) {
        const auto before=request.degrees;CHECK(!ParseRequest(bad,request) && request.degrees==before);
    }
    for(unsigned value=0;value<0x7c00;++value) {CHECK(ToHalf(FromHalf(uint16_t(value)))==value);CHECK(ToHalf(FromHalf(uint16_t(value|0x8000)))==(value|0x8000));}
    CHECK(ToHalf(1.f)==0x3c00 && ToHalf(-1.f)==0xbc00 && ToHalf(.99999f)==0x3c00 && ToHalf(.70710678f)==0x39a8);

    // The stock shape: 121 keys over four seconds, 90 degrees each way, slightly uneven.
    std::vector<float> times(121);std::vector<Half4> stock(121);
    for(unsigned i=0;i<121;++i) {
        times[i]=i/30.f;const double x=i/60.-1,half=(90*(.9*x+.1*x*x*x))*pi/360;
        stock[i]={0,0,ToHalf(float(std::sin(half))),ToHalf(float(std::cos(half)))};
    }
    CHECK(std::abs(StockEnd(times,stock)-90)<.1);
    auto mirrored=stock;for(auto& key:mirrored)key.z^=0x8000;CHECK(std::abs(StockEnd(times,mirrored)+90)<.1);
    auto bad=stock;bad[10].x=ToHalf(.1f);CHECK(StockEnd(times,bad)==0);bad=stock;bad[60]=stock[80];CHECK(StockEnd(times,bad)==0);
    bad=stock;for(auto& key:bad)key={0,0,0,0x3c00};CHECK(StockEnd(times,bad)==0);
    auto order=times;order[5]=order[4];CHECK(StockEnd(order,stock)==0);
    CHECK(StockEnd(std::span(times).first(120),std::span<const Half4>(stock).first(120))==0);
    const Window window{4,0};
    for(int degrees:{180,270,540,900,1080,2520}) {
        // Without the driver the wheel turns all the way, with the player's.
        const auto full=LinearKeys(times,degrees*.5);
        for(double x=-1;x<=1;x+=.01)CHECK(std::abs(Wrapped(Shown(times,full,window,x)-x*degrees*.5))<.6);
        // With the hands it turns one to one as far as they go, then holds.
        const auto even=LinearKeys(times,90);const auto stretched=Stretch(window,90,degrees);
        for(double x=-1;x<=1;x+=.01)CHECK(std::abs(Shown(times,even,stretched,x)-std::clamp(x*degrees*.5,-90.,90.))<.3);
    }
    CHECK(LinearKeys(times,-90)[0].z==ToHalf(std::sqrt(.5f)));
    CHECK(!StockWindow({4,-10},4) && !StockWindow({8,0},4) && StockWindow({4,0},4));

    CHECK(argc==2);
    std::ifstream input(argv[1],std::ios::binary);CHECK(input);
    constexpr size_t size=0xe80000;
    image=static_cast<uint8_t*>(VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_EXECUTE_READWRITE));CHECK(image);base=reinterpret_cast<uintptr_t>(image);
    struct Fixture {uint32_t rva;std::vector<uint8_t> bytes;};std::vector<Fixture> fixtures;
    while(input.peek()!=std::char_traits<char>::eof()) {
        std::array<uint32_t,3> row{};CHECK(input.read(reinterpret_cast<char*>(row.data()),sizeof(row)));CHECK(row[1]<=256 && row[2]<=16);
        std::vector<uint8_t> bytes(row[1]);std::vector<uint32_t> relocations(row[2]);
        CHECK(input.read(reinterpret_cast<char*>(bytes.data()),bytes.size()));if(row[2])CHECK(input.read(reinterpret_cast<char*>(relocations.data()),row[2]*4));
        for(auto at:relocations) {uint32_t value{};std::memcpy(&value,bytes.data()+at,4);value+=static_cast<uint32_t>(base-0x400000);std::memcpy(bytes.data()+at,&value,4);}
        std::memcpy(image+row[0],bytes.data(),bytes.size());fixtures.push_back({row[0],std::move(bytes)});
    }
    CHECK(fixtures.size()==20 && InstructionsMatch(base) && !InstructionsMatch(0));
    for(const auto& item:fixtures)for(size_t at=0;at<item.bytes.size();++at) {image[item.rva+at]^=1;CHECK(!InstructionsMatch(base));image[item.rva+at]^=1;}

    // A loaded race: two cars that share one Steering clip, the second one the player's.
    auto* heap=static_cast<uint8_t*>(VirtualAlloc(nullptr,0x40000,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));CHECK(heap);
    const auto h=reinterpret_cast<uintptr_t>(heap);const auto p=[&](uintptr_t at){return static_cast<uint32_t>(at);};
    const auto parent=h+0x100,cars=h+0x300,manager=h+0x400,drivers=h+0x8c00,list=h+0x8d00,clips=h+0x8d80,clip=h+0x8e00,packets=h+0x8e80,rotation=h+0x8f00,
        translation=h+0x8f40,data=h+0x8f80,records=h+0x9000,timeData=h+0x9100,valueData=h+0x9400,table=h+0x9900,entries=h+0x9940,names=h+0x9a00,holder=h+0x9b00;
    Put(base+0xd96808,p(parent));Put(parent,p(base+0xd1266c));Put(parent+0xa8,p(cars));Put(parent+0xac,p(cars+8));
    Put(base+0xe30a18,p(manager));Put(manager+0x104,p(drivers));Put(manager+0x108,p(drivers+8));Put(manager+0x833c,uint16_t(0x101));
    std::array<uintptr_t,2> players{};
    for(unsigned i=0;i<2;++i) {
        const auto car=h+0xa000+i*0x200,driver=h+0x20000+i*0x6000,animation=h+0xc000+i*0x400,body=h+0xd000+i*0x1400,player=h+0x12000+i*0x100;players[i]=player;
        Put(cars+i*4,p(car));Put(car,p(base+0xcdfeb4));Put(car+0xb0,i?0u:1u);
        Put(drivers+i*4,p(driver));Put(driver+0x2c,i);Put(driver+0x28,p(animation));Put(driver+0xe0,p(body));Put(body+0x12e8,p(animation));
        Put(animation+0x31,uint8_t(1));Put(animation+0x210,p(player));Put(animation+0x1c,p(holder));Put(animation+0x280,1u);
        const std::array<float,4> speeds{0,.9f,2.f,5.f};Put(driver+0x4e68,speeds);Put(player+0x28,2.f);Put(player+0x2c,4.f);Put(player+0x34,4.f);Put(player+0x38,0.f);
    }
    Put(holder+4,p(list));Put(list+0x2c,2u);Put(list+0x28,p(clips));Put(clips+4,p(clip));Put(clip+0x2c,2u);Put(clip+0x28,p(packets));
    Put(packets,p(translation));Put(packets+4,p(rotation));Put(translation,p(base+0xd40a88));Put(rotation,p(base+0xd406e0));Put(rotation+0x28,p(data));
    Put(data,3u);Put(data+4,p(records));Put(base+0xe6d8a8,p(table));Put(table+4,p(entries));
    const char* channel[]{"D_Rhand_Dummy","steering_wheel","steering_wheel_extra"};
    for(unsigned i=0;i<3;++i) {
        std::strcpy(reinterpret_cast<char*>(names+i*32),channel[i]);Put(entries+(i+2)*12,p(names+i*32));
        Put(records+i*20,i+2);Put(records+i*20+8,121u);Put(records+i*20+0xc,p(timeData));Put(records+i*20+0x10,p(valueData));
    }
    std::memcpy(reinterpret_cast<void*>(timeData),times.data(),times.size()*4);
    const auto reset=[&] {std::memcpy(reinterpret_cast<void*>(valueData),stock.data(),stock.size()*8);for(auto player:players) {Put(player+0x34,4.f);Put(player+0x38,0.f);}};reset();
    const auto keys=[&] {std::vector<Half4> value(121);std::memcpy(value.data(),reinterpret_cast<void*>(valueData),value.size()*8);return value;};
    const auto shown=[&](double x) {return Shown(times,keys(),{Get<float>(players[1]+0x34),Get<float>(players[1]+0x38)},x);};
    // The selected view and its DisableDriver flag.
    const auto root=h+0x14000,state=h+0x14100,owner=h+0x15800,views=h+0x15c00,view=h+0x17000;
    Put(base+0xdef810,p(root));Put(root+0x10,p(state));Put(state+0x14fc,p(owner));Put(owner+0x33c,p(views));Put(views+0x748,p(view));Put(view,p(base+0xd09ef0));
    const auto run=[&](unsigned frames) {for(unsigned i=0;i<frames;++i)Present();};

    TestSetup(base,{900},Local);local=false;run(100);CHECK(keys()==stock && Get<uint16_t>(manager+0x833c)==0x101 && std::string(TestReason())=="waiting_for_local_race");
    local=true;TestSetup(base,{900},Local);run(20);CHECK(keys()==stock);run(30); // Settles first.
    CHECK(keys()!=stock && Get<uint16_t>(manager+0x833c)==0 && std::string(TestReason())=="turns_with_the_hands");
    CHECK((Get<std::array<float,4>>(h+0x26000+0x4e68)==std::array<float,4>{0,1000,1000,1000}) && Get<float>(h+0x20000+0x4e6c)==.9f); // No trailing, for the player only.
    CHECK(std::abs(shown(.1)-45)<.3 && std::abs(shown(-.2)+90)<.3 && std::abs(shown(1)-90)<.3 && std::abs(shown(0))<.1);
    CHECK(Get<float>(players[0]+0x34)==4.f && Get<float>(players[0]+0x38)==0.f); // The other car keeps its own.
    // The view hides the driver: all the way, at once; and back for a view that shows it.
    Put(view+0x2267,uint8_t(1));Present();CHECK(std::string(TestReason())=="turns_all_the_way" && std::abs(shown(.3)-135)<.5 && std::abs(Wrapped(shown(1)-450))<.5);
    CHECK(Get<float>(players[1]+0x34)==4.f && Get<float>(players[1]+0x38)==0.f);
    Put(view+0x2267,uint8_t(0));Present();CHECK(std::abs(shown(1)-90)<.3);
    // Started straight on the track there is no driver figure: all the way in every view.
    reset();TestSetup(base,{900},Local,true);run(50);CHECK(std::string(TestReason())=="turns_all_the_way" && std::abs(shown(.3)-135)<.5 && std::abs(Wrapped(shown(1)-450))<.5);
    reset();TestSetup(base,{900},Local);run(50);CHECK(std::abs(shown(1)-90)<.3);
    // The game restarts the clip, then reloads the keys: both are applied again.
    Put(players[1]+0x34,4.f);Put(players[1]+0x38,0.f);run(20);CHECK(std::abs(shown(.1)-45)<.3);
    reset();run(20);CHECK(std::abs(shown(.1)-45)<.3);
    // The next race reuses the loaded clip, with our keys in it, on a new player.
    Put(view+0x2267,uint8_t(1));Present();
    const auto moved=h+0x13000;Put(h+0xc400+0x210,p(moved));Put(moved+0x28,2.f);Put(moved+0x2c,4.f);Put(moved+0x34,4.f);Put(moved+0x38,0.f);players[1]=moved;Put(view+0x2267,uint8_t(0));
    run(60);CHECK(std::abs(shown(.1)-45)<.3 && std::abs(shown(1)-90)<.3);
    // A replay of the same race keeps working; another car's race does not begin without the offline check.
    local=false;Put(view+0x2267,uint8_t(1));run(2);CHECK(std::abs(shown(.3)-135)<.5);
    const auto before=keys();Put(parent+0xa8,p(cars+0x40));Put(parent+0xac,p(cars+0x48));Put(cars+0x40,p(h+0xa000));Put(cars+0x44,p(h+0x18000));
    Put(h+0x18000,p(base+0xcdfeb4));Put(h+0x18000+0xb0,0u);Put(view+0x2267,uint8_t(0));run(60);CHECK(keys()==before);
    Put(parent+0xa8,p(cars));Put(parent+0xac,p(cars+8));local=true;
    // Anything unfamiliar is left alone.
    for(const auto& [at,value]:std::initializer_list<std::pair<uintptr_t,uint32_t>>{{records+20,99},{packets,p(rotation)},{h+0xc400+0x280,2},{h+0xe400+0x12e8,0},{h+0xa000+0xb0,0},{base+0xd96808,0}}) {
        reset();TestSetup(base,{900},Local);const auto old=Get<uint32_t>(at);Put(at,value);run(60);CHECK(keys()==stock);Put(at,old);
    }
    reset();auto strange=stock;strange[100].y=ToHalf(.2f);std::memcpy(reinterpret_cast<void*>(valueData),strange.data(),strange.size()*8);
    TestSetup(base,{900},Local);run(60);CHECK(keys()==strange && std::string(TestReason())=="wheel_keys_not_recognised");
    reset();Put(players[1]+0x34,9.f);TestSetup(base,{900},Local);run(60);CHECK(keys()==stock && std::string(TestReason())=="clip_window_not_recognised");
    DWORD protection{};reset();TestSetup(base,{900},Local);CHECK(VirtualProtect(heap,0x40000,PAGE_READONLY,&protection));run(60);
    CHECK(VirtualProtect(heap,0x40000,PAGE_READWRITE,&protection));CHECK(keys()==stock && std::string(TestReason())=="keys_write_failed");
    Stop();VirtualFree(heap,0,MEM_RELEASE);VirtualFree(image,0,MEM_RELEASE);
    puts("Cockpit wheel: guards, all rotations with and without the driver, view changes, reloads, replays, shared clips and refusals pass.");
    return 0;
}
