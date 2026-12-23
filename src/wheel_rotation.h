#pragma once
#include "wheel_rotation_model.h"
#include <filesystem>

namespace grid2vr::wheelrotation {
// wheel-rotation.request: "grid2vr-wheel-rotation-v1 <degrees>".
// Where the view hides the driver, or the launcher started the race directly and the
// game has no driver figure, the cockpit wheel turns all the way; elsewhere it turns
// with the player's wheel up to the 90 degrees each way the hands can follow.
// Everything happens at Present on the render thread and only in a verified local
// offline race (and its replay, where the driver is shown with hands on the wheel).
void Prepare(uintptr_t base,const std::filesystem::path& output,void (*log)(const char*,...)) noexcept;
void Present() noexcept;
void Stop() noexcept;
bool InstructionsMatch(uintptr_t base);
#ifdef GRID2VR_WHEEL_ROTATION_TEST
void TestSetup(uintptr_t base,Request request,bool (*offline)(uintptr_t),bool direct=false);
const char* TestReason();
#endif
}
