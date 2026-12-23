#pragma once
#include <algorithm>
#include <bit>
#include <cmath>
#include <cstdint>
#include <span>
#include <sstream>
#include <string>
#include <string_view>
#include <vector>

// The cockpit steering wheel turning as far as the player's own wheel. GRID 2 turns
// it with the driver's Steering clip: steering -1..1 becomes a time in the clip, whose
// "steering_wheel" keys go from -90 to +90 degrees about the wheel's axis in every
// stock car. Only loaded animation data changes; no code, no physics, no saved file.
namespace grid2vr::wheelrotation {
struct Request {int degrees{};}; // The player's wheel, lock to lock.
inline bool ParseRequest(std::string_view text,Request& output) {
    if(text.empty() || text.size()>64)return false;
    std::istringstream input{std::string(text)};std::string protocol,degrees,extra;
    if(!(input>>protocol>>degrees) || (input>>extra) || protocol!="grid2vr-wheel-rotation-v1" ||
       degrees.size()<3 || degrees.size()>4 || degrees.find_first_not_of("0123456789")!=std::string::npos)return false;
    const int value=std::stoi(degrees);if(value<180 || value>2520)return false;
    output={value};return true;
}
struct Half4 {
    uint16_t x{},y{},z{},w{};
    bool operator==(const Half4&) const=default;
};
static_assert(sizeof(Half4)==8);
inline float FromHalf(uint16_t value) {
    const uint32_t sign=uint32_t(value&0x8000)<<16,exponent=value>>10&31,fraction=value&1023;
    if(!exponent)return (sign?-1.f:1.f)*std::ldexp(float(fraction),-24);
    if(exponent==31)return std::bit_cast<float>(sign|0x7f800000u|fraction<<13);
    return std::bit_cast<float>(sign|(exponent+112)<<23|fraction<<13);
}
inline uint16_t ToHalf(float value) {
    const auto sign=uint16_t(std::signbit(value)?0x8000:0);const float size=std::abs(value);
    if(!(size<65504.f))return uint16_t(sign|0x7bff);
    if(size<std::ldexp(1.f,-14))return uint16_t(sign|uint16_t(std::lround(std::ldexp(size,24))));
    int exponent{};const float mantissa=std::frexp(size,&exponent); // 0.5..1
    const auto fraction=uint32_t(std::lround(std::ldexp(mantissa,11)))-1024; // Carries into the exponent when it rounds up.
    return uint16_t(sign|((uint32_t(exponent+14)<<10)+fraction));
}
constexpr double pi=3.14159265358979323846;
// The clip as the game ships it: unit quaternions about Z only, the wheel straight in
// the middle and turned the same way at both ends. Returns the end angle in degrees
// (signed for steering +1), or 0 for anything else, which is then left alone.
inline double StockEnd(std::span<const float> times,std::span<const Half4> keys) {
    if(keys.size()<3 || keys.size()>512 || keys.size()%2==0 || times.size()!=keys.size() || std::abs(times.front())>1e-3f || !(times.back()>.01f) || times.back()>60)return 0;
    double previous{};
    for(size_t i=0;i<keys.size();++i) {
        const double z=FromHalf(keys[i].z),w=FromHalf(keys[i].w);
        if(std::abs(FromHalf(keys[i].x))>2e-3 || std::abs(FromHalf(keys[i].y))>2e-3 || std::abs(z*z+w*w-1)>5e-3)return 0;
        if(i && !(times[i]>times[i-1]))return 0;
        const double angle=2*std::atan2(z,w)*180/pi;
        if(std::abs(angle)>181 || (i && std::abs(angle-previous)>30))return 0;
        previous=angle;
    }
    const auto angle=[&](size_t i){return 2*std::atan2(double(FromHalf(keys[i].z)),double(FromHalf(keys[i].w)))*180/pi;};
    const double first=angle(0),last=angle(keys.size()-1);
    if(std::abs(angle(keys.size()/2))>1 || std::abs(first+last)>2 || std::abs(last)<45)return 0;
    return last;
}
// Keys that turn the wheel evenly from -end to +end degrees over the clip. The half
// angle runs on past a full turn, so neighbouring keys always stay close together.
inline std::vector<Half4> LinearKeys(std::span<const float> times,double end) {
    std::vector<Half4> keys(times.size());
    for(size_t i=0;i<keys.size();++i) {
        const double half=end*(2*double(times[i]-times.front())/(times.back()-times.front())-1)*pi/360;
        keys[i]={0,0,ToHalf(float(std::sin(half))),ToHalf(float(std::cos(half)))};
    }
    return keys;
}
// While the driver is shown, the hands stay on the wheel. They are animated with it in the
// same clip, so the clip is stretched instead: it reaches its ends where the player's
// wheel has turned that far, and stays there beyond. Steering 0 stays in the middle.
struct Window {
    float length{},start{};
    bool operator==(const Window&) const=default;
};
inline Window Stretch(Window stock,double end,int degrees) {
    const double scale=degrees*.5/std::abs(end);
    return {float(stock.length*scale),float(stock.start+stock.length*.5*(1-scale))};
}
inline bool StockWindow(Window value,float clipEnd) {
    return std::isfinite(value.length) && std::isfinite(value.start) && value.length>.01f && value.start>=-1e-3f && value.start+value.length<=clipEnd+1e-2f;
}
}
