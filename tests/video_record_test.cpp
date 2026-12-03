#include "video_record_model.h"
#include <iostream>
#include <sstream>
#include <stdexcept>
#include <string>
using namespace grid2vr::videorecord;
#define CHECK(value) do {if(!(value))throw std::runtime_error("Failed line "+std::to_string(__LINE__)+": " #value);} while(false)
static bool Parse(const std::string& text,Request& out) { std::istringstream in(text);return ParseRequest(in,out); }
int main() {
    try {
        Request r;
        CHECK(Parse("pipe=grid2vr-record-a1\r\nfps=60\r\nmax_seconds=200\r\n",r));
        CHECK(r.pipe=="grid2vr-record-a1" && r.fps==60 && r.maxSeconds==200);
        CHECK(Parse("pipe=x\n",r) && r.fps==60 && r.maxSeconds==200);
        CHECK(Parse("pipe=x\nfps=30\nmax_seconds=1\n",r) && r.fps==30 && r.maxSeconds==1);
        CHECK(!Parse("",r));
        CHECK(!Parse("fps=60\n",r));
        CHECK(!Parse("pipe=../evil\n",r));
        CHECK(!Parse("pipe=a\\b\n",r));
        CHECK(!Parse("pipe=a b\n",r));
        CHECK(!Parse(std::string("pipe=")+std::string(65,'a')+"\n",r));
        CHECK(!Parse("pipe=x\nfps=61\n",r));
        CHECK(!Parse("pipe=x\nmax_seconds=301\n",r));
        CHECK(!Parse("pipe=x\nmax_seconds=0\n",r));
        CHECK(!Parse("pipe=x\nmax_seconds=-5\n",r));
        CHECK(!Parse("pipe=x\npipe=y\n",r));
        CHECK(!Parse("pipe=x\ncolour=1\n",r));
        CHECK(!Parse("pipe=x\nnonsense\n",r));
        // Faster presents than the output rate: one frame per tick, extras skipped.
        Cadence fast(60,1000);unsigned total{};
        for (int i=0;i<=1000;++i) total+=fast.Present(double(i)); // 1 s at 1000 fps
        CHECK(total==61 && fast.Emitted()==61);
        // Slower presents repeat frames to keep the constant rate.
        Cadence slow(60,1000);
        CHECK(slow.Present(0)==1);
        CHECK(slow.Present(50)==3); // ticks at 16.7, 33.3, 50.0
        CHECK(slow.Present(51)==0);
        CHECK(slow.Present(100)==3 && slow.Emitted()==7);
        // The limit bounds output.
        Cadence limited(60,5);
        CHECK(limited.Present(0)==1 && limited.Present(1000)==4 && limited.Finished() && limited.Present(2000)==0);
        // Time going backwards emits nothing.
        Cadence back(60,100);CHECK(back.Present(100)==1 && back.Present(50)==0);
        std::cout << "video record model ok\n";
        return 0;
    } catch (const std::exception& e) { std::cerr << e.what() << '\n';return 1; }
}
