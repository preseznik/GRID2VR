namespace GRID2VR;

// The custom tracks a launcher window offers: their statuses, and the one build or
// installation that may run at a time. A window keeps its own selection and controls.
internal sealed class CustomTrackLibrary(string root) : IDisposable
{
    private readonly Dictionary<string, CustomTrackStatus> statuses = new(StringComparer.Ordinal);
    private CancellationTokenSource? cancellation;
    private bool closed;

    // Raised on the window's thread: statuses were read again.
    public event Action? Refreshed;
    // Raised on the window's thread while an installation runs.
    public event Action<int, string>? Progressed;

    public bool Closed => closed;
    public bool IsWorking => cancellation is not null;
    public bool CanStop => cancellation is { IsCancellationRequested: false };
    public CustomTrackStatus? Status(CustomTrackSource source) => statuses.GetValueOrDefault(source.Id);
    public bool Installed(CustomTrackSource source) => Status(source)?.Installed is not null;
    public CustomTrackStatus[] PendingLayouts(CustomTrackSource source) => CustomTracks.PendingLayouts(source, statuses);
    public IEnumerable<CustomTrackSource> Listed() => CustomTracks.Supported.Where(s => CustomTracks.Listed(s, Status(s)));
    public CustomTrackSource[] Layouts(CustomTrackSource source) => source.Venue == null ? [source] : Listed().Where(s => s.BrowserKey == source.BrowserKey).ToArray();
    // Use the embedded catalog even offline, so previously installed downloads stay in their group.
    public static bool Supplied(CustomTrackSource source) => source.Kind == CustomTrackKind.Pack && CustomTracks.Downloads.ContainsKey(source.Pack);

    public string LaunchBlockReason(CustomTrackSource source) =>
        IsWorking ? "Wait for the custom track build to finish, or stop it."
        : !Installed(source) ? $"{(source.Kind == CustomTrackKind.Pack ? "Install" : "Build and install")} {source.RouteLabel} first, or turn CUSTOM tracks off."
        : "";

    public async Task Refresh()
    {
        await Load();
        // Downloadable track packs join the list once GRID2VR's releases confirm them published: checked
        // in the background once per run (again after a failed check), never delaying the launcher.
        if (!CustomTracks.PublishedChecked) _ = RefreshPublished();
    }

    private async Task Load()
    {
        var found = await Task.Run(() => CustomTracks.Supported.Select(s => CustomTracks.Status(root, s)).ToArray());
        if (closed) return;
        foreach (var value in found) statuses[value.Source.Id] = value;
        Refreshed?.Invoke();
    }

    private async Task RefreshPublished()
    {
        var before = CustomTracks.Published;
        try
        {
            await CustomTracks.CheckPublished();
            if (!closed && !ReferenceEquals(before, CustomTracks.Published)) await Load();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException) { } // Offline: tried again at the next refresh.
    }

    // Passive previews only: a given status, optionally with an installation in progress.
    internal void Preview(CustomTrackStatus value, bool working = false)
    {
        statuses[value.Source.Id] = value;
        if (working) cancellation ??= new();
    }

    public void Stop() => cancellation?.Cancel();

    // Installs one after another. started runs once IsWorking is set; the result is what went
    // wrong and with which track, or null. Statuses are the caller's to refresh.
    public async Task<(string Message, CustomTrackSource Source)?> Install(CustomTrackStatus[] pending, string message, bool highQuality, Action started)
    {
        using var stopToken = new CancellationTokenSource(); cancellation = stopToken;
        started(); Progressed?.Invoke(0, message);
        var source = pending[0].Source;
        try
        {
            for (int i = 0; i < pending.Length; i++)
            {
                stopToken.Token.ThrowIfCancellationRequested();
                source = pending[i].Source;
                var prefix = pending.Length == 1 ? "" : $"{i + 1}/{pending.Length} · {source.LayoutName} · ";
                var report = new Progress<(int Percent, string Line)>(p =>
                {
                    if (!closed && cancellation == stopToken) Progressed?.Invoke(p.Percent, prefix + p.Line);
                });
                await Task.Run(() => source.Kind == CustomTrackKind.Pack
                    ? CustomTracks.InstallPack(root, source, report, stopToken.Token)
                    : CustomTracks.Build(root, source, report, stopToken.Token, highQuality));
            }
            return null;
        }
        catch (OperationCanceledException)
        {
            return (pending.Length > 1 ? "Installation stopped. Completed layouts were kept."
                : $"{source.RouteLabel} {(source.Kind == CustomTrackKind.Pack ? "installation" : "build")} stopped. Any installed copy was kept.", source);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (pending.Length > 1 ? $"{source.LayoutName} could not be installed. Completed layouts were kept.\n\n{error.Message}" : error.Message, source);
        }
        finally { cancellation = null; }
    }

    // Closing the window stops a running installation.
    public void Dispose() { closed = true; cancellation?.Cancel(); }
}

// The words for one custom track in one state, the same in every launcher window.
internal sealed record CustomTrackText(CustomTrackSource Source, CustomTrackStatus? Value)
{
    private bool Pack => Source.Kind == CustomTrackKind.Pack;
    private CustomTrackPack? Installed => Value?.Installed;
    private bool Update => Value?.Update == true;
    // A track pack published on GRID2VR's releases is downloaded by Install; no file to choose.
    private TrackPackDownload? Download => Value?.SourceFolder is null ? Value?.Download : null;
    public bool Available => Value?.SourceFolder is not null || Value?.Download is not null;

    public string Title => Source.Venue ?? Source.Label;
    public string Status => Installed is not null ? (Update ? "Installed · Update available" : "Installed · Ready offline") : !Available ? "Needs " + Source.SourceName : "Not installed";
    public string Install => Pack ? (Update ? "Install update…" : "Install…") : "Build and install…";
    public string Choose => Pack ? "Choose track pack…" : "Choose Assetto Corsa folder…";
    public string Rebuild => Pack ? "Reinstall from track pack…" : "Rebuild from source…";
    public string Stop => Pack ? "Stop install" : "Stop build";
    public string Manage => Source.Venue == null ? "Manage…" : "Manage layout…";

    // highQuality: the choice for the next build.
    public string Hint(bool highQuality) => Pack
        ? Installed is { } pack
            ? $"Installed {pack.Built:g} · {Megabytes(pack)} MB" + (Value?.SourceFolder is { } packFrom ? " · from " + packFrom : "") +
              (!Update ? (Source.Venue != null ? ". Manage applies to this layout only." : ". Use Manage to reinstall or uninstall.")
               : Download is { } newer ? $". Track pack {newer.Version} is on GRID2VR's releases: install it to update ({Size(newer)} download)."
               : ". This track pack differs from the installed one: install it to update.")
            : Value?.SourceFolder is { } packPath
                ? $"Install this track from its track pack (about 1 minute, about 550 MB). It copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. Found: {packPath}. Installed tracks work offline."
                : Download is { } download
                ? $"Install downloads this track's pack ({Size(download)}) from GRID2VR's releases, then copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 2 minutes and 550 MB. Installed tracks work offline."
                : $"Install this track from its track pack: choose the pack's .zip file, or the folder with its {CustomTracks.PackManifestName}. GRID 2 itself is not changed."
        : Installed is { } built
        ? $"Built {built.Built:g} · {(built.HighQuality ? "High quality assets" : "Standard quality")} · {Megabytes(built)} MB" + (Value?.SourceFolder is { } from ? " · from " + from : "") +
          ". Use Manage to rebuild or uninstall" + (built.HighQuality != highQuality ? "; rebuild to apply the quality selected below." : ".")
        : Value?.SourceFolder is { } path
            ? $"Build this track from your own {Source.SourceName} files (about 2 minutes, about 500 MB). Found: {path}. Installed tracks work offline."
            : $"Build this track from your own {Source.SourceName} files. {Source.SourceName} was not found in your Steam libraries: install it, or choose its folder.";

    // One browser row: a venue with several layouts counts them.
    public static (string Summary, string State) Row(CustomTrackLibrary library, CustomTrackSource source)
    {
        var value = library.Status(source);
        var state = value is null ? "Checking…" : value.Installed is not null ? (value.Update ? "Update available" : "Installed")
            : value.SourceFolder is null && value.Download is null ? "Needs " + source.SourceName : "Not installed";
        if (source.Venue == null) return (source.Summary, state);
        var routes = library.Layouts(source);
        int installed = routes.Count(library.Installed);
        if (routes.Length <= 1) return ($"{source.LayoutName} · {source.Summary}", state);
        return ($"{routes.Length} layouts", installed == 0 ? "Not installed" : installed < routes.Length ? $"{installed} of {routes.Length} installed"
            : routes.Any(s => library.Status(s)?.Update == true) ? "Update available" : "Installed");
    }

    public string InstallCaption => (Pack ? (Installed is not null ? "Reinstall " : "Install ") : Installed is not null ? "Rebuild " : "Build ") + Source.Label;
    public string InstallAnswer => InstallCaption.Split(' ')[0];
    public string InstallStarting => Download is not null ? "Downloading the track pack…" : Pack ? "Checking the track pack…" : "Checking your source files…";
    public string InstallQuestion(bool highQuality)
    {
        var rebuild = Installed is not null;
        var shared = CustomTracks.Sharing(Source);
        string also = shared.Length > 0 ? $" {string.Join(" and ", shared.Select(s => s.Label))} is built at the same time." : "";
        string quality = highQuality ? "\n\nHigh quality assets: source texture resolutions. Uses more disk space, GPU memory and game memory, especially in VR."
            : "\n\nStandard quality.";
        var question = Download is { } download
            ? $"{(rebuild ? "Reinstall" : "Install")} {Source.RouteLabel}?\n\nGRID2VR downloads its track pack {download.Version} ({Size(download)}) from GRID2VR's releases, then copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 2 minutes and 550 MB. Keep GRID 2 closed until it finishes."
            : Pack
            ? $"{(rebuild ? "Reinstall" : "Install")} {Source.Label} from its track pack?\n\n{Value?.SourceFolder}\n\nIt copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 1 minute and 550 MB. Keep GRID 2 closed until it finishes."
            : $"{(rebuild ? "Rebuild" : "Build and install")} {Source.Label} from your {Source.SourceName} files?{also}{quality}\n\n{Value?.SourceFolder}\n\nAbout 2 minutes and {(highQuality ? "1 GB" : "500 MB")}. Keep GRID 2 closed until it finishes.";
        return question + (rebuild ? " The installed copy is replaced only after the new one is complete." : "");
    }

    public string InstallAllCaption => $"Install all layouts — {Source.Venue}";
    public static string InstallAllQuestion(CustomTrackStatus[] pending)
    {
        var bytes = pending.Sum(p => p.Download?.Asset.Size ?? 0);
        var from = bytes > 0 ? $"Download up to {Math.Ceiling(bytes / 1_000_000d):0} MB." : "Use local track packs.";
        return $"Install or update {string.Join(", ", pending.Select(p => p.Source.LayoutName))}?\n\n{from} Layouts already up to date will be skipped. " +
            "Keep GRID 2 closed while the launcher copies and patches files from your game. You can stop and keep completed layouts.";
    }

    public string UninstallQuestion
    {
        get
        {
            var shared = CustomTracks.Sharing(Source);
            string also = shared.Length > 0 ? $" This also uninstalls {string.Join(" and ", shared.Select(s => s.Label))}, built together with it." : "";
            var kept = Pack
                ? "GRID 2, your saves and the track pack are unchanged, and you can install it again later."
                : $"Your {Source.SourceName} installation, GRID 2 and your saves are unchanged, and you can build it again later.";
            return $"Uninstall {Source.RouteLabel}?{also} {kept}";
        }
    }

    public static string Progress(int percent, string line) => $"{percent}% · " + (line.Length > 120 ? line[..120] + "…" : line);

    private static string Size(TrackPackDownload download) => $"{Math.Ceiling(download.Asset.Size / 1_000_000d):0} MB";
    private static string Megabytes(CustomTrackPack pack) => $"{pack.Bytes / (1024.0 * 1024):N0}";
}

// careful: the question starts on Cancel.
internal delegate bool CustomTrackQuestion(string title, string text, string answer, bool careful);

// The file and confirmation dialogs of a custom track, shared by both launcher windows.
// ask and tell show them in the window's own look; without them they are message boxes.
internal sealed class CustomTrackActions(string root, CustomTrackLibrary library, IWin32Window owner, CustomTrackQuestion? ask = null, Action<string, string>? tell = null)
{
    private bool Ask(string title, string text, string answer, bool careful = false) => ask?.Invoke(title, text, answer, careful) ??
        MessageBox.Show(owner, text, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, careful ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1) == DialogResult.OK;
    private void Tell(string title, string text)
    {
        if (tell is not null) tell(title, text);
        else MessageBox.Show(owner, text, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public async Task Install(CustomTrackSource source, bool highQuality, Action started)
    {
        if (library.IsWorking) return;
        if (!new CustomTrackText(source, library.Status(source)).Available)
        {
            await ChooseSource(source);
            if (!new CustomTrackText(source, library.Status(source)).Available) return;
        }
        var value = library.Status(source)!;
        var text = new CustomTrackText(source, value);
        highQuality &= source.Kind != CustomTrackKind.Pack;
        if (!Ask(text.InstallCaption, text.InstallQuestion(highQuality), text.InstallAnswer)) return;
        await Run([value], text.InstallStarting, highQuality, started);
    }

    public async Task InstallAll(CustomTrackSource source, Action started)
    {
        if (library.IsWorking) return;
        var pending = library.PendingLayouts(source);
        if (pending.Length == 0) return;
        if (!Ask(new CustomTrackText(source, null).InstallAllCaption, CustomTrackText.InstallAllQuestion(pending), "Install")) return;
        await Run(pending, "Checking track packs…", false, started);
    }

    private async Task Run(CustomTrackStatus[] pending, string message, bool highQuality, Action started)
    {
        var failure = await library.Install(pending, message, highQuality, started);
        if (library.Closed) return;
        await library.Refresh();
        if (failure is { } wrong) Tell(wrong.Source.Label, wrong.Message);
    }

    public async Task ChooseSource(CustomTrackSource source)
    {
        if (library.IsWorking) return;
        try
        {
            if (source.Kind == CustomTrackKind.Pack)
            {
                // The pack's .zip, or track-pack.json inside an unpacked pack folder.
                using var file = new OpenFileDialog { Title = $"Choose the {source.Label} track pack", Filter = $"GRID2VR track pack (*.zip; {CustomTracks.PackManifestName})|*.zip;{CustomTracks.PackManifestName}", CheckFileExists = true };
                if (file.ShowDialog(owner) != DialogResult.OK) return;
                await Task.Run(() => CustomTracks.ChoosePack(root, source, file.FileName));
            }
            else
            {
                using var dialog = new FolderBrowserDialog { Description = $"Choose your {source.SourceName} folder (it contains content\\tracks\\{source.SourceTrack})", UseDescriptionForTitle = true, ShowNewFolderButton = false };
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                await Task.Run(() => CustomTracks.ChooseFolder(root, source, dialog.SelectedPath));
            }
        }
        catch (IOException error) { Tell(source.Label, error.Message); return; }
        await library.Refresh();
    }

    public async Task Uninstall(CustomTrackSource source)
    {
        if (library.IsWorking) return;
        if (!Ask("Uninstall " + source.RouteLabel, new CustomTrackText(source, library.Status(source)).UninstallQuestion, "Uninstall", careful: true)) return;
        try { await Task.Run(() => CustomTracks.Remove(root, source)); }
        catch (IOException error) { Tell(source.Label, error.Message); }
        await library.Refresh();
    }
}
