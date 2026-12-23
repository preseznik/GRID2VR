using System.Diagnostics;
using System.Text.Json;

namespace GRID2VR;

// What a launcher window supplies to the launch it starts.
internal interface ILaunchWindow : IWin32Window
{
    bool Closed { get; }
    string CockpitTextures { get; }
    void UseOriginalCockpitTextures();
    // Saves what the window keeps outside Choices, then returns the settings to launch with.
    Choices Commit();
    bool HasProgressWindow { get; }
    void OpenProgress(bool vr);
    void ShowProgress(LaunchProgress update);
    void CloseProgress();
    void SetState(string text);
    void SetNotice(string text);
    void LayersRemembered();
    // The questions and downloads a launch may need, in the window's own look.
    // Null once the new cockpit textures are ready; empty when cancelled, otherwise what failed.
    string? PrepareCockpitTextures();
    VrLayerRecoveryChoice AskLayerRecovery(VrLayerRecovery request);
    // Bound controllers are not connected. Don't ask again counts only with a launch.
    (bool Launch, bool DontAskAgain) AskMissingDevices(IReadOnlyList<string> names);
    void ShowProblem(string title, string text);
}

// From pressing Launch until the session worker reports: the checks and their questions, the
// worker, and its progress. Every launcher window runs this one sequence.
internal sealed class LaunchSequence(SessionClient client, ILaunchWindow window) : IDisposable
{
    private Process? worker;
    private DateTime grace;
    private bool workerVr;

    // A launch requested moments ago may not be in the session status yet.
    public bool JustRequested => DateTime.UtcNow < grace;
    public bool Starting => worker is not null || JustRequested;

    public async Task Launch(bool vr)
    {
        DownloadCleanup.PauseForLaunch();
        if (!LaunchDialogs.EnsureCockpitTextures(window)) return;
        var devices = ""; // Kept for the launch message, which would replace it at once.
        if (!LaunchDialogs.CheckDrivingDevices(window, client, text => devices += (devices.Length > 0 ? " " : "") + text)) { window.SetNotice(devices); return; }
        window.OpenProgress(vr);
        await Task.Yield();
        if (window.Closed) return;
        try
        {
            var choices = window.Commit();
            IReadOnlyList<VrLayerBypass> layers = [];
            var layerWarning = "";
            if (vr)
            {
                window.ShowProgress(new("Checking the VR headset…"));
                if (await CheckVrLayers(choices.Runtime) is not { } checkedLayers)
                {
                    if (!window.Closed) { window.CloseProgress(); window.SetNotice("VR launch cancelled. No OpenXR layer was disabled."); }
                    return;
                }
                (layers, layerWarning) = checkedLayers;
                if (window.Closed) return;
            }
            worker = client.Launch(choices, vr, layers); workerVr = vr;
            grace = DateTime.UtcNow.AddSeconds(10);
            window.ShowProgress(new("Starting the launch worker…"));
            window.SetState("Starting session…");
            window.SetNotice(LauncherPresentation.LaunchNotice(vr, choices.RecenterKey, choices.RecenterModifiers, layerWarning, window.HasProgressWindow) + (devices.Length > 0 ? "\n" + devices : ""));
        }
        catch (Exception error) { window.ShowProgress(new(error.Message, Failed: true)); throw; }
    }

    private Task<(IReadOnlyList<VrLayerBypass> Layers, string Warning)?> CheckVrLayers(string runtime) => VrLayerRecoveryFlow.Check(
        VrApiLayers.Remembered(client.Artifacts), layers => client.HeadsetPreflight(runtime, layers),
        request => window.Closed ? null : window.AskLayerRecovery(request),
        layers => { VrApiLayers.Remember(client.Artifacts, layers); window.LayersRemembered(); },
        message => window.ShowProgress(new(message)));

    // One status reading, which also moves the launch progress on. Null once the window has closed.
    public async Task<JsonElement?> ReadStatus()
    {
        var polled = worker;
        var data = await client.Control("Status");
        if (window.Closed) return null;
        if (ReferenceEquals(polled, worker)) Report(data);
        return data;
    }

    public void StatusUnavailable()
    {
        if (worker is null) return;
        if (worker.HasExited) Report(default);
        else window.ShowProgress(new("Waiting for launch status. Loading continues…"));
    }

    private void Report(JsonElement data)
    {
        if (worker is null) return;
        var update = LaunchProgress.Read(data, worker.Id, worker.StartTime.ToUniversalTime().Ticks, workerVr, worker.HasExited);
        window.ShowProgress(update);
        if (!update.Finished && !update.Failed) return;
        if (update.Failed) window.SetNotice(update.Message);
        Dispose(); grace = default;
    }

    // Lets go of the worker; the session it runs continues.
    public void Dispose() { worker?.Dispose(); worker = null; }
}

// The questions a launch may ask before it starts.
internal static class LaunchDialogs
{
    // False when the new textures are chosen but could not be prepared.
    public static bool EnsureCockpitTextures(ILaunchWindow window)
    {
        if (window.CockpitTextures != "Replace" || window.PrepareCockpitTextures() is not { } problem) return true;
        window.UseOriginalCockpitTextures();
        window.SetNotice("Cockpit texture setup did not finish. Original textures selected; choose New cockpit textures to retry.");
        if (problem.Length > 0) window.ShowProblem("Cockpit textures", problem);
        return false;
    }

    // False when the player cancelled the launch to connect a controller.
    public static bool CheckDrivingDevices(ILaunchWindow window, SessionClient client, Action<string> notice) => DrivingDeviceCheck.Run(client.Root, () =>
    {
        try { using var input = new DrivingInput(window.Handle); return input.Devices.Select(d => (d.Id, d.Product, d.Name)).ToList(); }
        catch (Exception error) when (error is IOException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return null; }
    }, window.AskMissingDevices, notice);

    public static (string Heading, string Text) MissingDevices(IReadOnlyList<string> names, string place)
    {
        var one = names.Count == 1;
        return (one ? $"A controller from {place} is not connected" : $"Controllers from {place} are not connected",
            "Not connected: " + string.Join(", ", names) + ".\n\n" +
            (one ? "If you launch anyway, its bindings and force feedback will not work in this session. To use it, cancel, connect it, then launch again."
                 : "If you launch anyway, their bindings and force feedback will not work in this session. To use them, cancel, connect them, then launch again."));
    }

    // Named buttons: the choice is launching without the controller or stopping to connect it.
    // Don't ask again is kept only with Launch anyway; a cancelled launch asks again next time.
    internal static TaskDialogPage MissingDevicesPage(IReadOnlyList<string> names)
    {
        var (heading, text) = MissingDevices(names, "Driving controls");
        var cancel = new TaskDialogButton("Cancel launch");
        return new TaskDialogPage
        {
            Caption = "Driving controls",
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Warning,
            Buttons = { new TaskDialogButton("Launch anyway"), cancel },
            DefaultButton = cancel,
            Verification = new TaskDialogVerificationCheckBox("Don't ask again"),
        };
    }
}
