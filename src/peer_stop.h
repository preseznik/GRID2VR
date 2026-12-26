#pragma once
#include <windows.h>

namespace grid2vr {
// SuspendThread only asks a thread to stop; GetThreadContext waits until it has. A low-priority
// thread on a busy core cannot stop before it gets processor time, so the game stood still for
// seconds with its other threads already paused. Raise the peer until it has stopped, then give
// it its own priority back. Kernel calls only: safe while other threads are paused.
inline constexpr DWORD PeerStopAccess=THREAD_SUSPEND_RESUME|THREAD_GET_CONTEXT|
    THREAD_QUERY_LIMITED_INFORMATION|THREAD_SET_LIMITED_INFORMATION;
class PeerStop {
public:
    explicit PeerStop(HANDLE peer) noexcept : thread(peer),previous(GetThreadPriority(peer)) {
        raised=previous<THREAD_PRIORITY_TIME_CRITICAL && SetThreadPriority(thread,THREAD_PRIORITY_TIME_CRITICAL);
    }
    ~PeerStop() {
        // A priority the game chose in the meantime wins.
        if(raised && GetThreadPriority(thread)==THREAD_PRIORITY_TIME_CRITICAL)SetThreadPriority(thread,previous);
    }
    PeerStop(const PeerStop&)=delete;
    PeerStop& operator=(const PeerStop&)=delete;
private:
    HANDLE thread;
    int previous;
    bool raised{};
};
}
