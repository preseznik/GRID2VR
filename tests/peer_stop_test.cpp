// A busy processor must not hold up a pause. GRID 2 has dozens of below-normal threads; with
// another program using every core, stopping one took seconds with the game already paused.
// One core stands for the whole processor here.
#include "driving_controls_instance.h"
#include "driving_controls_patch.h"
#include "quiesced_heap_transaction.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>

#if !defined(_M_IX86)
#error This fixture requires MSVC x86.
#endif
namespace {
using namespace grid2vr;
constexpr double LimitMs=1000;
int failures{};
void Check(bool good,const char* what) {
    if(!good){++failures;std::printf("FAILED %s\n",what);}
}
double Now() {
    LARGE_INTEGER frequency{},count{};QueryPerformanceFrequency(&frequency);QueryPerformanceCounter(&count);
    return count.QuadPart*1000.0/frequency.QuadPart;
}
volatile LONG running=1;
DWORD WINAPI Spin(void*) {while(running){}return 0;}
struct Peers {
    // The last one is idle: it gets even less processor time.
    static constexpr int Count=3;
    static int Priority(int index) {return index==Count-1?THREAD_PRIORITY_IDLE:THREAD_PRIORITY_BELOW_NORMAL;}
    HANDLE threads[Count]{};
    explicit Peers(DWORD_PTR core) {
        for(int i=0;i<Count;++i) {
            auto& thread=threads[i];
            thread=CreateThread(nullptr,0,Spin,nullptr,CREATE_SUSPENDED,nullptr);
            Check(thread && SetThreadAffinityMask(thread,core) && SetThreadPriority(thread,Priority(i)) &&
                ResumeThread(thread)!=DWORD(-1),"starved peer created");
        }
        Sleep(100);
    }
    void CheckUntouched(const char* route) const {
        for(int i=0;i<Count;++i) {
            const auto thread=threads[i];
            Check(GetThreadPriority(thread)==Priority(i),route);
            const auto count=SuspendThread(thread);Check(count==0,route);if(count!=DWORD(-1))ResumeThread(thread);
        }
    }
};
void Report(const char* route,double elapsed) {
    std::printf("%s: %.1f ms\n",route,elapsed);
    Check(elapsed<LimitMs,route);
}
bool Valid(uintptr_t) {return true;}
bool ValidTransaction(void*) noexcept {return true;}
}
int main(int argc,char** argv) {
    DWORD_PTR process{},system{};
    if(!GetProcessAffinityMask(GetCurrentProcess(),&process,&system) || !process)return 1;
    DWORD_PTR core=1;while((core<<1)&process || (process&~((core<<1)-1)))core<<=1;
    if(argc==3 && !std::strcmp(argv[1],"busy")) {
        // Ends by itself if the test dies before closing it.
        SetThreadAffinityMask(GetCurrentThread(),core);
        for(const auto end=Now()+std::atof(argv[2]);Now()<end;){}
        return 0;
    }
    if(argc==3 && !std::strcmp(argv[1],"starved")) {
        // Test-CloseGame.ps1 closes this one while the busy program runs.
        Peers waiting(core);std::printf("ready\n");std::fflush(stdout);Sleep(std::atoi(argv[2]));
        TerminateProcess(GetCurrentProcess(),0);
    }
    char path[MAX_PATH]{},command[MAX_PATH+32]{};GetModuleFileNameA(nullptr,path,MAX_PATH);
    sprintf_s(command,"\"%s\" busy 20000",path);
    STARTUPINFOA startup{};startup.cb=sizeof(startup);PROCESS_INFORMATION busy{};
    if(!CreateProcessA(path,command,nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,nullptr,&startup,&busy))return 1;
    Sleep(200);
    Peers peers(core);
    if(argc==2 && !std::strcmp(argv[1],"--control")) {
        // Not part of the suite: how long the same pause takes at the peer's own priority.
        const auto begin=Now();CONTEXT context{};context.ContextFlags=CONTEXT_CONTROL;
        SuspendThread(peers.threads[0]);GetThreadContext(peers.threads[0],&context);
        std::printf("control without PeerStop: %.1f ms\n",Now()-begin);
        ResumeThread(peers.threads[0]);TerminateProcess(busy.hProcess,0);std::fflush(stdout);
        TerminateProcess(GetCurrentProcess(),0);
    }

    auto* code=static_cast<uint8_t*>(VirtualAlloc(nullptr,4096,MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE));
    auto* slots=static_cast<void**>(VirtualAlloc(nullptr,4096,MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE));
    if(!code || !slots)return 1;
    const auto call=drivingcontrols::RelativeCall(reinterpret_cast<uint32_t>(code),reinterpret_cast<uint32_t>(code+64));
    std::memcpy(code,call.data(),call.size());DWORD old{};VirtualProtect(code,4096,PAGE_EXECUTE_READ,&old);
    const drivingcontrols::CallPatch patch{code,code+64,code+80};
    auto begin=Now();
    const auto* refused=drivingcontrols::PatchCalls({&patch,1});
    Report("call patch",Now()-begin);
    Check(!refused,refused?refused:"call patch");peers.CheckUntouched("peers after call patch");

    slots[0]=slots+16;begin=Now();
    refused=drivingcontrols::AttachInputInstance(slots,slots+16,slots+32,reinterpret_cast<uintptr_t>(code),Valid);
    Report("instance attach",Now()-begin);
    Check(!refused && slots[0]==slots+32,refused?refused:"instance attach");peers.CheckUntouched("peers after instance attach");

    const quiescence::PointerWrite write{slots,slots+32,slots+16};
    const quiescence::BusyRange range{reinterpret_cast<uintptr_t>(code),reinterpret_cast<uintptr_t>(code)+4096};
    begin=Now();
    const auto result=quiescence::Transact({true,{&write,1},{&range,1},ValidTransaction});
    Report("pointer transaction",Now()-begin);
    Check(static_cast<bool>(result) && slots[0]==slots+16,quiescence::FailureName(result.failure));
    peers.CheckUntouched("peers after pointer transaction");

    TerminateProcess(busy.hProcess,0);WaitForSingleObject(busy.hProcess,5000);
    std::printf(failures?"FAILED %d\n":"starved peer pause passed\n",failures);std::fflush(stdout);
    TerminateProcess(GetCurrentProcess(),failures?1:0);
}
