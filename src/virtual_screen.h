#pragma once
#include "eye_blit.h"
#include <openxr/openxr.h>
#include <array>

namespace grid2vr {
// The flat virtual screen (menus, loading screens) drawn into each eye image like the 3D scene,
// instead of the runtime's quad layer: with SteamVR 2.19.6 a quad's picture shook inside its
// panel on head movement (DIRT2VR 5f9b1df, ProJict b3565ce9). The game image gets mipmaps, so
// the panel stays filtered at its size and from any angle. Preserves the game's context state.
class VirtualScreen {
public:
    bool Initialize(ID3D11Device* device,NativeEyeDraw draw);
    // Once per screen frame, before Draw: the game's display-encoded image (RGB10A2, RGBA8 or
    // BGRA8, shader-readable, one sample).
    bool Update(ID3D11Texture2D* source);
    // Clears the eye image to black and draws the screen at these clip-space corners
    // (virtualscreen::QuadClipCorners). The target is an sRGB eye image.
    bool Draw(ID3D11RenderTargetView* target,const std::array<XrVector4f,4>& corners);
private:
    bool Ready() const { return device_ && thread_==GetCurrentThreadId(); }
    Microsoft::WRL::ComPtr<ID3D11Device> device_;
    Microsoft::WRL::ComPtr<ID3D11DeviceContext1> context_;
    Microsoft::WRL::ComPtr<ID3DDeviceContextState> state_;
    Microsoft::WRL::ComPtr<ID3D11VertexShader> fullVertex_,quadVertex_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> decodePixel_,quadPixel_;
    Microsoft::WRL::ComPtr<ID3D11SamplerState> point_,anisotropic_;
    Microsoft::WRL::ComPtr<ID3D11RasterizerState> raster_;
    Microsoft::WRL::ComPtr<ID3D11DepthStencilState> depth_;
    Microsoft::WRL::ComPtr<ID3D11Buffer> corners_;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> source_,image_;
    Microsoft::WRL::ComPtr<ID3D11ShaderResourceView> sourceView_,imageView_;
    Microsoft::WRL::ComPtr<ID3D11RenderTargetView> imageTarget_;
    UINT width_{},height_{};
    NativeEyeDraw draw_{};
    DWORD thread_{};
    bool updated_{};
};
}
