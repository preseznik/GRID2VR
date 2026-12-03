#include "video_record.h"
#include "video_record_model.h"
#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <atomic>
#include <condition_variable>
#include <cstring>
#include <deque>
#include <fstream>
#include <iomanip>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace grid2vr::videorecord {
namespace {
constexpr unsigned kRing=4,kLag=2,kBuffers=8;

struct Pending { unsigned slot;unsigned count;uint64_t frame;double ms; };
struct Ready { unsigned buffer;unsigned count; };

struct Recorder {
    Request request;
    std::filesystem::path output;
    HANDLE pipe=INVALID_HANDLE_VALUE;
    std::thread writer;
    std::atomic<bool> connected{},failed{},released{};
    std::mutex mutex;std::condition_variable wake;
    std::deque<Ready> queue;std::vector<unsigned> free;bool closing{};
    std::vector<std::vector<uint8_t>> buffers;
    ComPtr<ID3D11Device> device;ComPtr<ID3D11DeviceContext> context;
    ComPtr<ID3D11Texture2D> resolve;ComPtr<ID3D11Texture2D> ring[kRing];
    unsigned nextSlot{};std::deque<Pending> inflight;
    D3D11_TEXTURE2D_DESC desc{};
    Cadence cadence{60,0};
    std::ofstream log,frames;
    uint64_t firstFrame{},lastFrame{},presents{},repeated{},dropped{};
    unsigned rowBytes{};
};

Recorder* active{};
bool rearmBlocked{};
uint64_t lastPoll{~0ull};
bool requestPresent{};
bool hideHud{};

double NowMs() {
    LARGE_INTEGER now{},frequency{};QueryPerformanceCounter(&now);QueryPerformanceFrequency(&frequency);
    return 1000.0*double(now.QuadPart)/double(frequency.QuadPart);
}

void WriterLoop(Recorder* r) {
    // Blocks until ffmpeg opens the pipe; Stop() unblocks it by connecting itself.
    const BOOL ok=ConnectNamedPipe(r->pipe,nullptr);
    if (!ok && GetLastError()!=ERROR_PIPE_CONNECTED) { r->failed=true;return; }
    if (r->released) return;
    r->connected=true;
    for (;;) {
        Ready item{};
        {
            std::unique_lock lock(r->mutex);
            r->wake.wait(lock,[&] { return !r->queue.empty() || r->closing; });
            if (r->queue.empty()) break;
            item=r->queue.front();r->queue.pop_front();
        }
        const auto& data=r->buffers[item.buffer];
        for (unsigned i=0;i<item.count && !r->failed;++i) {
            size_t done{};
            while (done<data.size()) {
                DWORD written{};
                const DWORD chunk=static_cast<DWORD>(std::min<size_t>(data.size()-done,1u<<24));
                if (!WriteFile(r->pipe,data.data()+done,chunk,&written,nullptr) || !written) { r->failed=true;break; }
                done+=written;
            }
        }
        std::lock_guard lock(r->mutex);r->free.push_back(item.buffer);
    }
    FlushFileBuffers(r->pipe);
}

void Drain(Recorder* r,bool all) {
    while (r->inflight.size()>(all?0u:kLag-1)) {
        const auto pending=r->inflight.front();r->inflight.pop_front();
        unsigned buffer=~0u;
        {
            std::lock_guard lock(r->mutex);
            if (!r->free.empty()) { buffer=r->free.back();r->free.pop_back(); }
        }
        if (buffer==~0u || !r->connected || r->failed) { r->dropped+=pending.count;continue; }
        D3D11_MAPPED_SUBRESOURCE mapped{};
        if (FAILED(r->context->Map(r->ring[pending.slot].Get(),0,D3D11_MAP_READ,0,&mapped))) {
            r->dropped+=pending.count;std::lock_guard lock(r->mutex);r->free.push_back(buffer);continue;
        }
        auto& data=r->buffers[buffer];
        for (UINT y=0;y<r->desc.Height;++y)
            memcpy(data.data()+size_t(y)*r->rowBytes,static_cast<const uint8_t*>(mapped.pData)+size_t(y)*mapped.RowPitch,r->rowBytes);
        r->context->Unmap(r->ring[pending.slot].Get(),0);
        if (pending.count>1) r->repeated+=pending.count-1;
        if (r->frames && r->frames.tellp()<4*1024*1024) r->frames << std::fixed << std::setprecision(3) << pending.frame << ',' << pending.count << ',' << pending.ms << '\n';
        {
            std::lock_guard lock(r->mutex);r->queue.push_back({buffer,pending.count});
        }
        r->wake.notify_one();
    }
}

void Finish(Recorder* r,const char* reason) {
    if (r->context) Drain(r,true);
    {
        std::lock_guard lock(r->mutex);r->closing=true;
    }
    r->wake.notify_one();
    if (!r->connected) {
        // Release a writer still waiting for a reader.
        r->released=true;
        HANDLE self=CreateFileW((L"\\\\.\\pipe\\"+std::wstring(r->request.pipe.begin(),r->request.pipe.end())).c_str(),GENERIC_READ,0,nullptr,OPEN_EXISTING,0,nullptr);
        if (self!=INVALID_HANDLE_VALUE) CloseHandle(self);
    }
    if (r->writer.joinable()) r->writer.join();
    if (r->pipe!=INVALID_HANDLE_VALUE) { DisconnectNamedPipe(r->pipe);CloseHandle(r->pipe); }
    r->log << "stop reason=" << reason << " game_frames=" << r->firstFrame << '-' << r->lastFrame << " presents=" << r->presents
           << " output_frames=" << r->cadence.Emitted() << " repeated=" << r->repeated << " dropped=" << r->dropped
           << " connected=" << r->connected.load() << " write_failed=" << r->failed.load() << '\n';
    r->log.flush();
}

Recorder* Start(IDXGISwapChain* chain,uint64_t frame,const std::filesystem::path& output) {
    std::ifstream in(output/L"video-record.request");
    Request request;
    std::ofstream log(output/L"video-record.log",std::ios::app);
    if (!in || !ParseRequest(in,request)) { log << "refused request frame=" << frame << '\n';return nullptr; }
    ComPtr<ID3D11Texture2D> back;
    if (FAILED(chain->GetBuffer(0,IID_PPV_ARGS(&back)))) { log << "refused no_backbuffer\n";return nullptr; }
    D3D11_TEXTURE2D_DESC desc{};back->GetDesc(&desc);
    const char* format=nullptr;
    switch (desc.Format) {
    case DXGI_FORMAT_B8G8R8A8_UNORM: case DXGI_FORMAT_B8G8R8A8_UNORM_SRGB: format="bgra";break;
    case DXGI_FORMAT_R8G8B8A8_UNORM: case DXGI_FORMAT_R8G8B8A8_UNORM_SRGB: format="rgba";break;
    // R in bits 0-9, G 10-19, B 20-29, 2 unused high bits: ffmpeg's x2bgr10le.
    case DXGI_FORMAT_R10G10B10A2_UNORM: format="x2bgr10le";break;
    default: log << "refused format=" << desc.Format << '\n';return nullptr;
    }
    if (desc.ArraySize!=1 || desc.Width>7680 || desc.Height>4320) { log << "refused shape\n";return nullptr; }
    auto r=new Recorder;
    r->request=request;r->output=output;r->log=std::move(log);r->desc=desc;r->rowBytes=desc.Width*4;
    back->GetDevice(&r->device);r->device->GetImmediateContext(&r->context);
    D3D11_TEXTURE2D_DESC copy=desc;copy.SampleDesc={1,0};copy.MipLevels=1;copy.BindFlags=0;copy.MiscFlags=0;
    bool ok=true;
    if (desc.SampleDesc.Count>1) { copy.Usage=D3D11_USAGE_DEFAULT;ok=SUCCEEDED(r->device->CreateTexture2D(&copy,nullptr,&r->resolve)); }
    copy.Usage=D3D11_USAGE_STAGING;copy.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
    for (auto& slot:r->ring) ok=ok && SUCCEEDED(r->device->CreateTexture2D(&copy,nullptr,&slot));
    if (!ok) { r->log << "refused staging_allocation\n";delete r;return nullptr; }
    r->buffers.assign(kBuffers,std::vector<uint8_t>(size_t(r->rowBytes)*desc.Height));
    for (unsigned i=0;i<kBuffers;++i) r->free.push_back(i);
    const std::wstring name=L"\\\\.\\pipe\\"+std::wstring(request.pipe.begin(),request.pipe.end());
    r->pipe=CreateNamedPipeW(name.c_str(),PIPE_ACCESS_OUTBOUND|FILE_FLAG_FIRST_PIPE_INSTANCE,PIPE_TYPE_BYTE|PIPE_WAIT|PIPE_REJECT_REMOTE_CLIENTS,1,64u<<20,0,0,nullptr);
    if (r->pipe==INVALID_HANDLE_VALUE) { r->log << "refused pipe error=" << GetLastError() << '\n';delete r;return nullptr; }
    r->cadence=Cadence(request.fps,uint64_t(request.fps)*request.maxSeconds);
    r->frames.open(output/(L"video-record-frames-"+std::to_wstring(frame)+L".csv"),std::ios::trunc);
    r->frames << "game_frame,output_frames,present_ms\n";
    {
        std::ofstream info(output/L"video-record.json",std::ios::trunc);
        info << "{\"pipe\":\"" << request.pipe << "\",\"width\":" << desc.Width << ",\"height\":" << desc.Height
             << ",\"pixelFormat\":\"" << format << "\",\"fps\":" << request.fps << ",\"maxSeconds\":" << request.maxSeconds
             << ",\"samples\":" << desc.SampleDesc.Count << ",\"frame\":" << frame << "}\n";
    }
    r->log << "start frame=" << frame << " pipe=" << request.pipe << " size=" << desc.Width << 'x' << desc.Height
           << " format=" << format << " samples=" << desc.SampleDesc.Count << " fps=" << request.fps << " max_seconds=" << request.maxSeconds << '\n';
    r->log.flush();
    r->writer=std::thread(WriterLoop,r);
    return r;
}
}

bool HideHud() { return hideHud; }

void Stop(const char* reason) {
    if (!active) return;
    Finish(active,reason);delete active;active=nullptr;
    // A resized swapchain (load, mode change) restarts with the same request as a
    // new segment; any other end waits for the request to be removed first.
    const std::string why=reason;
    rearmBlocked=why!="swapchain_change" && why!="backbuffer_changed";
}

void Present(IDXGISwapChain* chain,uint64_t frame,const std::filesystem::path& output) {
    if (frame/15!=lastPoll) {
        lastPoll=frame/15;
        std::error_code ignored;requestPresent=std::filesystem::is_regular_file(output/L"video-record.request",ignored);
        const bool hide=std::filesystem::is_regular_file(output/L"hide-hud.request",ignored);
        if (hide!=hideHud) { std::ofstream(output/L"video-record.log",std::ios::app) << "hide_hud=" << hide << " frame=" << frame << "\n";hideHud=hide; }
        if (!requestPresent) rearmBlocked=false;
    }
    if (!active) {
        if (!requestPresent || rearmBlocked) return;
        active=Start(chain,frame,output);
        if (!active) { rearmBlocked=true;return; }
    }
    auto* r=active;
    if (!requestPresent) { Stop("request_removed");return; }
    if (r->failed) { Stop(r->connected?"write_failed":"connect_failed");return; }
    if (!r->connected) return; // The constant-rate clock starts with the reader.
    ComPtr<ID3D11Texture2D> back;
    if (FAILED(chain->GetBuffer(0,IID_PPV_ARGS(&back)))) { Stop("no_backbuffer");return; }
    D3D11_TEXTURE2D_DESC desc{};back->GetDesc(&desc);
    if (desc.Width!=r->desc.Width || desc.Height!=r->desc.Height || desc.Format!=r->desc.Format) { Stop("backbuffer_changed");return; }
    const double ms=NowMs();
    const unsigned count=r->cadence.Present(ms);
    if (!r->presents) r->firstFrame=frame;
    ++r->presents;r->lastFrame=frame;
    if (count) {
        const unsigned slot=r->nextSlot++%kRing;
        if (r->resolve) { r->context->ResolveSubresource(r->resolve.Get(),0,back.Get(),0,desc.Format);r->context->CopyResource(r->ring[slot].Get(),r->resolve.Get()); }
        else r->context->CopyResource(r->ring[slot].Get(),back.Get());
        r->inflight.push_back({slot,count,frame,ms});
        Drain(r,false);
    }
    // Periodic counters survive a game that exits mid-recording.
    if (r->presents%6000==0)
        r->log << "progress presents=" << r->presents << " output_frames=" << r->cadence.Emitted() << " repeated=" << r->repeated
               << " dropped=" << r->dropped << " game_frame=" << frame << "\n" << std::flush;
    if (r->cadence.Finished()) Stop("max_seconds");
}
}
