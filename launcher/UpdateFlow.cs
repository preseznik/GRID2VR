using System.Net.Http;

namespace GRID2VR;

// Finding, downloading and installing a new version. Every view of it (Classic's Updates section,
// Help / About, the System page) shows this state and starts these actions.
internal sealed class UpdateFlow : IDisposable
{
    private readonly string root;
    private readonly HttpClient http = Updates.CreateClient();
    private readonly Func<bool, CancellationToken, Task<AppRelease?>> checkForRelease;
    private CancellationTokenSource? operation;
    private bool returningStable, disposed;
    private event Action<string?>? InstallBlockChanged;

    // Closes the launcher for the installer. The WPF window, which Application.Exit does not reach, sets its own.
    internal static Action ExitLauncher = Application.Exit;

    public UpdateFlow(string path, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null)
    {
        root = path;
        checkForRelease = releaseCheck ?? ((preview, token) => new Updates(http).Check(preview, token));
    }

    public UpdatePreferences Preferences { get; private set; } = new(false, false);
    public string Status { get; private set; } = "Check GitHub Releases for a newer version. No GitHub account is needed.\nClose the game before updating. Your settings are kept.";
    public AppRelease? Release { get; private set; }
    public AppRelease? AvailableUpdate => returningStable ? null : Release;
    public string? InstallBlock { get; private set; } = "Waiting for session status…";
    // Percent of the running download.
    public int? Downloaded { get; private set; }
    public bool Working => operation is not null;
    public bool CanReturnStable => InstallBlock is null && !Working;
    public bool CanInstall => CanReturnStable && Release?.Installer is not null;
    public bool CanOpenNotes => !Working && Release is not null;
    public event Action? Changed;
    public event Action<AppRelease?>? UpdateAvailable;

    private void Show(string? status = null)
    {
        if (disposed) return;
        if (status is not null) Status = status;
        Changed?.Invoke();
    }

    public async Task Start(bool checkAtStartup = true, bool forceCheck = false)
    {
        try
        {
            Preferences = UpdatePreferences.Load(root); Show();
            if (forceCheck || checkAtStartup && Preferences.CheckAtStartup) await Check();
        }
        catch (Exception error) { Show(error.Message); }
    }

    public void SetCheckAtStartup(bool value) { if (value != Preferences.CheckAtStartup) Save(Preferences with { CheckAtStartup = value }); }
    public async Task SetExperimental(bool value)
    {
        if (value == Preferences.Experimental) return;
        SetRelease(null); Save(Preferences with { Experimental = value }); await Check();
    }
    private void Save(UpdatePreferences value)
    {
        Preferences = value;
        try { value.Save(root); Show(); }
        catch (Exception error) { Show(error.Message); }
    }

    // The modal About dialog can open while the main launcher is still loading.
    internal void FollowSession(UpdateFlow launcher)
    {
        SetInstallBlock(launcher.InstallBlock);
        launcher.InstallBlockChanged += SetInstallBlock;
        stopFollowing = () => launcher.InstallBlockChanged -= SetInstallBlock;
    }
    private Action? stopFollowing;

    internal void SetInstallBlock(string? reason)
    {
        if (InstallBlock == reason) return;
        InstallBlock = reason;
        Show(!Working && Release?.Installer is not null ? Offer() : null);
        InstallBlockChanged?.Invoke(reason);
    }

    internal void SetRelease(AppRelease? value)
    {
        if (disposed) return;
        Release = value; returningStable = false;
        Show(Offer()); UpdateAvailable?.Invoke(Release);
    }

    private string Offer()
    {
        if (Release is null) return "You have the latest available release.";
        var prefix = returningStable ? "Stable release selected." : $"Update available: {Release.Tag}.";
        var action = Release.Installer is null ? "No verified installer is attached. Open GitHub releases."
            : InstallBlock ?? (returningStable ? "Choose Download and install to continue." : "Ready to download.");
        return $"{prefix} {action}";
    }

    public async Task Check()
    {
        if (disposed || Working) return;
        operation = new(); Show("Checking GitHub…");
        var token = operation.Token;
        var includeExperimental = Preferences.Experimental;
        returningStable = false;
        try
        {
            var result = await checkForRelease(includeExperimental, token);
            if (disposed || token.IsCancellationRequested || UpdatePreferences.Load(root).Experimental != includeExperimental) return;
            SetRelease(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { if (!disposed) { SetRelease(null); Show("Update check failed: " + error.Message); } }
        finally { Finish(); }
    }

    public async Task ReturnStable(Func<AppRelease, bool> confirm)
    {
        if (!CanReturnStable) return;
        operation = new(); Show("Finding the latest Stable release…");
        try
        {
            var candidate = await new Updates(http).Check(false, operation.Token, allowOlder: true);
            if (disposed) return;
            if (candidate?.Installer is null) throw new IOException("No verified Stable installer is available yet.");
            if (!confirm(candidate)) return;
            Release = candidate; returningStable = true; Show(Offer());
        }
        catch (Exception error) { Show(error.Message); }
        finally { Finish(); }
    }

    public async Task Download()
    {
        if (!CanInstall || Release?.Installer is not { } asset) return;
        operation = new(); Downloaded = 0; Show("Downloading " + Release.Tag + "…");
        try
        {
            var token = operation.Token;
            using var activity = await DownloadCleanup.Downloading(root, token);
            var reporting = new Progress<int>(percent => { if (Working && Downloaded is not null) { Downloaded = percent; Show(); } });
            var file = await Task.Run(() => new Updates(http).Download(asset, root, reporting, token), token);
            if (disposed || token.IsCancellationRequested) return;
            if (InstallBlock is not null) throw new IOException("Download verified. " + InstallBlock);
            Updates.BackupPreferences(root);
            var previous = UpdatePreferences.Load(root);
            if (returningStable) new UpdatePreferences(previous.CheckAtStartup, false).Save(root);
            try { Updates.Install(root, file, asset); }
            catch { if (returningStable) previous.Save(root); throw; }
            // Installer owns replacement/restart; closing the launcher releases its files.
            ExitLauncher();
        }
        catch (OperationCanceledException) { Show("Download cancelled."); }
        catch (Exception error) { Show(error.Message); }
        finally { Downloaded = null; Finish(); }
    }

    public void Cancel() => operation?.Cancel();
    private void Finish() { operation?.Dispose(); operation = null; Show(); }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; stopFollowing?.Invoke();
        operation?.Cancel(); http.Dispose();
    }
}
