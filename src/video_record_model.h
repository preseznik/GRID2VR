#pragma once
#include <cstdint>
#include <istream>
#include <string>

namespace grid2vr::videorecord {
// Diagnostic recording of the game's own presented frames (promo/evidence
// footage). The request names a pipe the proxy creates; ffmpeg reads it.
struct Request {
    std::string pipe;
    unsigned fps=60;
    unsigned maxSeconds=200;
};

inline bool ValidPipeName(const std::string& name) {
    if (name.empty() || name.size()>64) return false;
    for (const char c:name)
        if (!((c>='a' && c<='z') || (c>='A' && c<='Z') || (c>='0' && c<='9') || c=='-' || c=='_')) return false;
    return true;
}

// key=value lines: pipe (required), fps (24/25/30/50/60), max_seconds (1-300).
// Unknown keys, duplicates and malformed values refuse the whole request.
inline bool ParseRequest(std::istream& in,Request& out) {
    Request request;bool pipe{},fps{},seconds{};std::string line;
    while (std::getline(in,line)) {
        if (!line.empty() && line.back()=='\r') line.pop_back();
        if (line.empty()) continue;
        const auto equals=line.find('=');
        if (equals==std::string::npos) return false;
        const auto key=line.substr(0,equals),value=line.substr(equals+1);
        auto number=[&](unsigned& target)->bool {
            if (value.empty() || value.size()>3) return false;
            unsigned parsed{};
            for (const char c:value) { if (c<'0' || c>'9') return false; parsed=parsed*10+unsigned(c-'0'); }
            target=parsed;return true;
        };
        if (key=="pipe") { if (pipe || !ValidPipeName(value)) return false; request.pipe=value;pipe=true; }
        else if (key=="fps") { if (fps || !number(request.fps)) return false; fps=true; }
        else if (key=="max_seconds") { if (seconds || !number(request.maxSeconds)) return false; seconds=true; }
        else return false;
    }
    if (!pipe) return false;
    if (request.fps!=24 && request.fps!=25 && request.fps!=30 && request.fps!=50 && request.fps!=60) return false;
    if (request.maxSeconds<1 || request.maxSeconds>300) return false;
    out=request;return true;
}

// Constant-frame-rate selection from variable presents: output frame n shows
// the newest present at or before t0 + n/fps. A present that covers several
// ticks (the game ran slower than fps) repeats; presents between ticks are
// skipped. Never emits more than the frame limit.
class Cadence {
public:
    Cadence(unsigned fps,uint64_t limit):fps_(fps),limit_(limit) {}
    // Returns how many output frames this present supplies.
    unsigned Present(double milliseconds) {
        if (!started_) { started_=true;start_=milliseconds; }
        if (milliseconds<start_ || emitted_>=limit_) return 0;
        const double elapsed=milliseconds-start_;
        uint64_t due=static_cast<uint64_t>(elapsed*fps_/1000.0)+1;
        if (due>limit_) due=limit_;
        if (due<=emitted_) return 0;
        const auto count=due-emitted_;emitted_=due;
        return static_cast<unsigned>(count);
    }
    uint64_t Emitted() const { return emitted_; }
    bool Finished() const { return emitted_>=limit_; }
private:
    unsigned fps_;uint64_t limit_;bool started_{};double start_{};uint64_t emitted_{};
};
}
