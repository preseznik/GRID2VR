#pragma once
#include <atomic>
#include <cstdint>
#include <optional>

namespace grid2vr {
// Where the VR HUD sits: Cockpit -> HUD in VR in the launcher, and the in-game
// panel's HUD page. Distance keeps the apparent size, so height and sideways are
// angles from straight ahead and stay put when only the distance changes.
struct HudPlacement {
    static constexpr int MinDistance=2,MaxDistance=40,MinSize=50,MaxSize=200,SizeStep=5,MaxAngle=30;
    int distance{2},size{100},height{},right{}; // half metres, percent, degrees up, degrees right
    bool operator==(const HudPlacement&) const=default;
    bool Valid() const {
        return distance>=MinDistance && distance<=MaxDistance && size>=MinSize && size<=MaxSize && size%SizeStep==0 &&
            height>=-MaxAngle && height<=MaxAngle && right>=-MaxAngle && right<=MaxAngle;
    }
};
// The in-game panel's placement while the race runs. Written at Present on the
// render thread, between complete stereo pairs, so both eyes use the same value.
class LiveHudPlacement {
public:
    void Set(const HudPlacement& value) {
        if(value.Valid())packed_=uint64_t(1)<<63|uint64_t(value.distance)<<48|uint64_t(value.size)<<32|
            uint64_t(value.height+HudPlacement::MaxAngle)<<16|uint64_t(value.right+HudPlacement::MaxAngle);
    }
    void Clear() {packed_=0;}
    std::optional<HudPlacement> Get() const {
        const auto value=packed_.load();if(!value)return {};
        return HudPlacement{int(value>>48&0x7fff),int(value>>32&0xffff),int(value>>16&0xffff)-HudPlacement::MaxAngle,int(value&0xffff)-HudPlacement::MaxAngle};
    }
private:
    std::atomic<uint64_t> packed_{};
};
inline LiveHudPlacement liveHudPlacement;
}
