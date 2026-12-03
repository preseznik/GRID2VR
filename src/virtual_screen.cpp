#include "virtual_screen.h"
#include <d3dcompiler.h>
#include <cfloat>
#include <cstring>
using Microsoft::WRL::ComPtr;
namespace grid2vr {
static_assert(sizeof(std::array<XrVector4f,4>)==64,"four float4 corners");
bool VirtualScreen::Initialize(ID3D11Device* device,NativeEyeDraw draw) {
    if (!device || device_ || !draw) return false;
    ComPtr<ID3D11Device1> device1;ComPtr<ID3D11DeviceContext> context;
    device->GetImmediateContext(&context);
    if (FAILED(device->QueryInterface(IID_PPV_ARGS(&device1))) || FAILED(context.As(&context_))) return false;
    const auto level=device->GetFeatureLevel();
    if (FAILED(device1->CreateDeviceContextState(0,&level,1,D3D11_SDK_VERSION,__uuidof(ID3D11Device),nullptr,&state_))) return false;
    // decode: the captured image has display-encoded colour; writing linear light to the sRGB
    // mip chain encodes it once and lets GenerateMips filter in linear light.
    // screen: perspective-correct UVs from the clip-space corners; the last pixel inside the
    // border fades to black, a soft edge instead of stair steps.
    constexpr char shader[]=R"(
cbuffer Quad:register(b0) { float4 corner[4]; };
Texture2D image:register(t0); SamplerState filtered:register(s0);
struct V { float4 position:SV_Position; float2 uv:TEXCOORD; };
V full(uint id:SV_VertexID) {
    V v;v.uv=float2((id<<1)&2,id&2);
    v.position=float4(v.uv*float2(2,-2)+float2(-1,1),0,1);return v;
}
float4 decode(V v):SV_Target {
    float3 c=image.Sample(filtered,v.uv).rgb;
    return float4(lerp(c/12.92,pow((c+.055)/1.055,2.4),step(.04045,c)),1);
}
V quad(uint id:SV_VertexID) { V v;v.uv=float2(id&1,id>>1);v.position=corner[id];return v; }
float4 screen(V v):SV_Target {
    float2 edge=min(v.uv,1-v.uv)/max(fwidth(v.uv),1e-6);
    return float4(image.Sample(filtered,v.uv).rgb*saturate(min(edge.x,edge.y)),1);
})";
    auto compile=[&](const char* entry,const char* profile,ComPtr<ID3DBlob>& blob) {
        return SUCCEEDED(D3DCompile(shader,strlen(shader),nullptr,nullptr,nullptr,entry,profile,0,0,&blob,nullptr));
    };
    ComPtr<ID3DBlob> full,decode,quad,screen;
    if (!compile("full","vs_5_0",full) || !compile("decode","ps_5_0",decode) || !compile("quad","vs_5_0",quad) || !compile("screen","ps_5_0",screen) ||
        FAILED(device->CreateVertexShader(full->GetBufferPointer(),full->GetBufferSize(),nullptr,&fullVertex_)) ||
        FAILED(device->CreatePixelShader(decode->GetBufferPointer(),decode->GetBufferSize(),nullptr,&decodePixel_)) ||
        FAILED(device->CreateVertexShader(quad->GetBufferPointer(),quad->GetBufferSize(),nullptr,&quadVertex_)) ||
        FAILED(device->CreatePixelShader(screen->GetBufferPointer(),screen->GetBufferSize(),nullptr,&quadPixel_))) return false;
    D3D11_SAMPLER_DESC point{};point.Filter=D3D11_FILTER_MIN_MAG_MIP_POINT;
    point.AddressU=point.AddressV=point.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;point.ComparisonFunc=D3D11_COMPARISON_NEVER;
    auto anisotropic=point;anisotropic.Filter=D3D11_FILTER_ANISOTROPIC;anisotropic.MaxAnisotropy=8;anisotropic.MaxLOD=FLT_MAX;
    D3D11_RASTERIZER_DESC raster{};raster.FillMode=D3D11_FILL_SOLID;raster.CullMode=D3D11_CULL_NONE;raster.DepthClipEnable=TRUE;
    D3D11_DEPTH_STENCIL_DESC depth{};depth.DepthFunc=D3D11_COMPARISON_ALWAYS;
    D3D11_BUFFER_DESC buffer{};buffer.ByteWidth=64;buffer.Usage=D3D11_USAGE_DEFAULT;buffer.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
    if (FAILED(device->CreateSamplerState(&point,&point_)) || FAILED(device->CreateSamplerState(&anisotropic,&anisotropic_)) ||
        FAILED(device->CreateRasterizerState(&raster,&raster_)) || FAILED(device->CreateDepthStencilState(&depth,&depth_)) ||
        FAILED(device->CreateBuffer(&buffer,nullptr,&corners_))) return false;
    device_=device;draw_=draw;thread_=GetCurrentThreadId();return true;
}
bool VirtualScreen::Update(ID3D11Texture2D* source) {
    updated_=false;
    if (!Ready() || !source) return false;
    ComPtr<ID3D11Device> sourceDevice;source->GetDevice(&sourceDevice);
    D3D11_TEXTURE2D_DESC desc{};source->GetDesc(&desc);
    if (sourceDevice!=device_ || !desc.Width || !desc.Height || desc.Width>8192 || desc.Height>8192 || desc.MipLevels!=1 || desc.ArraySize!=1 ||
        desc.SampleDesc.Count!=1 || !(desc.BindFlags&D3D11_BIND_SHADER_RESOURCE) ||
        (desc.Format!=DXGI_FORMAT_R10G10B10A2_UNORM && desc.Format!=DXGI_FORMAT_R8G8B8A8_UNORM && desc.Format!=DXGI_FORMAT_B8G8R8A8_UNORM)) return false;
    if (!image_ || width_!=desc.Width || height_!=desc.Height) {
        image_.Reset();imageView_.Reset();imageTarget_.Reset();width_=height_=0;
        UINT support{};
        if (FAILED(device_->CheckFormatSupport(DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,&support)) || !(support&D3D11_FORMAT_SUPPORT_MIP_AUTOGEN)) return false;
        D3D11_TEXTURE2D_DESC create{};create.Width=desc.Width;create.Height=desc.Height;create.ArraySize=1;create.MipLevels=0; // the full chain
        create.Format=DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;create.SampleDesc={1,0};create.Usage=D3D11_USAGE_DEFAULT;
        create.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET;create.MiscFlags=D3D11_RESOURCE_MISC_GENERATE_MIPS;
        D3D11_RENDER_TARGET_VIEW_DESC target{};target.Format=create.Format;target.ViewDimension=D3D11_RTV_DIMENSION_TEXTURE2D;
        if (FAILED(device_->CreateTexture2D(&create,nullptr,&image_)) || FAILED(device_->CreateShaderResourceView(image_.Get(),nullptr,&imageView_)) ||
            FAILED(device_->CreateRenderTargetView(image_.Get(),&target,&imageTarget_))) {
            image_.Reset();imageView_.Reset();imageTarget_.Reset();return false;
        }
        width_=desc.Width;height_=desc.Height;
    }
    if (source_.Get()!=source) {
        ComPtr<ID3D11ShaderResourceView> view;
        if (FAILED(device_->CreateShaderResourceView(source,nullptr,&view))) return false;
        source_=source;sourceView_=std::move(view);
    }
    ComPtr<ID3DDeviceContextState> previous;context_->SwapDeviceContextState(state_.Get(),&previous);
    auto* target=imageTarget_.Get();
    context_->OMSetRenderTargets(1,&target,nullptr);context_->OMSetDepthStencilState(depth_.Get(),0);
    context_->OMSetBlendState(nullptr,nullptr,0xffffffff);
    const D3D11_VIEWPORT viewport{0,0,static_cast<float>(width_),static_cast<float>(height_),0,1};
    context_->RSSetViewports(1,&viewport);context_->RSSetState(raster_.Get());
    context_->IASetInputLayout(nullptr);context_->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    context_->VSSetShader(fullVertex_.Get(),nullptr,0);context_->PSSetShader(decodePixel_.Get(),nullptr,0);
    auto* view=sourceView_.Get();auto* sampler=point_.Get();
    context_->PSSetShaderResources(0,1,&view);context_->PSSetSamplers(0,1,&sampler);
    draw_(context_.Get(),3,0);
    context_->OMSetRenderTargets(0,nullptr,nullptr);view=nullptr;context_->PSSetShaderResources(0,1,&view);
    context_->GenerateMips(imageView_.Get());
    context_->SwapDeviceContextState(previous.Get(),nullptr);
    updated_=SUCCEEDED(device_->GetDeviceRemovedReason());return updated_;
}
bool VirtualScreen::Draw(ID3D11RenderTargetView* target,const std::array<XrVector4f,4>& corners) {
    if (!Ready() || !updated_ || !target) return false;
    ComPtr<ID3D11Device> targetDevice;target->GetDevice(&targetDevice);
    D3D11_RENDER_TARGET_VIEW_DESC view{};target->GetDesc(&view);
    ComPtr<ID3D11Resource> resource;target->GetResource(&resource);
    ComPtr<ID3D11Texture2D> output;D3D11_TEXTURE2D_DESC dest{};
    if (targetDevice!=device_ || FAILED(resource.As(&output))) return false;
    output->GetDesc(&dest);
    if (!dest.Width || !dest.Height || dest.Width>8192 || dest.Height>8192 || dest.ArraySize!=1 || dest.MipLevels!=1 || dest.SampleDesc.Count!=1 ||
        view.ViewDimension!=D3D11_RTV_DIMENSION_TEXTURE2D || view.Texture2D.MipSlice!=0 ||
        (view.Format!=DXGI_FORMAT_R8G8B8A8_UNORM_SRGB && view.Format!=DXGI_FORMAT_B8G8R8A8_UNORM_SRGB)) return false;
    ComPtr<ID3DDeviceContextState> previous;context_->SwapDeviceContextState(state_.Get(),&previous);
    const float black[4]{0,0,0,1};context_->ClearRenderTargetView(target,black);
    context_->UpdateSubresource(corners_.Get(),0,nullptr,corners.data(),0,0);
    context_->OMSetRenderTargets(1,&target,nullptr);context_->OMSetDepthStencilState(depth_.Get(),0);
    context_->OMSetBlendState(nullptr,nullptr,0xffffffff);
    const D3D11_VIEWPORT viewport{0,0,static_cast<float>(dest.Width),static_cast<float>(dest.Height),0,1};
    context_->RSSetViewports(1,&viewport);context_->RSSetState(raster_.Get());
    context_->IASetInputLayout(nullptr);context_->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    auto* buffer=corners_.Get();auto* image=imageView_.Get();auto* sampler=anisotropic_.Get();
    context_->VSSetShader(quadVertex_.Get(),nullptr,0);context_->VSSetConstantBuffers(0,1,&buffer);
    context_->PSSetShader(quadPixel_.Get(),nullptr,0);context_->PSSetShaderResources(0,1,&image);context_->PSSetSamplers(0,1,&sampler);
    draw_(context_.Get(),4,0);
    context_->OMSetRenderTargets(0,nullptr,nullptr);image=nullptr;context_->PSSetShaderResources(0,1,&image);
    context_->SwapDeviceContextState(previous.Get(),nullptr);
    return SUCCEEDED(device_->GetDeviceRemovedReason());
}
}
