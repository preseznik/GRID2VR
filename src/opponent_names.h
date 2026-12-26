#pragma once
#include <filesystem>

namespace grid2vr::opponentnames {
// Launcher Race (race-launch.request). GRID 2 gives each car the next row of its driver
// table, but first looks for the driver who has the AI preset "dev_1.0". The first car
// takes that preset, so every later car finds the same driver and the race list repeats
// one name. Here the game's loaded copy of the table already gives the preset to the
// drivers who are due to race, and the search by name finds nothing: each car keeps its
// own driver, with the preset it always had. Nothing is written to a file or a save.
void Prepare(uintptr_t base,const std::filesystem::path& output,void (*log)(const char*,...)) noexcept;
void Present() noexcept;
bool InstructionsMatch(uintptr_t base);
#ifdef GRID2VR_OPPONENT_NAMES_TEST
void TestSetup(uintptr_t base);
const char* TestReason();
#endif
}
