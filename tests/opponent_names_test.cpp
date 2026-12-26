// GRID 2's own function that hands out the drivers runs here on a small database, first
// as shipped (every car gets the same driver) and then with the fix.
#include "opponent_names.h"
#include <windows.h>
#include <array>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <set>
#include <string>
#include <vector>

using namespace grid2vr;
#define CHECK(value) do {if(!(value)){printf("Failed line %d: %s (%s)\n",__LINE__,#value,opponentnames::TestReason());return 1;}} while(false)
namespace {
uint8_t* image{};
uint32_t base{};
template<class T> T& At(uint32_t address) {return *reinterpret_cast<T*>(uintptr_t(address));}
uint32_t Address(const void* value) {return static_cast<uint32_t>(reinterpret_cast<uintptr_t>(value));}
void Jump(uint32_t rva,const void* function) {image[rva]=0xe9;At<uint32_t>(base+rva+1)=Address(function)-(base+rva+5);}
void Name(uint32_t va,const char* text) {strcpy_s(reinterpret_cast<char*>(image+(va-0x400000)),40,text);}

struct Field {const char* name;uint32_t type;};
// The game's heap: private memory that can be written, as the fix demands.
struct Heap {
    uint8_t* memory{};uint32_t used{};
    static constexpr uint32_t size=0x40000;
    void Reset() {if(memory)VirtualFree(memory,0,MEM_RELEASE);memory=static_cast<uint8_t*>(VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));used=64;}
    uint32_t Take(uint32_t bytes) {const auto at=Address(memory)+used;used+=(bytes+15)&~15u;if(used>size)abort();return at;}
} heap;
uint32_t manager{},database{},pool{},poolText[2]{},poolUsed[2]{};
constexpr uint32_t firstPool=256;
uint32_t Pooled(const char* text,bool second=false) {
    const uint32_t at=poolUsed[second],length=static_cast<uint32_t>(strlen(text)+1);
    if(!second && at+length>firstPool)abort();
    std::memcpy(reinterpret_cast<void*>(uintptr_t(poolText[second]+at)),text,length);poolUsed[second]+=length;return second?firstPool+at:at;
}
uint32_t MakeTable(uint32_t tag,const std::vector<Field>& fields,std::vector<uint32_t> blocks) {
    const auto table=heap.Take(0x40);const uint32_t stride=static_cast<uint32_t>(fields.size()+1)*4,columns=heap.Take(static_cast<uint32_t>(fields.size())*0x44);
    At<uint32_t>(table)=base+0xd145b8;At<uint32_t>(table+0x28)=static_cast<uint32_t>(fields.size());At<uint32_t>(table+0x2c)=columns;
    At<uint32_t>(table+0x30)=stride;At<uint32_t>(table+0x38)=pool;At<uint32_t>(table+0x3c)=tag;
    for(uint32_t i=0;i<fields.size();++i) {
        strcpy_s(reinterpret_cast<char*>(uintptr_t(columns+i*0x44)),32,fields[i].name);At<uint32_t>(columns+i*0x44+0x20)=fields[i].type;At<uint32_t>(columns+i*0x44+0x3c)=i*4;
    }
    uint32_t link=table+0x34;
    for(const auto rows:blocks) {
        const auto block=heap.Take(0x18),data=heap.Take(rows*stride);At<uint32_t>(link)=block;At<uint32_t>(block)=data;At<uint32_t>(block+0x14)=rows;
        for(uint32_t i=0;i<rows;++i)At<uint32_t>(data+i*stride)=0x2a2d|tag<<16;
        link=block+0x10;
    }
    return table;
}
// The game's own row and text readers, from the fixture.
uint32_t Row(uint32_t table,uint32_t index) {return reinterpret_cast<uint32_t(__fastcall*)(uint32_t,void*,uint32_t)>(image+0xa5f70)(table,nullptr,index);}
const char* PoolText(uint32_t offset) {return reinterpret_cast<const char*(__fastcall*)(uint32_t,void*,uint32_t)>(image+0x121860)(pool,nullptr,offset);}
uint32_t FieldOf(uint32_t table,uint32_t row,const char* name) {
    const auto index=reinterpret_cast<uint32_t(__fastcall*)(uint32_t,void*,const char*)>(image+0x376b90)(table,nullptr,name);
    const auto column=reinterpret_cast<uint32_t(__fastcall*)(uint32_t,void*,uint32_t)>(image+0x1c82a0)(table,nullptr,index);
    return row+At<uint32_t>(column+0x3c);
}
constexpr uint32_t presetRows=6,people=12;
// Rows 1-8 race; the preset is row 1 of its table, as in the shipped database.
void Database(bool secondPool=false,bool extraPreset=false) {
    heap.Reset();pool=heap.Take(0x200);poolText[0]=heap.Take(firstPool);poolText[1]=heap.Take(256);poolUsed[0]=poolUsed[1]=0;
    At<uint32_t>(pool+0x28)=poolText[0];At<uint32_t>(pool+0x2c)=firstPool;
    const auto list=heap.Take(8),more=heap.Take(0x20);At<uint32_t>(pool+4)=list;At<uint32_t>(pool+8)=list+4;At<uint32_t>(list)=more;
    At<uint32_t>(more+0x14)=poolText[1];At<uint32_t>(more+0x18)=256;
    database=heap.Take(0x70);const auto tables=heap.Take(90*4);At<uint32_t>(database+0x5c)=90;At<uint32_t>(database+0x60)=tables;
    const auto presets=MakeTable(8,{{"Aggression",4},{"id",2},{"name",3}},{presetRows});
    const auto drivers=MakeTable(89,{{"ai_difficulty",2},{"ai_driver_id",2},{"ai_driver0_id",2},{"id",2}},{5,people-5});
    At<uint32_t>(tables+8*4)=presets;At<uint32_t>(tables+89*4)=drivers;
    const std::array<const char*,presetRows> names{"Average2_1","dev_1.0","dev_0.0","Page_1_1","Carter_1_1",extraPreset?"dev_1.0":"Clark_1_1"};const std::array<uint32_t,presetRows> ids{107,14,122,143,145,147};
    for(uint32_t i=0;i<presetRows;++i) {const auto row=Row(presets,i);At<uint32_t>(FieldOf(presets,row,"id"))=ids[i];At<uint32_t>(FieldOf(presets,row,"name"))=Pooled(names[i],secondPool && i==1);}
    for(uint32_t i=0;i<people;++i) {const auto row=Row(drivers,i);At<uint32_t>(FieldOf(drivers,row,"id"))=880+i;At<uint32_t>(FieldOf(drivers,row,"ai_driver_id"))=141+2*i;At<uint32_t>(FieldOf(drivers,row,"ai_driver0_id"))=142+2*i;}
    manager=heap.Take(0xb0);At<uint32_t>(manager+0xc)=database;At<uint8_t>(manager+0xa0)=1;At<uint32_t>(base+0xdf9c3c)=manager;
}
uint32_t Drivers() {return At<uint32_t>(At<uint32_t>(database+0x60)+89*4);}
uint32_t Presets() {return At<uint32_t>(At<uint32_t>(database+0x60)+8*4);}
uint32_t Value(uint32_t row,const char* name) {return At<uint32_t>(FieldOf(Drivers(),Row(Drivers(),row),name));}

// Stand-ins for the parts of the game's search that need its allocator.
void __fastcall Copy(void*,void*,char* to,const char* from,uint32_t size) {strncpy_s(to,size,from,_TRUNCATE);}
uint32_t __fastcall FindTable(uint32_t at,void*,const char* name) {return At<uint32_t>(At<uint32_t>(at+0x60)+(strcmp(name,"driver")?8:89)*4);}
uint32_t __fastcall Open(uint32_t query,void*,uint32_t table) {At<uint32_t>(query+0x10)=table;At<uint32_t>(query+0x14)=~0u;At<uint8_t>(query+0x64)=0;return query;}
void __fastcall Find(uint32_t query,void*,const char* column,const void* wanted,uint32_t) {
    const auto table=At<uint32_t>(query+0x10);const bool text=!strcmp(column,"name");
    for(uint32_t i=0,row;(row=Row(table,i))!=0;++i) {
        const auto value=At<uint32_t>(FieldOf(table,row,column));
        if(text?!strcmp(PoolText(value),static_cast<const char*>(wanted)):value==*static_cast<const uint32_t*>(wanted)) {At<uint32_t>(query+0x14)=i;At<uint8_t>(query+0x64)=1;return;}
    }
}
void __fastcall Close(void*,void*) {}

struct Racer {uint32_t driver,preset,preset0;};
// The player gets row 1 and each opponent the next one, exactly as the game walks them.
std::vector<Racer> StartRace(unsigned cars) {
    std::vector<Racer> result;
    for(unsigned i=0;i<cars;++i) {
        std::array<uint32_t,0x12> slot{};const auto row=Row(Drivers(),1+i);
        reinterpret_cast<void(__fastcall*)(void*,void*,void*,const char*,uint32_t,uint32_t)>(image+0x2412d0)(nullptr,nullptr,slot.data(),i?"car_ai":"car",database,row);
        result.push_back({slot[4],At<uint32_t>(FieldOf(Drivers(),slot[3],"ai_driver_id")),At<uint32_t>(FieldOf(Drivers(),slot[3],"ai_driver0_id"))});
    }
    return result;
}
std::vector<uint8_t> Snapshot() {return {heap.memory,heap.memory+Heap::size};}
bool Waits(const char* why) {return !strcmp(opponentnames::TestReason(),why);}
}
int wmain(int argc,wchar_t** argv) {
    CHECK(argc==2);
    std::ifstream input(argv[1],std::ios::binary);CHECK(input);
    struct Fixture {uint32_t rva;std::vector<uint8_t> bytes;std::vector<uint32_t> relocations;};
    std::vector<Fixture> fixtures;
    while(input.peek()!=std::char_traits<char>::eof()) {
        std::array<uint32_t,3> row{};CHECK(input.read(reinterpret_cast<char*>(row.data()),sizeof(row)));CHECK(row[1]<=1024 && row[2]<=32);
        Fixture item{row[0],std::vector<uint8_t>(row[1]),std::vector<uint32_t>(row[2])};
        CHECK(input.read(reinterpret_cast<char*>(item.bytes.data()),item.bytes.size()));
        if(row[2])CHECK(input.read(reinterpret_cast<char*>(item.relocations.data()),item.relocations.size()*4));
        fixtures.push_back(std::move(item));
    }
    CHECK(fixtures.size()==15);
    constexpr uint32_t size=0xe40000;
    image=static_cast<uint8_t*>(VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_EXECUTE_READWRITE));CHECK(image);base=Address(image);
    for(const auto& item:fixtures) {
        CHECK(item.rva+item.bytes.size()<size);std::memcpy(image+item.rva,item.bytes.data(),item.bytes.size());
        for(auto at:item.relocations) {CHECK(at+4<=item.bytes.size());At<uint32_t>(base+item.rva+at)+=base-0x400000;}
    }
    CHECK(opponentnames::InstructionsMatch(base) && !opponentnames::InstructionsMatch(0));
    for(const auto& item:fixtures)for(size_t at=0;at<item.bytes.size();++at) {
        image[item.rva+at]^=1;CHECK(!opponentnames::InstructionsMatch(base));image[item.rva+at]^=1;
    }
    CHECK(opponentnames::InstructionsMatch(base));

    // What the function refers to: names, the table class and the writer's jump table.
    Name(0x103e3c4,"dev_1.0");Name(0x104dcf0,"dev_0.0");Name(0x10dd908,"ai_driver");Name(0x10ddbc8,"name");Name(0x10ddbc4,"id");
    Name(0x10dd974,"driver");Name(0x10de22c,"ai_driver_id");Name(0x10de23c,"ai_driver0_id");Name(0x10de290,"id");
    At<uint32_t>(base+0xd145b8+8)=base+0x1c82a0;At<uint32_t>(base+0xd145b8+0x10)=base+0x376b90;At<uint32_t>(base+0xd145b8+0x18)=base+0xa5f70;
    const std::array<uint32_t,4> cases{0x11db6f,0x11db8f,0x11db9f,0x11db7f};for(unsigned i=0;i<4;++i)At<uint32_t>(base+0x11dbd4+i*4)=base+cases[i];
    Jump(0x19d90,reinterpret_cast<void*>(Copy));Jump(0x7593a0,reinterpret_cast<void*>(FindTable));Jump(0x3bb670,reinterpret_cast<void*>(Open));
    Jump(0x7b0fb0,reinterpret_cast<void*>(Find));Jump(0x73f10,reinterpret_cast<void*>(Close));

    // As shipped: every car ends up with the first driver, on the preset dev_1.0.
    Database();
    for(const auto& car:StartRace(8))CHECK(car.driver==881 && car.preset==14 && car.preset0==122);

    for(const bool secondPool:{false,true}) {
        Database(secondPool);const auto before=Snapshot();
        opponentnames::TestSetup(base);
        // Nothing to do before the game has loaded its database.
        At<uint8_t>(manager+0xa0)=0;opponentnames::Present();CHECK(Waits("waiting_for_database"));
        At<uint8_t>(manager+0xa0)=1;CHECK(Snapshot()==before);
        opponentnames::Present();CHECK(Waits("applied"));
        // Only the preset of the eight drivers and the one name reference differ.
        const auto after=Snapshot();unsigned changed{};
        for(size_t at=0;at<before.size();at+=4)changed+=std::memcmp(before.data()+at,after.data()+at,4)!=0;
        CHECK(changed==9);
        CHECK(Value(0,"ai_driver_id")==141 && Value(9,"ai_driver_id")==159 && Value(11,"ai_driver_id")==163);
        // Twice: the game hands the drivers out again when the race restarts.
        for(unsigned restart=0;restart<2;++restart) {
            const auto cars=StartRace(8);std::set<uint32_t> names;
            for(unsigned i=0;i<cars.size();++i) {CHECK(cars[i].driver==881+i && cars[i].preset==14 && cars[i].preset0==122);names.insert(cars[i].driver);}
            CHECK(names.size()==8);
        }
        const auto raced=Snapshot();for(unsigned i=0;i<90;++i)opponentnames::Present();CHECK(Snapshot()==raced && Waits("applied"));
        // The game loaded its database again.
        Database(secondPool);for(unsigned i=0;i<30;++i)opponentnames::Present();
        CHECK(Waits("applied") && StartRace(3)[2].driver==883);
    }

    // The cars were already there: the next start of the race has the right names.
    Database();StartRace(6);opponentnames::TestSetup(base);opponentnames::Present();CHECK(Waits("applied"));
    CHECK(StartRace(6)[5].driver==886 && Value(1,"ai_driver_id")==14);

    // Anything unfamiliar is left exactly as it was.
    const auto refuses=[](const char* why) {
        const auto before=Snapshot();opponentnames::TestSetup(base);for(unsigned i=0;i<700;++i)opponentnames::Present();return Waits(why) && Snapshot()==before;
    };
    Database(false,true);CHECK(refuses("preset_not_recognised"));
    Database();At<uint32_t>(FieldOf(Drivers(),Row(Drivers(),10),"ai_driver_id"))=14;CHECK(refuses("preset_used_by_another_driver"));
    Database();At<uint32_t>(Drivers())=base+0xd145bc;CHECK(refuses("tables_not_recognised"));
    Database();At<uint32_t>(At<uint32_t>(Drivers()+0x2c)+0x44+0x20)=3;CHECK(refuses("tables_not_recognised"));
    Database();At<uint32_t>(Row(Drivers(),3)-4)=0;CHECK(refuses("drivers_not_recognised"));
    Database();At<uint32_t>(At<uint32_t>(Drivers()+0x34)+0x10)=0;CHECK(refuses("drivers_not_recognised"));
    Database();At<uint32_t>(FieldOf(Presets(),Row(Presets(),4),"name"))=0x7fffffff;CHECK(refuses("preset_name_unreadable"));
    Database();At<uint32_t>(database+0x5c)=89;CHECK(refuses("tables_not_recognised"));
    Database();At<uint32_t>(manager+0xc)=4;CHECK(refuses("waiting_for_database"));
    {
        Database();const auto before=Snapshot();DWORD old{};
        CHECK(VirtualProtect(heap.memory,Heap::size,PAGE_READONLY,&old));opponentnames::TestSetup(base);opponentnames::Present();
        CHECK(Waits("write_failed"));CHECK(VirtualProtect(heap.memory,Heap::size,PAGE_READWRITE,&old));
        opponentnames::Present();CHECK(Snapshot()==before);
    }
    puts("Opponent names: the game's function repeats one driver as shipped and gives eight different ones with the same AI preset; guards and refusals pass.");
    return 0;
}
