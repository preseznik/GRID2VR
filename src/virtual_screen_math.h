#pragma once
#include <openxr/openxr.h>
#include <array>
#include <cmath>
#include "head_motion.h"

namespace grid2vr::virtualscreen {
// Clip-space corners (top-left, top-right, bottom-left, bottom-right) of a quad of this size at
// pose, as this eye sees it, for a D3D projection with depth from nearPlane to farPlane metres.
// False for an unusable eye FOV, pose or quad size. Corners behind the eye are left to clipping.
inline bool QuadClipCorners(const XrView& eye,const XrPosef& pose,XrExtent2Df size,std::array<XrVector4f,4>& corners,
                            float nearPlane=.05f,float farPlane=100.f) {
    for (float angle:{eye.fov.angleLeft,eye.fov.angleRight,eye.fov.angleUp,eye.fov.angleDown})
        if (!std::isfinite(angle) || std::abs(angle)>1.55f) return false;
    const float l=std::tan(eye.fov.angleLeft),r=std::tan(eye.fov.angleRight),u=std::tan(eye.fov.angleUp),d=std::tan(eye.fov.angleDown);
    if (r-l<.01f || u-d<.01f || !(nearPlane>0) || !(farPlane>nearPlane) || !std::isfinite(size.width) || !std::isfinite(size.height) ||
        !(size.width>0) || !(size.height>0)) return false;
    auto normalized=[](XrQuaternionf q,XrQuaternionf& out) {
        const float length=std::sqrt(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w);
        if (!std::isfinite(length) || length<.5f || length>2.f) return false;
        out={q.x/length,q.y/length,q.z/length,q.w/length};return true;
    };
    XrQuaternionf q{},e{};
    if (!normalized(pose.orientation,q) || !normalized(eye.pose.orientation,e)) return false;
    const XrQuaternionf inverse{-e.x,-e.y,-e.z,e.w};
    std::array<XrVector4f,4> result{};
    for (unsigned i=0;i<4;++i) {
        const auto offset=headmotion::Rotate(q,{(i&1?.5f:-.5f)*size.width,(i&2?-.5f:.5f)*size.height,0});
        // In view space the eye looks down -z; clip w is the distance ahead.
        const auto v=headmotion::Rotate(inverse,{pose.position.x+offset.x-eye.pose.position.x,pose.position.y+offset.y-eye.pose.position.y,
                                                 pose.position.z+offset.z-eye.pose.position.z});
        if (!std::isfinite(v.x) || !std::isfinite(v.y) || !std::isfinite(v.z)) return false;
        result[i]={(2*v.x+(r+l)*v.z)/(r-l),(2*v.y+(u+d)*v.z)/(u-d),(farPlane*v.z+nearPlane*farPlane)/(nearPlane-farPlane),-v.z};
    }
    corners=result;return true;
}
}
