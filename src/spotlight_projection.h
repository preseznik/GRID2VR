#pragma once
#include <array>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <limits>
#include <span>
#include "scene_pose.h"

namespace grid2vr::spotlightprojection {
inline constexpr uint64_t VertexShader=0xdedcbb651ce31ec3ull;
inline constexpr std::array<uint64_t,6> PixelShaders{
    0x1328844cfb79ab34ull,0xce3893511fabf53dull,0x0bbb6a6010ddd7c4ull,
    0x1f779a4bfb080f9eull,0x13e126614b7cc867ull,0xd9c9b5521a549073ull};
struct Layout {size_t bytes{},mapping{};bool shadow{};};
constexpr Layout PixelLayout(uint64_t vs,uint64_t ps) {
    if(vs!=VertexShader)return {};
    for(size_t i=0;i<PixelShaders.size();++i)if(ps==PixelShaders[i])
        return {i<3?432u:464u,i<3?368u:352u,i==2 || i==5};
    return {};
}
using Matrix=std::array<double,16>;
// centerToEye/eyeToCenter move the light producer's view space to the eye.
// vertexToEye moves the camera of the snapshot's native vertex constants (the
// pass-0 camera) to the eye; it equals centerToEye unless pass 0 drew an eye.
// apex: the light and vertex cameras differ, so the vertex guard alone cannot
// show the light constants are in the light camera. Then the eye's native
// volume origin must also lie at the moved light position: the spotlight
// volume's model origin is its light (on every recorded center pass, run
// 20261203-113047-478 and five more, modelView row 3 equals lightPos exactly).
struct Change {Matrix centerToEye{},eyeToCenter{},vertexToEye{};bool valid{},apex{};};
namespace detail {
inline Matrix Multiply(const Matrix& a,const Matrix& b) {
    Matrix result{};
    for(size_t r=0;r<4;++r)for(size_t c=0;c<4;++c)for(size_t k=0;k<4;++k)
        result[r*4+c]+=a[r*4+k]*b[k*4+c];
    return result;
}
inline Matrix ReadMatrix(const uint8_t* bytes) {
    std::array<float,16> values{};memcpy(values.data(),bytes,64);
    Matrix result{};for(size_t i=0;i<16;++i)result[i]=values[i];return result;
}
inline bool Finite(const Matrix& value) {
    for(double x:value)if(!std::isfinite(x))return false;return true;
}
inline bool Affine(const Matrix& value) {
    return Finite(value) && std::abs(value[3])<1e-7 && std::abs(value[7])<1e-7 &&
        std::abs(value[11])<1e-7 && std::abs(value[15]-1)<1e-4;
}
inline bool Inverse(const Matrix& a,Matrix& result) {
    if(!Affine(a))return false;
    const double determinant=a[0]*(a[5]*a[10]-a[6]*a[9])-a[1]*(a[4]*a[10]-a[6]*a[8])+
        a[2]*(a[4]*a[9]-a[5]*a[8]);
    if(!std::isfinite(determinant) || determinant<.99 || determinant>1.01)return false;
    Matrix b{};
    b[0]=(a[5]*a[10]-a[6]*a[9])/determinant;b[1]=(a[2]*a[9]-a[1]*a[10])/determinant;
    b[2]=(a[1]*a[6]-a[2]*a[5])/determinant;b[4]=(a[6]*a[8]-a[4]*a[10])/determinant;
    b[5]=(a[0]*a[10]-a[2]*a[8])/determinant;b[6]=(a[2]*a[4]-a[0]*a[6])/determinant;
    b[8]=(a[4]*a[9]-a[5]*a[8])/determinant;b[9]=(a[1]*a[8]-a[0]*a[9])/determinant;
    b[10]=(a[0]*a[5]-a[1]*a[4])/determinant;b[15]=1;
    for(size_t c=0;c<3;++c)for(size_t k=0;k<3;++k)b[12+c]-=a[12+k]*b[k*4+c];
    if(!Finite(b))return false;result=b;return true;
}
inline bool Camera(std::span<const uint8_t> camera,Matrix& view,Matrix& inverse) {
    if(camera.size()!=512)return false;
    const auto world=ReadMatrix(camera.data()+0x70);view=ReadMatrix(camera.data()+0x150);
    if(!Affine(world) || !Affine(view))return false;
    // Match the existing native camera conditioning allowance, including its
    // small interpolation contraction. A transpose is not an exact inverse.
    for(size_t row=0;row<3;++row) {
        double diagonal{},radius{};
        for(size_t col=0;col<3;++col) {
            double dot{};for(size_t k=0;k<3;++k)dot+=world[row*4+k]*world[col*4+k];
            if(row==col)diagonal=dot;else radius+=std::abs(dot);
        }
        if(diagonal-radius<.998 || diagonal+radius>1.001)return false;
    }
    for(unsigned order=0;order<2;++order) {
        const auto& a=order?view:world;const auto& b=order?world:view;
        for(size_t row=0;row<4;++row)for(size_t col=0;col<4;++col) {
            double value{},magnitude{};
            for(size_t k=0;k<4;++k){const double term=a[row*4+k]*b[k*4+col];value+=term;magnitude+=std::abs(term);}
            constexpr double u=std::numeric_limits<float>::epsilon()/2.,gamma7=7*u/(1-7*u);
            const double tolerance=row==3 && col<3 && gamma7*magnitude>.0002?gamma7*magnitude:.0002;
            if(std::abs(value-(row==col?1.:0.))>tolerance)return false;
        }
    }
    return Inverse(view,inverse);
}
inline bool StoreMatrix(uint8_t* bytes,const Matrix& matrix) {
    std::array<float,16> values{};
    for(size_t i=0;i<16;++i){values[i]=static_cast<float>(matrix[i]);if(!std::isfinite(values[i]))return false;}
    memcpy(bytes,values.data(),64);return true;
}
}
// Row-vector convention is established by the shipped shader mul/mad sequence
// and the native camera view matrix at +0x150. These are coordinate changes,
// not new projections; asymmetric eye FOV does not enter this calculation.
// Faster stereo draws the left eye natively while the game's light producer
// still builds its camera from the unposed view, so the light and vertex
// cameras of pass 0 differ there.
inline bool MakeChange(std::span<const uint8_t> lightCamera,std::span<const uint8_t> vertexCamera,
                       std::span<const uint8_t> eyeCamera,Change& result) {
    Matrix light{},lightInverse{},vertex{},vertexInverse{},eye{},eyeInverse{};
    if(!detail::Camera(lightCamera,light,lightInverse) || !detail::Camera(vertexCamera,vertex,vertexInverse) ||
        !detail::Camera(eyeCamera,eye,eyeInverse))return false;
    Change candidate{detail::Multiply(lightInverse,eye),detail::Multiply(eyeInverse,light),detail::Multiply(vertexInverse,eye),true,
        lightCamera.size()!=vertexCamera.size() || memcmp(lightCamera.data(),vertexCamera.data(),lightCamera.size())!=0};
    if(!detail::Finite(candidate.centerToEye) || !detail::Finite(candidate.eyeToCenter) || !detail::Finite(candidate.vertexToEye))return false;
    result=candidate;return true;
}
inline bool MakeChange(std::span<const uint8_t> centerCamera,std::span<const uint8_t> eyeCamera,Change& result) {
    return MakeChange(centerCamera,centerCamera,eyeCamera,result);
}
// The native camera builder stores a SceneView's signed basis rows and
// position as its world matrix (sceneViewAxisOffsets/Signs) and their inverse
// as its view. Checks that a built camera is that SceneView's camera.
inline bool CameraMatchesView(std::span<const uint8_t> camera,std::span<const uint8_t> view) {
    if(camera.size()!=512 || view.size()!=sizeof(SceneView))return false;
    for(size_t row=0;row<4;++row) {
        std::array<float,3> native{},expected{};
        memcpy(native.data(),camera.data()+0x70+16*row,12);
        memcpy(expected.data(),view.data()+(row<3?sceneViewAxisOffsets[row]:0x40),12);
        for(size_t i=0;i<3;++i) {
            const float value=row<3?sceneViewAxisSigns[row]*expected[i]:expected[i];
            if(!std::isfinite(native[i]) || !std::isfinite(value) || std::abs(native[i]-value)>(row<3?.0001f:.001f))return false;
        }
    }
    return true;
}
// A camera for an unposed SceneView: the template camera's bytes with the world
// and view matrices the native builder derives from that SceneView. Only these
// two matrices take part in a Change.
inline bool ViewCamera(std::span<const uint8_t> camera,std::span<const uint8_t> view,std::array<uint8_t,512>& result) {
    if(camera.size()!=512 || view.size()!=sizeof(SceneView))return false;
    Matrix world{};world[15]=1;
    for(size_t row=0;row<4;++row) {
        std::array<float,3> values{};memcpy(values.data(),view.data()+(row<3?sceneViewAxisOffsets[row]:0x40),12);
        for(size_t i=0;i<3;++i)world[row*4+i]=row<3?sceneViewAxisSigns[row]*values[i]:values[i];
    }
    Matrix inverse{};
    if(!detail::Inverse(world,inverse))return false;
    std::array<uint8_t,512> candidate{};memcpy(candidate.data(),camera.data(),512);
    if(!detail::StoreMatrix(candidate.data()+0x70,world) || !detail::StoreMatrix(candidate.data()+0x150,inverse))return false;
    Matrix checked{},checkedInverse{};
    if(!detail::Camera(candidate,checked,checkedInverse))return false;
    result=candidate;return true;
}
inline bool MutablePixelByte(const Layout& layout,size_t at) {
    return (at>=32 && at<44) || (at>=48 && at<60) ||
        (at>=layout.mapping && at<layout.mapping+64) || (layout.shadow && at>=144 && at<208);
}
// The caller must bind this to the exact same-scene center draw and resource.
// Only these fields may legitimately differ when comparing an eye upload.
inline bool SamePixelInputs(uint64_t vs,uint64_t ps,std::span<const uint8_t> center,std::span<const uint8_t> eye) {
    const auto layout=PixelLayout(vs,ps);
    if(!layout.bytes || center.size()!=layout.bytes || eye.size()!=layout.bytes)return false;
    for(size_t i=0;i<layout.bytes;++i)if(!MutablePixelByte(layout,i) && center[i]!=eye[i])return false;
    return true;
}
// Derive from original center constants every time: using an eye's current
// constants would double-transform lights already refreshed by native code.
// Output is not changed on refusal; unrelated and unused bytes stay identical.
inline bool CorrectPixelConstants(uint64_t vs,uint64_t ps,std::span<const uint8_t> center,
                                  const Change& change,std::span<uint8_t> output) {
    const auto layout=PixelLayout(vs,ps);
    if(!layout.bytes || center.size()!=layout.bytes || output.size()!=layout.bytes || !change.valid ||
        !detail::Affine(change.centerToEye) || !detail::Affine(change.eyeToCenter))return false;
    std::array<uint8_t,464> candidate{};memcpy(candidate.data(),center.data(),center.size());
    for(size_t offset:{32u,48u}) {
        std::array<float,3> source{},target{};memcpy(source.data(),center.data()+offset,12);
        for(float x:source)if(!std::isfinite(x))return false;
        double length{};std::array<double,3> transformed{};
        for(size_t c=0;c<3;++c){
            transformed[c]=offset==32?change.centerToEye[12+c]:0;
            for(size_t k=0;k<3;++k)transformed[c]+=double(source[k])*change.centerToEye[k*4+c];
            length+=transformed[c]*transformed[c];
        }
        // The native producer normalizes its view-space direction too.
        if(offset==48 && (!std::isfinite(length) || length<1e-12))return false;
        for(size_t c=0;c<3;++c){target[c]=static_cast<float>(transformed[c]/(offset==48?std::sqrt(length):1));if(!std::isfinite(target[c]))return false;}
        memcpy(candidate.data()+offset,target.data(),12);
    }
    for(unsigned matrix=0;matrix<(layout.shadow?2u:1u);++matrix) {
        const size_t offset=matrix?144:layout.mapping;
        const auto original=detail::ReadMatrix(center.data()+offset);
        if(!detail::Finite(original) || !detail::StoreMatrix(candidate.data()+offset,detail::Multiply(change.eyeToCenter,original)))return false;
    }
    memcpy(output.data(),candidate.data(),output.size());return true;
}
// The exact spotlight VS reads only modelView at +128. Its native eye upload
// should already equal pass-0 modelView * vertexToEye; do not transform it twice.
inline bool VertexViewMatches(std::span<const uint8_t> center,std::span<const uint8_t> eye,const Change& change) {
    if(center.size()!=192 || eye.size()!=192 || !change.valid)return false;
    const auto a=detail::ReadMatrix(center.data()+128),b=detail::ReadMatrix(eye.data()+128);
    if(!detail::Finite(a) || !detail::Finite(b))return false;
    const auto expected=detail::Multiply(a,change.vertexToEye);
    for(size_t i=0;i<16;++i) {
        const double tolerance=.001+std::abs(expected[i])*2e-6;
        if(std::abs(expected[i]-b[i])>tolerance)return false;
    }
    return true;
}
// CPU mirror of the GPU apex guard (Change::apex).
inline bool LightAtVolumeOrigin(std::span<const uint8_t> centerPixel,std::span<const uint8_t> eyeVertex,const Change& change) {
    if(centerPixel.size()<44 || eyeVertex.size()!=192 || !change.valid)return false;
    std::array<float,3> light{},origin{};memcpy(light.data(),centerPixel.data()+32,12);memcpy(origin.data(),eyeVertex.data()+176,12);
    for(size_t c=0;c<3;++c) {
        double moved=change.centerToEye[12+c];
        for(size_t k=0;k<3;++k)moved+=double(light[k])*change.centerToEye[k*4+c];
        if(!std::isfinite(moved) || !std::isfinite(origin[c]) || std::abs(moved-origin[c])>.001+std::abs(moved)*2e-6)return false;
    }
    return true;
}
}
