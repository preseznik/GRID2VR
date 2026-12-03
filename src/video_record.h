#pragma once
#include <cstdint>
#include <filesystem>
#include <dxgi.h>

namespace grid2vr::videorecord {
// Diagnostic only: while <output>/video-record.request exists, copies each due
// presented backbuffer (the game's own frame, never the desktop) to a named
// pipe at a constant frame rate. Call before the real Present.
void Present(IDXGISwapChain* chain,uint64_t frame,const std::filesystem::path& output);
// Ends a recording (swapchain change or shutdown).
void Stop(const char* reason);
// True while <output>/hide-hud.request exists (polled with the recording request):
// promo footage without the game's screen UI. Draw filtering is the caller's.
bool HideHud();
}
