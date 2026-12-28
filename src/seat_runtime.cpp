#include "seat_runtime.h"
#include "seat_camera_host.h"
#include "seat_hat_watch.h"
#include "seat_input_filter.h"
#include "seat_input_policy.h"
#include "seat_open_watch.h"
#include "seat_panel.h"
#include "seat_presenter.h"
#include "game_executable.h"
#include "race_pause.h"
#include "screen_ui_projection.h"
#include <atomic>
#include <fstream>
#include <iomanip>
#include <mutex>
#include <sstream>

namespace grid2vr::seat {
namespace {
bool Key(unsigned key){return (GetAsyncKeyState(static_cast<int>(key))&0x8000)!=0;}
using ReadPad=DWORD (WINAPI*)(DWORD,XINPUT_STATE*);
struct State {
    State(uintptr_t image,std::filesystem::path folder,SessionRequest settings,std::string digest,OpenInputs inputs,void (*logger)(const char*,...))
        :base(image),output(std::move(folder)),request(settings),committed(request,std::move(digest)),opener(std::move(inputs)),openLabel(OpenLabel(opener)),input(Key,opener),log(logger){}
    uintptr_t base{};
    std::filesystem::path output;
    SessionRequest request;
    CommitBuffer committed;
    Menu menu;
    const OpenInputs opener;
    const std::wstring openLabel;
    OpenWatch<> openWatch;
    HatWatch<> hatWatch;
    InputPolicy input;
    CameraHost camera;
    racepause::Host pause;
    PanelImage panel;
    SeatPresenter presenter;
    Microsoft::WRL::ComPtr<ID3D11Device> device;
    HWND window{};
    DWORD thread{};
    ReadPad readPad{};
    void (*log)(const char*,...){};
    seatinput::Filters filters;
    bool enabled{},failed{},stopped{},windowReady{},xrReady{},sideways{},graphicsReady{},saveFailed{};
    uint64_t frames{},openings{},saves{},hudSaves{};
    HudPlacement hudSaved;      // The placement this session last started from or stored.
    std::string hudDigest;      // Of vr-hud.request; empty without the HUD page.
    // Lab sessions only (seat-panel-lab.request): numbered panel actions from a file, for
    // tests without keyboard input.
    bool lab{};unsigned labStep{},labHeld{},labFrames{};
    const char* reason="prepared";
    std::string signature;
};
std::atomic<State*> state;
std::once_flag prepared;
bool Plain(const std::filesystem::path& path) {
    if(!path.is_absolute())return false;
    for(auto part=path;!part.empty();part=part.parent_path()) {
        const auto flags=GetFileAttributesW(part.c_str());
        if(flags!=INVALID_FILE_ATTRIBUTES && (flags&FILE_ATTRIBUTE_REPARSE_POINT))return false;
        if(part==part.parent_path())break;
    }
    return true;
}
bool WriteText(State& s,const wchar_t* name,const std::string& text) {
    if(text.empty() || text.size()>8192)return false;
    const auto target=s.output/name,temporary=s.output/(std::wstring(name)+L".tmp");
    if(!Plain(temporary) || !Plain(target))return false;
    const auto file=CreateFileW(temporary.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(file==INVALID_HANDLE_VALUE)return false;
    DWORD written{};
    const bool valid=WriteFile(file,text.data(),static_cast<DWORD>(text.size()),&written,nullptr) && written==text.size() && FlushFileBuffers(file);
    CloseHandle(file);
    if(!valid || !MoveFileExW(temporary.c_str(),target.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(temporary.c_str());return false;
    }
    return true;
}
bool WriteCommit(State& s) {return WriteText(s,L"seat-menu.commit",s.committed.Text());}
bool WriteHud(State& s,const HudPlacement& hud) {
    return hud.Valid() && WriteText(s,L"seat-hud.commit","grid2vr-hud-commit-v1 "+s.hudDigest+" "+std::to_string(hud.distance)+" "+
        std::to_string(hud.size)+" "+std::to_string(hud.height)+" "+std::to_string(hud.right)+"\n");
}
void Receipt(State& s,bool force=false) {
    const auto p=s.menu.Current();const auto h=s.menu.Hud();
    std::ostringstream key;key<<s.reason<<' '<<s.camera.Reason()<<' '<<s.menu.Car()<<' '<<s.menu.Opened()<<' '<<p.height<<' '<<p.forward<<' '<<p.right<<' '<<s.menu.Fov()<<' '<<s.saves
        <<' '<<s.menu.HudPage()<<' '<<h.distance<<' '<<h.size<<' '<<h.height<<' '<<h.right<<' '<<s.hudSaves<<' '<<s.pause.Reason();
    if(!force && s.signature==key.str() && s.frames%120)return;
    s.signature=key.str();
    std::ofstream file(s.output/L"seat-menu.json",std::ios::trunc);
    const auto filtered=s.input.Filtered();
    file<<std::boolalpha<<"{\"schema\":1,\"requested\":true,\"enabled\":"<<s.enabled<<",\"failed\":"<<s.failed<<",\"stopped\":"<<s.stopped
        <<",\"reason\":"<<std::quoted(s.reason)<<",\"camera\":"<<std::quoted(s.camera.Reason())
        <<",\"desktop\":"<<s.request.desktop<<",\"positions\":"<<s.request.positions<<",\"open\":"<<s.menu.Opened()
        <<",\"car\":"<<std::quoted(s.menu.Car()>=0?CarCode(static_cast<size_t>(s.menu.Car())):"")
        <<",\"height\":"<<p.height<<",\"forward\":"<<p.forward<<",\"right\":"<<p.right<<",\"fov\":"<<s.menu.Fov()
        <<",\"frames\":"<<s.frames<<",\"openings\":"<<s.openings<<",\"saves\":"<<s.saves<<",\"saveFailed\":"<<s.saveFailed
        <<",\"hud\":{\"enabled\":"<<s.menu.HudEnabled()<<",\"page\":"<<s.menu.HudPage()<<",\"distanceMetres\":"<<h.distance*.5<<",\"sizePercent\":"<<h.size
        <<",\"heightDegrees\":"<<h.height<<",\"rightDegrees\":"<<h.right<<",\"saves\":"<<s.hudSaves
        <<"},\"racePause\":{\"reason\":"<<std::quoted(s.pause.Reason())<<",\"held\":"<<s.pause.Held()<<",\"viewMoves\":"<<s.camera.PausedMoves()
        <<",\"pauses\":"<<s.pause.Pauses()<<",\"resumes\":"<<s.pause.Resumes()<<"},\"lab\":"<<s.lab
        <<",\"input\":{\"keyboard\":"<<s.filters.keyboard<<",\"directInput\":"<<s.filters.directInput<<",\"xinput\":"<<s.filters.xinput<<",\"window\":"<<s.windowReady
        <<"},\"opener\":{\"key\":"<<s.opener.key<<",\"buttons\":[";
    const auto reading=s.openWatch.Status();
    for(size_t i=0;i<s.opener.buttons.size();++i)file<<(i?",":"")<<"{\"input\":"<<std::quoted(s.opener.buttons[i].binding.input)<<",\"status\":"<<std::quoted(i<reading.size()?reading[i]:"not_read")<<'}';
    file<<"]},\"hats\":{\"lists\":"<<s.hatWatch.Lists()<<",\"devices\":[";
    const auto hats=s.hatWatch.Status();
    for(size_t i=0;i<hats.size();++i)file<<(i?",":"")<<std::quoted(hats[i]);
    file<<"]},\"blockedKeyReads\":"<<filtered[0]<<",\"blockedPadReads\":"<<filtered[1]
        <<",\"xrPanelReady\":"<<s.xrReady<<",\"gameArchiveWrites\":0,\"saveGameWrites\":0,\"headsetValidated\":false}\n";
}
bool Initialize(State& s,IDXGISwapChain* chain,NativeEyeDraw draw) {
    s.thread=GetCurrentThreadId();
    if(!draw || !s.camera.Initialize(s.base,s.request)) {s.reason="camera_host_guard";return false;}
    DXGI_SWAP_CHAIN_DESC desc{};
    if(FAILED(chain->GetDesc(&desc)) || !desc.OutputWindow || FAILED(chain->GetDevice(IID_PPV_ARGS(&s.device)))) {s.reason="swapchain_unavailable";return false;}
    s.window=desc.OutputWindow;
    seatinput::Policy policy;
    policy.blocksKey=[&s](unsigned key){return s.input.BlocksKey(key);};
    policy.filterXbox=[&s](unsigned slot,WORD& buttons){s.input.FilterXbox(slot,buttons);};
    policy.blocksButton=[&s](const GUID& device,unsigned button,bool pressed){return s.input.BlocksButton(device,button,pressed);};
    policy.blocksHat=[&s](const GUID& device,unsigned hat,DWORD angle){return s.input.BlocksHat(device,hat,angle);};
    seatinput::Install(std::move(policy),s.log);s.filters=seatinput::Installed();
    s.windowReady=seatinput::AttachWindow(s.window);
    if(!s.filters.keyboard || !s.windowReady) {s.reason="input_filter_unavailable";return false;}
    s.graphicsReady=s.presenter.Initialize(s.device.Get(),draw);
    if(!s.graphicsReady) {s.reason="panel_presenter_unavailable";return false;}
    if(s.filters.xinput)if(auto library=GetModuleHandleW(L"xinput1_3.dll"))s.readPad=reinterpret_cast<ReadPad>(GetProcAddress(library,"XInputGetState"));
    // Without the pause the panel works as before, over a running race.
    if(!s.pause.Initialize(s.base) && s.log)s.log("seat panel race pause off reason=%s",s.pause.Reason());
    s.openWatch.Start(s.opener.buttons);
    // Hats move nothing when they cannot be kept from the game.
    if(s.filters.directInput)s.hatWatch.Start(s.opener.buttons);
    s.enabled=true;s.reason="waiting_for_local_cockpit";return true;
}
unsigned LabHeld(State& s) {
    if(!s.lab)return 0;
    if(s.labFrames)return --s.labFrames>3?s.labHeld:0; // Held for a few frames, then released.
    if(s.frames%10)return 0;
    std::ifstream file(s.output/L"seat-panel-lab.txt");unsigned step{};std::string name;
    if(!(file>>step) || step!=s.labStep+1)return 0;
    constexpr std::pair<const char*,unsigned> names[]{{"open",Open},{"save",Save},{"cancel",Cancel},{"up",Up},{"down",Down},{"back",Back},{"forward",Forward},
        {"left",Left},{"right",Right},{"larger",Wider},{"smaller",Narrower},{"page",SwitchPage},{"reset",Reset}};
    s.labHeld=0;while(file>>name)for(const auto& [text,bit]:names)if(name==text)s.labHeld|=bit;
    s.labStep=step;s.labFrames=7;if(s.log)s.log("seat panel lab step=%u held=%u",step,s.labHeld);
    return s.labHeld;
}
unsigned Held(State& s) {
    bool keyboardSide{};auto held=KeyboardHeld(Key,keyboardSide,s.opener.key);bool side=keyboardSide;
    std::array<WORD,4> buttons{};
    if(s.readPad)for(unsigned slot=0;slot<buttons.size();++slot) {
        XINPUT_STATE pad{};if(s.readPad(slot,&pad)==ERROR_SUCCESS)buttons[slot]=pad.Gamepad.wButtons;
        side=side || (buttons[slot]&XINPUT_GAMEPAD_X)!=0;
    }
    if(side && !keyboardSide) {
        if(held&Back){held=(held&~Back)|Left;}
        if(held&Forward){held=(held&~Forward)|Right;}
    }
    for(auto value:buttons){bool ignored{};held|=XboxHeld(static_cast<WORD>(value|(side?XINPUT_GAMEPAD_X:0)),ignored);}
    held|=HatHeld(s.hatWatch.Held(),side);
    if(s.openWatch.Held())held|=Open;
    s.sideways=side;return held;
}
bool Foreground(State& s) {
    const auto window=GetForegroundWindow();DWORD process{};
    return window && GetWindowThreadProcessId(window,&process) && process==GetCurrentProcessId() && GetAncestor(window,GA_ROOT)==GetAncestor(s.window,GA_ROOT) && !IsIconic(s.window);
}
void DrawDesktop(State& s,IDXGISwapChain* chain,ID3D11Texture2D* image) {
    Microsoft::WRL::ComPtr<ID3D11Texture2D> back;
    if(FAILED(chain->GetBuffer(0,IID_PPV_ARGS(&back))))throw std::runtime_error("backbuffer");
    D3D11_TEXTURE2D_DESC desc{};back->GetDesc(&desc);
    Microsoft::WRL::ComPtr<ID3D11RenderTargetView> target;
    if(FAILED(s.device->CreateRenderTargetView(back.Get(),nullptr,&target)))throw std::runtime_error("panel_target");
    const unsigned height=desc.Height*3/5,width=height*3/4;
    if(!s.presenter.DrawRegion(image,target.Get(),desc.Height/20,(desc.Height-height)/2,width,height,SeatPresenter::Mode::Composite))throw std::runtime_error("panel_draw");
}
}
void Prepare(uintptr_t base,const std::filesystem::path& output,void (*log)(const char*,...)) noexcept {
    try {std::call_once(prepared,[&] {
        const auto path=output/L"seat-menu.request";
        if(!Plain(path) || !std::filesystem::is_regular_file(path) || !std::filesystem::is_regular_file(output/L"runtime-session.request"))return;
        std::array<char,8193> bytes{};std::ifstream input(path,std::ios::binary);input.read(bytes.data(),bytes.size());
        const auto length=static_cast<size_t>(input.gcount());SessionRequest request;
        if(!ParseSession(std::string_view(bytes.data(),length),request))return;
        const bool xr=std::filesystem::is_regular_file(output/L"xr-session.request"),projection=std::filesystem::is_regular_file(output/L"xr-projection.request");
        if(request.desktop?(xr || projection):(!xr || !projection))return;
        const auto digest=gameexe::Digest(reinterpret_cast<const unsigned char*>(bytes.data()),static_cast<ULONG>(length));
        if(digest.size()!=64)return;
        // Without a choice of the player, or with one this build does not know, Tab opens the panel.
        OpenInputs opener;
        const auto choice=output/L"seat-panel-input.request";
        if(Plain(choice) && std::filesystem::is_regular_file(choice)) {
            std::array<char,4097> text{};std::ifstream chosen(choice,std::ios::binary);chosen.read(text.data(),text.size());
            if(!ParseOpenInputs(std::string_view(text.data(),static_cast<size_t>(chosen.gcount())),opener) && log)log("seat panel input refused; Tab opens the panel");
        }
        auto* next=new State(base,output,request,digest,std::move(opener),log);
        next->lab=std::filesystem::is_regular_file(output/L"seat-panel-lab.request");
        if(!request.desktop) {
            std::ifstream hud(output/L"vr-hud.request",std::ios::binary);std::array<char,129> text{};hud.read(text.data(),text.size());
            const auto size=static_cast<size_t>(hud.gcount());ScreenUiOptions options;
            std::istringstream parsed(std::string(text.data(),size));
            if(size && size<text.size() && ReadScreenUiOptions(parsed,options)) {
                next->hudDigest=gameexe::Digest(reinterpret_cast<const unsigned char*>(text.data()),static_cast<ULONG>(size));
                next->hudSaved=options.Placement();if(next->hudDigest.size()==64)next->menu.EnableHud(next->hudSaved);
            }
        }
        state.store(next);Receipt(*next,true);
    });}catch(...){ }
}
void Present(IDXGISwapChain* chain,NativeEyeDraw draw) noexcept {
    auto* s=state.load();if(!s || s->stopped || s->failed || !chain)return;
    try {
        if(!s->thread && !Initialize(*s,chain,draw)) {s->failed=true;s->input.Stop();Receipt(*s,true);return;}
        if(s->thread!=GetCurrentThreadId())return;
        ++s->frames;const bool focused=Foreground(*s),front=s->lab || focused,wasOpen=s->menu.Opened();
        // The test file works in the background, where other windows' keys are not for the panel.
        const auto held=(front && !focused?0u:Held(*s))|LabHeld(*s);const auto now=GetTickCount64();
        const bool ready=s->graphicsReady && (s->request.desktop || s->xrReady);
        const bool camera=s->camera.Update([&](size_t car,bool changed) {
            if(changed) {s->menu.TakeCommit();s->menu.Select(static_cast<int>(car),s->committed.Saved(car),s->committed.Fov(),s->request.desktop,s->request.positions);}
            s->menu.Tick(held,now,front,true,ready);
            return CameraSettings{car,s->request.positions?s->menu.Current():Position{},s->request.desktop?s->menu.Fov():0,s->request.desktop,s->request.hideDriver};
        },s->pause.Held());
        if(!camera) {s->menu.Deactivate();s->menu.TakeCommit();}
        bool attempted=false,refused=false;
        if(camera)if(const auto commit=s->menu.TakeCommit()) {
            const auto previous=s->committed;attempted=true;
            if(!s->committed.Save(*commit) || !WriteCommit(*s)) {
                s->committed=previous;s->menu.RejectSave(previous.Saved(static_cast<size_t>(commit->car)),previous.Fov());refused=true;
            } else ++s->saves;
        }
        if(const auto hud=s->menu.TakeHudCommit()) {
            attempted=true;
            if(WriteHud(*s,*hud)) {s->hudSaved=*hud;++s->hudSaves;}
            else {s->menu.RejectHudSave(s->hudSaved);refused=true;}
        }
        if(attempted)s->saveFailed=refused;
        // The HUD follows the page as it moves; both eyes take it from the next frame.
        if(s->menu.HudEnabled() && (liveHudPlacement.Get() || s->menu.Hud()!=s->hudSaved || s->hudSaves))liveHudPlacement.Set(s->menu.Hud());
        // The race stands still while the panel is open. Only the message is sent here.
        s->pause.Update(s->menu.Opened());
        s->input.Set(camera && ready && front,s->menu.Opened(),s->request.desktop,s->pause.Held());
        s->openWatch.Watch(camera && ready && focused);
        const bool hats=s->menu.Opened() && s->filters.directInput;
        s->hatWatch.Watch(hats);drivingcontrols::hatsTaken=hats;
        if(s->menu.Opened() && !wasOpen)++s->openings;
        if(s->menu.Opened()) {
            const auto name=CarLabel(static_cast<size_t>(s->menu.Car()));
            auto* image=s->panel.Render(s->device.Get(),name,s->menu,s->sideways,s->openLabel,s->saveFailed?L"Save failed; Enter retries, Esc cancels":L"");
            if(!image)throw std::runtime_error("panel_image");
            if(s->request.desktop)DrawDesktop(*s,chain,image);
        }
        s->reason=s->saveFailed?"seat_save_failed":camera?"local_cockpit_ready":"waiting_for_local_cockpit";Receipt(*s);
    }catch(...) {s->failed=true;s->reason="seat_runtime_failed";s->menu.Deactivate();s->pause.Update(false);s->openWatch.Watch(false);s->hatWatch.Watch(false);drivingcontrols::hatsTaken=false;s->input.Stop();Receipt(*s,true);}
}
void Stop() noexcept {
    auto* s=state.load();if(!s || s->stopped)return;
    try {s->menu.Deactivate();drivingcontrols::hatsTaken=false;s->openWatch.Stop();s->hatWatch.Stop();s->input.Stop();seatinput::Stop();s->camera.Stop();s->enabled=false;s->stopped=true;s->reason="stopped";Receipt(*s,true);}catch(...){ }
}
bool Requested(){return state.load()!=nullptr;}
bool Opened(){const auto* s=state.load();return s && s->enabled && !s->failed && !s->stopped && s->menu.Opened();}
uint64_t Opening(){const auto* s=state.load();return s?s->openings:0;}
ID3D11Texture2D* Texture() {
    auto* s=state.load();if(!Opened() || s->thread!=GetCurrentThreadId())return nullptr;
    return s->panel.Render(s->device.Get(),CarLabel(static_cast<size_t>(s->menu.Car())),s->menu,s->sideways,s->openLabel,s->saveFailed?L"Save failed; Enter retries, Esc cancels":L"");
}
void XrPanelReady(bool ready){if(auto* s=state.load())s->xrReady=ready;}
}
