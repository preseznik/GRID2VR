#include "xr_session.h"
#include "frame_timing.h"
#include "tracked_views.h"
#include "xr_adapter.h"
#include <dxgi.h>
#include <algorithm>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <iomanip>
#include <vector>
using Microsoft::WRL::ComPtr;
namespace grid2vr {
namespace {
// Implicit API layers the launcher's loader check named and the player chose to
// disable for GRID2VR (tools/OpenXR-Layers.ps1): one manifest-declared switch per line.
bool ValidLayerSwitch(const std::string& name) {
    const size_t prefix=name.rfind("DISABLE_XR_",0)==0?11:name.rfind("DISABLE_OPENXR_",0)==0?15:0;
    return prefix && name.size()>prefix && name.size()-prefix<=180 && std::all_of(name.begin()+prefix,name.end(),
        [](char c){return (c>='A' && c<='Z') || (c>='a' && c<='z') || (c>='0' && c<='9') || c=='_';});
}
bool ReadLayerSwitches(const std::filesystem::path& path,std::vector<std::wstring>& names) {
    std::error_code error;
    if (!std::filesystem::exists(path,error)) return !error;
    const auto size=std::filesystem::file_size(path,error);
    if (error || !size || size>4096) return false;
    std::ifstream request(path,std::ios::binary);std::string line;
    while (std::getline(request,line)) {
        if (!line.empty() && line.back()=='\r') line.pop_back();
        std::wstring name(line.begin(),line.end());
        if (!ValidLayerSwitch(line) || names.size()==16 || std::any_of(names.begin(),names.end(),
            [&](const std::wstring& other){return !_wcsicmp(other.c_str(),name.c_str());})) return false;
        names.push_back(std::move(name));
    }
    return request.eof() && !names.empty();
}
struct SavedVariable { std::wstring name; std::vector<wchar_t> value; };
bool SaveVariable(const std::wstring& name,SavedVariable& saved) {
    saved.name=name;
    const DWORD length=GetEnvironmentVariableW(name.c_str(),nullptr,0);
    saved.value.assign(length,L'\0');
    return !length || GetEnvironmentVariableW(name.c_str(),saved.value.data(),length);
}
bool RestoreVariable(const SavedVariable& saved) {
    return SetEnvironmentVariableW(saved.name.c_str(),saved.value.empty()?nullptr:saved.value.data())!=FALSE;
}
// Diagnostic only: the xr-sim test runtime's command/state/capture folder.
// Steam starts the game without the session's environment, so the folder is
// passed like the runtime manifest and applied only around xrCreateInstance.
bool ReadXrsimDirectory(const std::filesystem::path& path,std::wstring& folder) {
    folder.clear();std::error_code error;
    if (!std::filesystem::exists(path,error)) return !error;
    const auto size=std::filesystem::file_size(path,error);
    if (error || !size || size>1024) return false;
    std::wifstream request(path);std::wstring line,extra;
    if (!std::getline(request,line)) return false;
    if (!line.empty() && line.back()==L'\r') line.pop_back();
    const std::filesystem::path value(line);
    if (line.empty() || line.size()>200 || !value.is_absolute() || std::getline(request,extra)) return false;
    folder=line;return true;
}
bool ReadDefaultRuntime(const std::filesystem::path& path,bool& selected) {
    selected=false;std::error_code error;
    if (!std::filesystem::exists(path,error)) return !error;
    const auto size=std::filesystem::file_size(path,error);
    if (error || !size || size>16) return false;
    std::ifstream request(path);std::string mode,extra;
    selected=(request>>mode) && mode=="Default" && !(request>>extra);
    return selected;
}
bool LevelScreenAnchor(const XrPosef& head,XrPosef& anchor) {
    std::array<double,4> q{};
    if (!TrackingPosition(head.position) || !TrackingOrientation(head.orientation,q)) return false;
    const auto x=q[0],y=q[1],z=q[2],w=q[3];
    // Project the head's forward axis onto the horizontal plane. Pitch and
    // roll never tilt the screen; the resulting pose is retained in LOCAL.
    double forwardX=-2*(x*z+w*y),forwardZ=-(1-2*(x*x+y*y));
    double length=std::hypot(forwardX,forwardZ);
    if (length<1e-6) {
        // Straight up/down has no forward heading; use the horizontal right
        // axis to choose a stable level heading for this initial placement.
        const double rightX=1-2*(y*y+z*z),rightZ=2*(x*z-w*y);
        forwardX=rightZ;forwardZ=-rightX;length=std::hypot(forwardX,forwardZ);
    }
    if (length<1e-6) return false;
    forwardX/=length;forwardZ/=length;
    const double yaw=std::atan2(-forwardX,-forwardZ);
    anchor={};anchor.orientation.y=static_cast<float>(std::sin(yaw*.5));anchor.orientation.w=static_cast<float>(std::cos(yaw*.5));
    anchor.position={head.position.x+static_cast<float>(2*forwardX),head.position.y,head.position.z+static_cast<float>(2*forwardZ)};
    return TrackingPosition(anchor.position);
}
}
void XrSessionProbe::Log(const char* format,...) {
    char line[1024]{};va_list args;va_start(args,format);
    vsnprintf_s(line,sizeof(line),_TRUNCATE,format,args);va_end(args);
    if (!diagnosticLogging_ && (!strncmp(line,"pose ",5) || !strncmp(line,"fov ",4) ||
        !strncmp(line,"sample ",7) || !strncmp(line,"images submitted=",17) || !strncmp(line,"screen submitted=",17))) return;
    log_<<GetTickCount64()<<" tid="<<GetCurrentThreadId()<<" frame="<<frame_<<' '<<line<<'\n';
    // A runtime worker may fault before Shutdown. Keep normal buffering once frames start.
    if (!frame_) log_.FlushNow();
    else log_.flush();
}
bool XrSessionProbe::Check(XrResult result,const char* operation) {
    const bool frameOperation=!strcmp(operation,"wait_frame") || !strcmp(operation,"begin_frame") ||
        !strcmp(operation,"locate_views") || !strcmp(operation,"locate_head") || !strcmp(operation,"poll_event") ||
        !strncmp(operation,"end_frame_",10);
    if (diagnosticLogging_ || !frameOperation || result!=XR_SUCCESS) Log("xr operation=%s result=%d",operation,result);
    if (result==XR_SUCCESS) return true;
    failed_=true;return false;
}
bool XrSessionProbe::Initialize(ID3D11Device* device,const std::filesystem::path& runtime,const std::filesystem::path& output) {
    if (instance_ || thread_ || !device) return false;
    diagnosticLogging_=!std::filesystem::exists(output/L"runtime-session.request") || std::filesystem::exists(output/L"diagnostic-logging.request");
    thread_=GetCurrentThreadId();log_.open(output/L"openxr-session.log",
        std::filesystem::exists(output/L"runtime-session.request")?sessionLogSegmentBytes:0);
    const bool vdxr=!_wcsicmp(runtime.filename().c_str(),L"virtualdesktop-openxr-32.json");
    const bool steamVr=!_wcsicmp(runtime.filename().c_str(),L"steamxr_win32.json");
    bool defaultRuntime{};
    if (!ReadDefaultRuntime(output/L"xr-default-runtime.request",defaultRuntime) || !log_ || !runtime.is_absolute() ||
        (!vdxr && !steamVr && !defaultRuntime) || _wcsicmp(runtime.extension().c_str(),L".json") || !std::filesystem::is_regular_file(runtime)) {
        failed_=true;Log("session refused reason=runtime_manifest");return false;
    }
    const char* selection=defaultRuntime?"Default":vdxr?"VDXR":"SteamVR";
    Log("startup selected=%s",selection);
    const auto startup=[this](const char* operation,auto function,auto... args) {
        Log("startup begin=%s",operation);
        return Check(function(args...),operation);
    };
    std::vector<std::wstring> layerSwitches;
    if (!ReadLayerSwitches(output/L"xr-layer-bypass.request",layerSwitches)) {
        failed_=true;Log("session refused reason=layer_bypass_request");return false;
    }
    std::wstring xrsimDirectory;
    if (!ReadXrsimDirectory(output/L"xrsim-dir.request",xrsimDirectory) || (!xrsimDirectory.empty() && !defaultRuntime)) {
        failed_=true;Log("session refused reason=xrsim_directory_request");return false;
    }
    // Steam can spawn the AVX process without inheriting launcher variables.
    // Select the loader runtime and layer switches inside this process, then restore their old values.
    std::vector<SavedVariable> saved(layerSwitches.size()+2);
    bool environmentSaved=SaveVariable(L"XR_RUNTIME_JSON",saved[0]) && SaveVariable(L"XRSIM_DIR",saved[1]);
    for (size_t i=0;i<layerSwitches.size();++i) environmentSaved=environmentSaved && SaveVariable(layerSwitches[i],saved[i+2]);
    if (!environmentSaved) {failed_=true;return false;}
    bool environmentSet=SetEnvironmentVariableW(L"XR_RUNTIME_JSON",runtime.c_str())!=FALSE;
    if (!xrsimDirectory.empty()) {
        environmentSet=environmentSet && SetEnvironmentVariableW(L"XRSIM_DIR",xrsimDirectory.c_str());
        Log("xrsim_directory %ls",xrsimDirectory.c_str());
    }
    for (const auto& name:layerSwitches) {
        environmentSet=environmentSet && SetEnvironmentVariableW(name.c_str(),L"1");
        Log("layer_bypass disable=%ls",name.c_str());
    }
    XrResult created=XR_ERROR_INITIALIZATION_FAILED;
    if (environmentSet) {
        const char* extension=XR_KHR_D3D11_ENABLE_EXTENSION_NAME;
        XrInstanceCreateInfo create{XR_TYPE_INSTANCE_CREATE_INFO};
        strcpy_s(create.applicationInfo.applicationName,"GRID2VR game-device session probe");
        create.applicationInfo.apiVersion=XR_MAKE_VERSION(1,0,0);
        create.enabledExtensionCount=1;create.enabledExtensionNames=&extension;
        Log("startup begin=create_instance");
        created=xrCreateInstance(&create,&instance_);
    }
    bool environmentRestored=true;
    for (const auto& variable:saved) environmentRestored=RestoreVariable(variable) && environmentRestored;
    Log("runtime_selection process_only=1 environment_restored=%u",environmentRestored);
    if (!Check(created,"create_instance") || !environmentRestored) {failed_=true;Shutdown();return false;}
    XrInstanceProperties properties{XR_TYPE_INSTANCE_PROPERTIES};
    if (!startup("runtime_properties",xrGetInstanceProperties,instance_,&properties) || !properties.runtimeName[0] ||
        (vdxr && strcmp(properties.runtimeName,"VirtualDesktopXR")!=0) || (steamVr && strncmp(properties.runtimeName,"SteamVR/",8)!=0)) {
        failed_=true;Log("session refused reason=runtime_identity");Shutdown();return false;
    }
    Log("runtime name=%s version=%llu",properties.runtimeName,properties.runtimeVersion);
    // The bounded trace may rotate during driving; retain the selected provider.
    std::ofstream identity(output/L"openxr-runtime.json");
    identity << "{\"schema\":1,\"selected\":\"" << selection
        << "\",\"name\":" << std::quoted(properties.runtimeName)
        << ",\"version\":" << properties.runtimeVersion
        << ",\"manifest\":" << std::quoted(runtime.filename().string())
        << ",\"processOnly\":true,\"environmentRestored\":true}\n";
    identity.close();
    XrSystemGetInfo get{XR_TYPE_SYSTEM_GET_INFO};get.formFactor=XR_FORM_FACTOR_HEAD_MOUNTED_DISPLAY;
    XrSystemId system{};
    PFN_xrGetD3D11GraphicsRequirementsKHR requirementsFn{};
    if (!startup("get_system",xrGetSystem,instance_,&get,&system) ||
        !startup("get_requirements",xrGetInstanceProcAddr,instance_,"xrGetD3D11GraphicsRequirementsKHR",reinterpret_cast<PFN_xrVoidFunction*>(&requirementsFn)) || !requirementsFn) {failed_=true;Shutdown();return false;}
    XrGraphicsRequirementsD3D11KHR requirements{XR_TYPE_GRAPHICS_REQUIREMENTS_D3D11_KHR};
    if (!startup("graphics_requirements",requirementsFn,instance_,system,&requirements)) {Shutdown();return false;}
    ComPtr<IDXGIDevice> dxgi;ComPtr<IDXGIAdapter> adapter;DXGI_ADAPTER_DESC desc{};
    const bool compatible=SUCCEEDED(device->QueryInterface(IID_PPV_ARGS(&dxgi))) &&
        SUCCEEDED(dxgi->GetAdapter(&adapter)) && SUCCEEDED(adapter->GetDesc(&desc)) &&
        RequiredAdapter(requirements.adapterLuid,desc.AdapterLuid) && device->GetFeatureLevel()>=requirements.minFeatureLevel;
    Log("device game=%p compatible=%u luid=%08lx:%08lx required=%08lx:%08lx feature=0x%x minimum=0x%x",
        device,compatible,desc.AdapterLuid.HighPart,desc.AdapterLuid.LowPart,requirements.adapterLuid.HighPart,
        requirements.adapterLuid.LowPart,device->GetFeatureLevel(),requirements.minFeatureLevel);
    if (!compatible) {failed_=true;Shutdown();return false;}
    if (AnyAdapter(requirements.adapterLuid)) Log("runtime names no graphics adapter; using the game's");
    // Unattended fake-VR runs only: a real headset never gets synthetic head motion,
    // and a malformed request refuses the session. User sessions skip this entirely.
    motionEnabled_=motionStarted_=false;
    const auto motionPath=output/L"head-motion.request";
    if (std::filesystem::exists(motionPath)) {
        XrSystemProperties systemProperties{XR_TYPE_SYSTEM_PROPERTIES};
        if (!startup("system_properties",xrGetSystemProperties,instance_,system,&systemProperties)) {failed_=true;Shutdown();return false;}
        Log("system name=%s vendor=%u",systemProperties.systemName,systemProperties.vendorId);
        if (!headmotion::VirtualHeadset(properties.runtimeName,systemProperties.systemName)) {failed_=true;Log("session refused reason=head_motion_requires_virtual_headset");Shutdown();return false;}
        std::ifstream request(motionPath);
        if (std::filesystem::file_size(motionPath)>64 || !headmotion::Read(request,motion_)) {failed_=true;Log("session refused reason=head_motion_request_invalid");Shutdown();return false;}
        motionEnabled_=true;Log("head_motion diagnostic=1 yaw=%.3g pitch=%.3g period=%.3g",motion_.yaw,motion_.pitch,motion_.period);
    }
    uint32_t count{};
    std::array<XrViewConfigurationView,2> views{{{XR_TYPE_VIEW_CONFIGURATION_VIEW},{XR_TYPE_VIEW_CONFIGURATION_VIEW}}};
    if (!startup("stereo_views",xrEnumerateViewConfigurationViews,instance_,system,XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO,2,&count,views.data()) || count!=2) {failed_=true;Shutdown();return false;}
    for (unsigned eye=0;eye<2;++eye) Log("eye index=%u recommended=%ux%u samples=%u",eye,views[eye].recommendedImageRectWidth,views[eye].recommendedImageRectHeight,views[eye].recommendedSwapchainSampleCount);
    const auto resolutionPath=output/L"headset-resolution.request";
    if (std::filesystem::exists(resolutionPath)) {
        std::ifstream request(resolutionPath),scene(output/L"scene-size.request");
        unsigned width{},height{};char extra{};
        const bool valid=std::filesystem::file_size(resolutionPath)<=64 && resolution::Read(request,resolution_) &&
            (scene>>width>>height) && !(scene>>extra) && width==resolution_.SceneWidth() && height==resolution_.SceneHeight();
        if (!valid) {
            failed_=true;Log("session refused reason=headset_resolution_request_invalid");Shutdown();return false;
        }
        // The game was configured before launch for the size the launcher's headset query
        // received. Eye images keep that size whenever the runtime can take it. The game's own
        // recommendation may differ: SteamVR 2.19 can recommend another size to the game than to
        // the query process (per-app resolution, Meta compatibility mode).
        bool matches=true,fits=true;
        for (unsigned eye=0;eye<2;++eye) {
            const auto& view=views[eye];
            matches=matches && view.recommendedImageRectWidth==resolution_.width && view.recommendedImageRectHeight==resolution_.height;
            fits=fits && view.maxImageRectWidth>=resolution_.width && view.maxImageRectHeight>=resolution_.height;
            Log("eye index=%u expected=%ux%u recommended=%ux%u maximum=%ux%u",eye,resolution_.width,resolution_.height,
                view.recommendedImageRectWidth,view.recommendedImageRectHeight,view.maxImageRectWidth,view.maxImageRectHeight);
        }
        if (!fits) {
            failed_=true;Log("session refused reason=headset_resolution_exceeds_runtime_maximum relaunch_required=1");Shutdown();return false;
        }
        Log("headset_resolution verified=1 output=%ux%u scene=%ux%u scale=%u fov=%ux%u runtime_recommendation_matches=%u",
            resolution_.width,resolution_.height,width,height,resolution_.scale,resolution_.fovX,resolution_.fovY,matches);
    }
    std::vector<XrEnvironmentBlendMode> blend;
    if (!startup("blend_count",xrEnumerateEnvironmentBlendModes,instance_,system,XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO,0,&count,nullptr)) {Shutdown();return false;}
    blend.resize(count);
    if (!count || !startup("blend_modes",xrEnumerateEnvironmentBlendModes,instance_,system,XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO,count,&count,blend.data()) ||
        std::find(blend.begin(),blend.end(),XR_ENVIRONMENT_BLEND_MODE_OPAQUE)==blend.end()) {failed_=true;Shutdown();return false;}
    XrGraphicsBindingD3D11KHR binding{XR_TYPE_GRAPHICS_BINDING_D3D11_KHR};binding.device=device;
    XrSessionCreateInfo session{XR_TYPE_SESSION_CREATE_INFO};session.next=&binding;session.systemId=system;
    if (!startup("create_game_session",xrCreateSession,instance_,&session,&session_)) {Shutdown();return false;}
    device_=device;
    XrReferenceSpaceCreateInfo space{XR_TYPE_REFERENCE_SPACE_CREATE_INFO};space.poseInReferenceSpace.orientation.w=1;
    space.referenceSpaceType=XR_REFERENCE_SPACE_TYPE_LOCAL;
    if (!startup("create_local_space",xrCreateReferenceSpace,session_,&space,&local_)) {Shutdown();return false;}
    space.referenceSpaceType=XR_REFERENCE_SPACE_TYPE_VIEW;
    if (!startup("create_head_space",xrCreateReferenceSpace,session_,&space,&head_)) {Shutdown();return false;}
    Log("startup begin=performance_display");
    const bool performance=performance_.Initialize(session_,head_,local_,device,output);
    Log("startup begin=frame_timing performance_display=%u",performance);
    const bool summary=frametiming::Start(device,output,resolution_.width,resolution_.height,resolution_.scale,resolution_.fovX,resolution_.fovY);
    Log("session initialized=1 images_submitted=0 performance_display=%u performance_summary=%u",performance,summary);return true;
}
bool XrSessionProbe::Poll() {
    if (!OnThread() || !instance_ || failed_) return false;
    for (unsigned i=0;i<32;++i) {
        XrEventDataBuffer event{XR_TYPE_EVENT_DATA_BUFFER};const auto result=xrPollEvent(instance_,&event);
        if (result==XR_EVENT_UNAVAILABLE) {
            if(seatReady_)seatReady_(seatPanel_.Enabled() && Focused() && running_ && !failed_);
            return running_;
        }
        if (!Check(result,"poll_event")) return false;
        if (event.type==XR_TYPE_EVENT_DATA_SESSION_STATE_CHANGED) {
            const auto& state=*reinterpret_cast<const XrEventDataSessionStateChanged*>(&event);
            if (state.session!=session_) {failed_=true;return false;}
            state_=state.state;
            if(seatReady_ && !Focused())seatReady_(false);
            if (!Visible()) sampledVisible_=false;
            if (!Focused()) sampledFocused_=false;
            Log("session state=%d",state.state);
            if (state.state==XR_SESSION_STATE_READY && !running_) {
                XrSessionBeginInfo begin{XR_TYPE_SESSION_BEGIN_INFO};begin.primaryViewConfigurationType=XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
                Log("startup begin=begin_session");
                running_=Check(xrBeginSession(session_,&begin),"begin_session");
            } else if (state.state==XR_SESSION_STATE_STOPPING) {
                if (frameOpen_) EndFrame();
                if (running_) Check(xrEndSession(session_),"end_session");
                running_=false;
            } else if (state.state==XR_SESSION_STATE_EXITING || state.state==XR_SESSION_STATE_LOSS_PENDING) {
                failed_=true;running_=false;return false;
            }
        } else if (event.type==XR_TYPE_EVENT_DATA_INSTANCE_LOSS_PENDING) {failed_=true;return false;}
    }
    failed_=true;Log("session refused reason=event_flood");return false;
}
bool XrSessionProbe::InitializeImages(NativeEyeDraw draw,unsigned width,unsigned height) {
    if (!OnThread() || !session_ || failed_ || !draw || imagesAttempted_ || frameOpen_ || frame_) return false;
    if (resolution_.width && (width!=resolution_.width || height!=resolution_.height)) {
        failed_=true;Log("images refused reason=headset_resolution_mismatch");return false;
    }
    Log("startup begin=eye_images width=%u height=%u",width,height);
    imagesAttempted_=true;imagesReady_=images_.Initialize(session_,device_.Get(),draw,width,height,resolution_.width!=0);
    Log("images initialized=%u width=%u height=%u failure=%s result=%d",imagesReady_,width,height,images_.Failure()?images_.Failure():"none",images_.LastResult());
    if (!imagesReady_) failed_=true;
    if(imagesReady_ && seatTexture_ && seatOpening_ && seatReady_) {
        Log("startup begin=seat_panel");
        const bool ready=seatPanel_.Initialize(session_,local_,device_.Get(),draw);
        seatReady_(ready && Focused());Log("seat panel initialized=%u",ready);
    }
    return imagesReady_;
}
bool XrSessionProbe::BeginFrame(uint64_t frame) {
    if (!OnThread() || !running_ || failed_ || frameOpen_ || frame<=frame_) return false;
    frame_=frame;
    XrFrameWaitInfo wait{XR_TYPE_FRAME_WAIT_INFO};XrFrameState state{XR_TYPE_FRAME_STATE};
    const auto waitStarted=frametiming::Now();
    if (!Check(xrWaitFrame(session_,&wait,&state),"wait_frame")) return false;
    frametiming::Wait(waitStarted,state.predictedDisplayPeriod);
    XrFrameBeginInfo begin{XR_TYPE_FRAME_BEGIN_INFO};const auto begun=xrBeginFrame(session_,&begin);
    if (XR_FAILED(begun)) return Check(begun,"begin_frame");
    frameOpen_=true;displayTime_=state.predictedDisplayTime;
    if (!Check(begun,"begin_frame")) {EndFrame();return false;}
    located_={};located_.frame=frame;located_.displayTime=displayTime_;located_.shouldRender=state.shouldRender==XR_TRUE;
    // A READY warmup can transiently report shouldRender before the session
    // becomes visible. Require a fresh eligible sample in a visible state.
    sampledVisible_=Visible();
    sampledFocused_=Focused();
    XrViewLocateInfo locate{XR_TYPE_VIEW_LOCATE_INFO};locate.viewConfigurationType=XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
    locate.displayTime=displayTime_;locate.space=local_;
    XrViewState viewState{XR_TYPE_VIEW_STATE};uint32_t count{};
    auto& views=located_.eyes;
    XrSpaceLocation head{XR_TYPE_SPACE_LOCATION};
    bool valid=Check(xrLocateViews(session_,&locate,&viewState,2,&count,views.data()),"locate_views") && count==2 &&
        Check(xrLocateSpace(head_,local_,displayTime_,&head),"locate_head");
    if (count!=2) failed_=true;
    constexpr XrViewStateFlags viewValid=XR_VIEW_STATE_ORIENTATION_VALID_BIT|XR_VIEW_STATE_POSITION_VALID_BIT;
    constexpr XrViewStateFlags viewTracked=XR_VIEW_STATE_ORIENTATION_TRACKED_BIT|XR_VIEW_STATE_POSITION_TRACKED_BIT;
    constexpr XrSpaceLocationFlags headValid=XR_SPACE_LOCATION_ORIENTATION_VALID_BIT|XR_SPACE_LOCATION_POSITION_VALID_BIT;
    constexpr XrSpaceLocationFlags headTracked=XR_SPACE_LOCATION_ORIENTATION_TRACKED_BIT|XR_SPACE_LOCATION_POSITION_TRACKED_BIT;
    const bool located=valid;
    const bool poseValid=located && (viewState.viewStateFlags&viewValid)==viewValid && (head.locationFlags&headValid)==headValid;
    const bool poseTracked=poseValid && (viewState.viewStateFlags&viewTracked)==viewTracked && (head.locationFlags&headTracked)==headTracked;
    if (poseTracked) {
        // Tracking (again): the usual rule, and any later untracked spell waits the full grace.
        untrackedSince_=0;untrackedAccepted_=false;
    } else if (poseValid && sampledFocused_ && state.shouldRender==XR_TRUE) {
        if (!untrackedSince_) untrackedSince_=displayTime_;
        if (!untrackedAccepted_ && displayTime_-untrackedSince_>=untrackedGrace) {
            untrackedAccepted_=true;
            Log("untracked poses accepted: focused %.1f s with valid poses the runtime never reports as tracked view_flags=%llu head_flags=%llu",
                (displayTime_-untrackedSince_)*1e-9,viewState.viewStateFlags,head.locationFlags);
        }
    } else if (!untrackedAccepted_) untrackedSince_=0; // out of focus or invalid: the grace starts over
    valid=poseTracked || (untrackedAccepted_ && poseValid);
    if (valid) lastWait_=~0ull;
    else if (located) ReportWait(state.shouldRender==XR_TRUE,viewState.viewStateFlags,head.locationFlags);
    // The game projection, the submitted layer and the logged poses all read the turned views.
    if (valid && motionEnabled_) {
        if (!motionStarted_) {motionStarted_=true;motionStart_=displayTime_;}
        const auto rotation=headmotion::Rotation(motion_,(displayTime_-motionStart_)*1e-9);
        const auto centre=head.pose.position;
        headmotion::Apply(rotation,centre,head.pose);
        for (auto& view:views) headmotion::Apply(rotation,centre,view.pose);
    }
    // The game projection and the submitted layer read these same cropped views.
    if (valid && (resolution_.fovX<100 || resolution_.fovY<100)) for (auto& view:views) {
        auto& f=view.fov;const auto x=resolution_.fovX,y=resolution_.fovY;
        f={resolution::CropAngle(f.angleLeft,x),resolution::CropAngle(f.angleRight,x),
           resolution::CropAngle(f.angleUp,y),resolution::CropAngle(f.angleDown,y)};
    }
    located_.tracked=valid;located_.head=head.pose;
    Log("sample tracked=%u should_render=%u display_time=%lld period=%lld view_flags=%llu head_flags=%llu untracked_accepted=%u",
        valid,state.shouldRender,displayTime_,state.predictedDisplayPeriod,viewState.viewStateFlags,head.locationFlags,untrackedAccepted_);
    auto pose=[&](const char* kind,unsigned eye,const XrPosef& p) {
        Log("pose kind=%s eye=%u qx=%.9g qy=%.9g qz=%.9g qw=%.9g x=%.9g y=%.9g z=%.9g",kind,eye,
            p.orientation.x,p.orientation.y,p.orientation.z,p.orientation.w,p.position.x,p.position.y,p.position.z);
    };
    if (valid) {
        pose("head",0,head.pose);
        for (unsigned i=0;i<2;++i) {
            pose("eye",i,views[i].pose);const auto& f=views[i].fov;
            Log("fov eye=%u left=%.9g right=%.9g down=%.9g up=%.9g",i,f.angleLeft,f.angleRight,f.angleDown,f.angleUp);
        }
        ++samples_;
    }
    if (failed_) {EndFrame();return false;}
    return true;
}
// Why no frame renders yet (focus, shouldRender, pose flags): once per change, at
// most 24 times a session, also in user sessions where per-frame samples are off.
void XrSessionProbe::ReportWait(bool shouldRender,XrViewStateFlags view,XrSpaceLocationFlags head) {
    const uint64_t state=(uint64_t(view&0xf)<<6)|(uint64_t(head&0xf)<<2)|(shouldRender?2u:0u)|(sampledFocused_?1u:0u);
    if (state==lastWait_ || waitReports_>=24) return;
    lastWait_=state;++waitReports_;
    Log("waiting for tracked views: focused=%u should_render=%u view_flags=%llu head_flags=%llu untracked_for=%.1f",
        sampledFocused_,shouldRender,view,head,untrackedSince_?(displayTime_-untrackedSince_)*1e-9:0.);
}
bool XrSessionProbe::Sample(uint64_t frame) {
    if (!BeginFrame(frame)) return false;
    const bool tracked=located_.tracked;
    const bool ended=EndFrame();return tracked && ended;
}
bool XrSessionProbe::FinishFrame(uint64_t frame,bool rendererAccepted,ID3D11Texture2D* left,ID3D11Texture2D* right) {
    if (!OnThread() || !frameOpen_) return false;
    if (frame!=frame_) {failed_=true;EndFrame();return false;}
    const XrCompositionLayerProjection* layer=nullptr;
    if (rendererAccepted && located_.tracked && located_.shouldRender && !failed_) {
        if (!imagesReady_ || !images_.Copy(frame,local_,located_.eyes,left,right)) {
            failed_=true;
            Log("images copy=0 failure=%s result=%d",images_.Failure()?images_.Failure():"not_initialized",images_.LastResult());
        } else layer=images_.Projection(frame);
    }
    const bool ended=EndFrame(reinterpret_cast<const XrCompositionLayerBaseHeader*>(layer));return ended && !failed_;
}
bool XrSessionProbe::PresentScreen(uint64_t frame,ID3D11Texture2D* backbuffer) {
    if (!BeginFrame(frame)) return false;
    const XrCompositionLayerProjection* layer=nullptr;
    if (Visible() && located_.tracked && located_.shouldRender && !failed_) {
        if (!screenAnchorReady_) {
            screenAnchorReady_=LevelScreenAnchor(located_.head,screenAnchor_);
            if (screenAnchorReady_) Log("screen anchor local=1 yaw_only=1 x=%.9g y=%.9g z=%.9g qy=%.9g qw=%.9g",
                screenAnchor_.position.x,screenAnchor_.position.y,screenAnchor_.position.z,screenAnchor_.orientation.y,screenAnchor_.orientation.w);
        }
        // Drawn into both eye images, not a runtime quad layer (VirtualScreen).
        if (!imagesReady_ || !screenAnchorReady_ || !images_.CopyScreen(frame,local_,located_.eyes,screenAnchor_,backbuffer)) {
            failed_=true;
            Log("screen copy=0 failure=%s result=%d",images_.Failure()?images_.Failure():"not_initialized",images_.LastResult());
        } else {
            layer=images_.Screen(frame);
            if (!screensSubmitted_) Log("screen layer=projection drawn_into_eyes=1 width=%.3g height=%.3g",
                images_.LastScreen().size.width,images_.LastScreen().size.height);
        }
    }
    const bool ended=EndFrame(reinterpret_cast<const XrCompositionLayerBaseHeader*>(layer),layer!=nullptr);return ended && !failed_;
}
bool XrSessionProbe::EndFrame(const XrCompositionLayerBaseHeader* layer,bool screenFrame) {
    if (!OnThread() || !frameOpen_) return false;
    XrFrameEndInfo end{XR_TYPE_FRAME_END_INFO};end.displayTime=displayTime_;end.environmentBlendMode=XR_ENVIRONMENT_BLEND_MODE_OPAQUE;
    std::array<const XrCompositionLayerBaseHeader*,3> layers{layer,nullptr,nullptr};
    uint32_t layerCount=layer?1u:0u;
    if(layer && performance_.Enabled()) {
        if(!performance_.FollowsView() && !screenAnchorReady_)
            screenAnchorReady_=LevelScreenAnchor(located_.head,screenAnchor_);
        layers[1]=reinterpret_cast<const XrCompositionLayerBaseHeader*>(performance_.Layer(GetTickCount64(),screenAnchorReady_?&screenAnchor_:nullptr));
        if(layers[1])++layerCount;
    }
    if(layer && seatTexture_ && seatOpening_ && seatPanel_.Enabled()) {
        if(auto* image=seatTexture_()) {
            XrPosef anchor{};
            if(LevelScreenAnchor(located_.head,anchor)) {
                anchor.position.x=located_.head.position.x+(anchor.position.x-located_.head.position.x)*.5f;
                anchor.position.z=located_.head.position.z+(anchor.position.z-located_.head.position.z)*.5f;
                const auto* panel=seatPanel_.Layer(image,anchor,seatOpening_());
                if(panel)layers[layerCount++]=reinterpret_cast<const XrCompositionLayerBaseHeader*>(panel);
            }
            if(!seatPanel_.Enabled())seatReady_(false);
        }
    }
    end.layerCount=layerCount;end.layers=layer?layers.data():nullptr;
    const bool screen=layer && screenFrame;
    const bool ok=Check(xrEndFrame(session_,&end),layer?(screen?"end_frame_screen":"end_frame_projection"):"end_frame_zero_layers");
    if (ok && layer) { if(screen)++screensSubmitted_;else ++imagesSubmitted_;performance_.Submitted(GetTickCount64());frametiming::Submitted(!screen); }
    if (layer) Log("%s submitted=%u frame=%llu display_time=%lld",screen?"screen":"images",ok,frame_,displayTime_);
    frameOpen_=false;return ok;
}
void XrSessionProbe::Shutdown() {
    if (!OnThread()) return;
    if (frameOpen_) EndFrame();
    frametiming::Stop();
    if(seatReady_)seatReady_(false);
    if(!seatPanel_.Shutdown()) {failed_=true;Log("session shutdown=0 reason=seat_panel_images_pending");return;}
    if (!performance_.Shutdown()) {
        failed_=true;Log("session shutdown=0 reason=performance_images_pending");return;
    }
    if (imagesAttempted_ && !images_.Shutdown()) {
        failed_=true;Log("session shutdown=0 reason=images_pending failure=%s",images_.Failure()?images_.Failure():"unknown");return;
    }
    imagesReady_=false;
    if (head_) {Check(xrDestroySpace(head_),"destroy_head_space");head_=XR_NULL_HANDLE;}
    if (local_) {Check(xrDestroySpace(local_),"destroy_local_space");local_=XR_NULL_HANDLE;}
    // DestroySession also terminates a running session; it does not require
    // forcing SteamVR down or blocking the game while waiting for STOPPING.
    if (session_) {Check(xrDestroySession(session_),"destroy_session");session_=XR_NULL_HANDLE;}
    running_=false;
    if (instance_) {Check(xrDestroyInstance(instance_),"destroy_instance");instance_=XR_NULL_HANDLE;}
    device_.Reset();Log("session shutdown=1 samples=%u failed=%u images_submitted=%u screens_submitted=%u",samples_,failed_,imagesSubmitted_,screensSubmitted_);
    log_.FlushNow();
}
}
