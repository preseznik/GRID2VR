namespace GRID2VR;

// Launcher-tab CUSTOM tracks panel, modelled on DiRT2VR's launcher/CustomTrackPanel.vb:
// a toggle, the supported tracks with their status, and the selected track's detail
// with Build and install / Manage / Stop build. While the toggle is on, the selected
// custom track replaces the Event/Track choice for Practice and Race; turning it off
// restores the original selection.
internal sealed class CustomTrackPanel : VerticalStack
{
    internal event EventHandler? Changed;
    private readonly string root;
    private readonly CheckBox toggle = new() { Text = "CUSTOM tracks (Experimental)", Name = "CustomTracks", AutoSize = true, Margin = new Padding(0, 4, 0, 8) };
    private readonly TrackBrowser browser;
    private static ListBox TrackList(string name, string label) => new() { Name = name, AccessibleName = label, DrawMode = DrawMode.OwnerDrawVariable, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
    private readonly ListBox list = TrackList("CustomTrackList", "Manual install");
    private readonly ListBox downloads = TrackList("CustomTrackDownloads", "GRID2VR tracks available in the launcher");
    internal readonly SectionHeader DownloadHeader = new("In-app Download");
    private readonly VerticalStack detail = new() { Name = "CustomTrackDetail" };
    private readonly Label title = new() { Name = "CustomTrackTitle", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 4) };
    private readonly Label description = new() { Name = "CustomTrackDescription", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 8) };
    private readonly TrackStatusLabel status = new() { Name = "CustomTrackStatus", AutoSize = true, UseMnemonic = false, Padding = new Padding(8), Margin = new Padding(0, 0, 0, 8) };
    private readonly Label hint = new() { Name = "CustomTrackHint", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 8) };
    private readonly FlowLayoutPanel layoutRow = new() { Name = "CustomTrackLayoutRow", AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
    private readonly ComboBox layouts = new() { Name = "CustomTrackLayout", AccessibleName = "Layout", DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, DisplayMember = nameof(CustomTrackSource.LayoutName) };
    // Lighting presets of the selected track, shown when its installed pack has more than Daylight.
    private readonly FlowLayoutPanel conditionsRow = new() { Name = "CustomTrackConditionsRow", AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
    private readonly ComboBox conditions = new() { Name = "CustomTrackConditions", AccessibleName = "Conditions", DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private string preferredCondition = "day";
    // Next build's quality (DiRT2VR's "Build with high quality assets"); follows the installed quality on selection.
    private readonly CheckBox highQuality = new() { Text = "Build with high quality assets", Name = "CustomTrackHighQuality", AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
    private string? qualityShownFor;
    private readonly FlowLayoutPanel actions = new() { Name = "CustomTrackActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
    private readonly Button install = new() { Text = "Build and install…", Name = "BuildCustomTrack", AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private readonly Button installAll = new() { Text = "Install all layouts…", Name = "InstallAllLayouts", AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private readonly Button chooseSource = new() { Text = "Choose Assetto Corsa folder…", Name = "ChooseCustomTrackSource", AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private readonly Button manage = new() { Text = "Manage…", Name = "ManageCustomTrack", AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private readonly Button stop = new() { Text = "Stop build", Name = "StopCustomTrack", AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private readonly ProgressBar progress = new() { Name = "CustomTrackProgress", Minimum = 0, Maximum = 100, Height = 18, Margin = new Padding(0, 0, 0, 4) };
    private readonly Label progressText = new() { Name = "CustomTrackProgressText", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 8) };
    private readonly Label footer = new() { AutoSize = true, UseMnemonic = false, Text = "Turn CUSTOM tracks off to restore your original track selection." };
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripItem rebuild, folder;
    private readonly Dictionary<string, CustomTrackStatus> statuses = new(StringComparer.Ordinal);
    private CancellationTokenSource? cancellation;
    private bool idle = true, loading;

    internal CustomTrackPanel(string launcherRoot)
    {
        root = launcherRoot; Name = "CustomTrackPanel";
        browser = new TrackBrowser(list, downloads, DownloadHeader, detail, RowHeight) { Name = "CustomTrackBrowser" };
        Controls.Add(toggle);
        title.Font = new Font("Segoe UI", 12, FontStyle.Bold); status.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        actions.Controls.AddRange([install, installAll, chooseSource, manage, stop]);
        layoutRow.Controls.AddRange([new Label { Text = "Layout", MinimumSize = new Size(116, 0), AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 6, 8, 0) }, layouts]);
        layouts.SelectedIndexChanged += (_, _) =>
        {
            if (loading || layouts.SelectedItem is null) return;
            requestedTrack = null;
            preferredCondition = Selected.Conditions[0].Id;
            ShowSelected(); Changed?.Invoke(this, EventArgs.Empty);
        };
        conditionsRow.Controls.AddRange([new Label { Text = "Conditions", MinimumSize = new Size(116, 0), AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 6, 8, 0) }, conditions]);
        conditions.SelectedIndexChanged += (_, _) =>
        {
            if (loading || conditions.SelectedItem is not CustomCondition chosen) return;
            preferredCondition = chosen.Id; Changed?.Invoke(this, EventArgs.Empty);
        };
        foreach (var control in new Control[] { title, layoutRow, conditionsRow, description, status, hint, highQuality, actions, progress, progressText, footer }) detail.Controls.Add(control);
        highQuality.CheckedChanged += (_, _) => { if (!loading) ShowSelected(); };
        rebuild = menu.Items.Add("Rebuild from source…"); rebuild.Name = "RebuildCustomTrack";
        folder = menu.Items.Add("Choose Assetto Corsa folder…"); folder.Name = "ManageCustomTrackSource";
        var uninstall = menu.Items.Add("Uninstall…"); uninstall.Name = "UninstallCustomTrack";
        rebuild.Click += async (_, _) => await Build();
        folder.Click += async (_, _) => await ChooseSource();
        uninstall.Click += async (_, _) => await Uninstall();
        install.Click += async (_, _) => await Build();
        installAll.Click += async (_, _) => await InstallAll();
        chooseSource.Click += async (_, _) => await ChooseSource();
        manage.Click += (_, _) => menu.Show(manage, new Point(0, manage.Height));
        stop.Click += (_, _) => { stop.Enabled = false; cancellation?.Cancel(); };
        foreach (var tracks in new[] { list, downloads })
        {
            tracks.MeasureItem += (_, e) => e.ItemHeight = RowHeight();
            tracks.DrawItem += DrawTrack;
            tracks.SelectedIndexChanged += (_, _) =>
            {
                if (loading || tracks.SelectedItem is not CustomTrackSource row) return;
                (tracks == list ? downloads : list).ClearSelected();
                requestedTrack = null;
                SelectLayout(row, null);
                if (row.Venue != null) preferredCondition = Selected.Conditions[0].Id;
                ShowSelected(); Changed?.Invoke(this, EventArgs.Empty);
            };
        }
        DownloadHeader.CollapsedChanged += (_, _) =>
        {
            // Never launch a hidden selection. Restore its layout on expansion unless the user picked another track.
            if (DownloadHeader.Collapsed && downloads.SelectedItem != null) requestedTrack = Selected.Id;
            SyncList();
            ShowSelected(); Changed?.Invoke(this, EventArgs.Empty);
        };
        toggle.CheckedChanged += (_, _) =>
        {
            // As in DiRT2VR: the browser is part of the panel only while the toggle is on.
            if (toggle.Checked) { if (!Controls.Contains(browser)) Controls.Add(browser); }
            else Controls.Remove(browser);
            if (!loading) Changed?.Invoke(this, EventArgs.Empty);
        };
        Disposed += (_, _) => { cancellation?.Cancel(); menu.Dispose(); if (browser.Parent is null) browser.Dispose(); };
        SyncList(); ShowSelected();
    }

    // Every row: name, summary and status lines plus padding.
    private int RowHeight() => (int)Math.Ceiling(Font.GetHeight() * 3 + LauncherAppearance.Px(this, 18));
    internal bool CustomEnabled => toggle.Checked;
    internal bool IsWorking => cancellation is not null;
    internal CustomTrackSource Selected => layouts.SelectedItem as CustomTrackSource ?? downloads.SelectedItem as CustomTrackSource ?? list.SelectedItem as CustomTrackSource ?? CustomTracks.Supported[0];
    internal bool SelectedInstalled => statuses.TryGetValue(Selected.Id, out var value) && value.Installed is not null;
    internal string SelectedLabel => Selected.RouteLabel + " (custom)";
    // The chosen preset when the selected track's installed pack offers it; Daylight otherwise.
    internal string SelectedCondition => conditions.SelectedItem is CustomCondition chosen && VerticalStack.IsShown(conditionsRow) ? chosen.Id : CustomTracks.Daylight.Id;

    // A saved track that is not listed yet (its pack is found when statuses load) is selected then.
    private string? requestedTrack;

    internal void Load(bool enabled, string? trackId, string? condition = null)
    {
        loading = true;
        try
        {
            requestedTrack = trackId;
            var saved = CustomTracks.Supported.FirstOrDefault(s => s.Id == trackId);
            preferredCondition = condition ?? saved?.Conditions[0].Id ?? CustomTracks.Daylight.Id;
            SyncList();
            toggle.Checked = enabled;
        }
        finally { loading = false; }
        ShowSelected();
    }

    internal string LaunchBlockReason()
    {
        if (!CustomEnabled) return "";
        if (IsWorking) return "Wait for the custom track build to finish, or stop it.";
        if (!SelectedInstalled) return $"{(Selected.Kind == CustomTrackKind.Pack ? "Install" : "Build and install")} {Selected.RouteLabel} first, or turn CUSTOM tracks off.";
        return "";
    }

    internal void SetIdle(bool value)
    {
        idle = value;
        toggle.Enabled = value && !IsWorking;
        list.Enabled = downloads.Enabled = DownloadHeader.Enabled = !IsWorking;
        layouts.Enabled = conditions.Enabled = value && !IsWorking;
        chooseSource.Enabled = manage.Enabled = highQuality.Enabled = value && !IsWorking;
        UpdateInstallActions();
        stop.Enabled = cancellation is { IsCancellationRequested: false };
    }

    private void UpdateInstallActions()
    {
        var current = statuses.GetValueOrDefault(Selected.Id);
        install.Visible = !IsWorking && (current?.Installed is null || current.Update);
        install.Enabled = idle && !IsWorking && (current?.SourceFolder != null || current?.Download != null);
        bool pending = !IsWorking && CustomTracks.PendingLayouts(Selected, statuses).Length > 0;
        installAll.Visible = pending;
        installAll.Enabled = idle && pending;
    }

    internal async Task RefreshStatuses()
    {
        await LoadStatuses();
        // Downloadable track packs join the list once GRID2VR's releases confirm them published: checked
        // in the background once per run (again after a failed check), never delaying the launcher.
        if (!CustomTracks.PublishedChecked) _ = RefreshPublished();
    }

    private async Task LoadStatuses()
    {
        var found = await Task.Run(() => CustomTracks.Supported.Select(s => CustomTracks.Status(root, s)).ToArray());
        if (IsDisposed) return;
        foreach (var value in found) statuses[value.Source.Id] = value;
        SyncList();
        ShowSelected();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task RefreshPublished()
    {
        var before = CustomTracks.Published;
        try
        {
            await CustomTracks.CheckPublished();
            if (!IsDisposed && !ReferenceEquals(before, CustomTracks.Published)) await LoadStatuses();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException) { } // Offline: tried again at the next refresh.
    }

    private IEnumerable<CustomTrackSource> Listed() =>
        CustomTracks.Supported.Where(s => CustomTracks.Listed(s, statuses.GetValueOrDefault(s.Id)));

    private void SelectLayout(CustomTrackSource row, CustomTrackSource? keep)
    {
        bool wasLoading = loading; loading = true;
        try
        {
            layouts.Items.Clear();
            VerticalStack.SetShown(layoutRow, row.Venue != null);
            if (row.Venue == null) return;
            var options = Listed().Where(s => s.BrowserKey == row.BrowserKey).ToArray();
            layouts.Items.AddRange(options);
            layouts.SelectedItem = keep ?? options.FirstOrDefault(s => statuses.GetValueOrDefault(s.Id)?.Installed != null) ?? row;
        }
        finally { loading = wasLoading; }
    }

    // The listed tracks follow their statuses (CustomTracks.Listed); the selection is kept when it
    // stays listed, and a saved track that just became listed is selected.
    private void SyncList()
    {
        // Use the embedded catalog even offline, so previously installed downloads stay in their group.
        static bool Supplied(CustomTrackSource s) => s.Kind == CustomTrackKind.Pack && CustomTracks.Downloads.ContainsKey(s.Pack);
        static void Fill(ListBox target, CustomTrackSource[] rows)
        {
            if (target.Items.Cast<CustomTrackSource>().SequenceEqual(rows)) return;
            target.BeginUpdate();
            try { target.Items.Clear(); target.Items.AddRange(rows); }
            finally { target.EndUpdate(); }
        }
        var sources = Listed().ToArray();
        var rows = sources.DistinctBy(s => s.BrowserKey).ToArray();
        var visible = DownloadHeader.Collapsed ? sources.Where(s => !Supplied(s)).ToArray() : sources;
        var wanted = visible.FirstOrDefault(s => s.Id == requestedTrack)
            ?? (visible.Contains(Selected) ? Selected : visible.FirstOrDefault(s => s.BrowserKey == Selected.BrowserKey) ?? visible[0]);
        var row = rows.First(s => s.BrowserKey == wanted.BrowserKey);
        bool wasLoading = loading; loading = true;
        try
        {
            Fill(list, rows.Where(s => !Supplied(s)).ToArray());
            Fill(downloads, rows.Where(Supplied).ToArray());
            var target = Supplied(row) ? downloads : list;
            (target == list ? downloads : list).ClearSelected();
            if (!ReferenceEquals(target.SelectedItem, row)) target.SelectedItem = row;
            SelectLayout(row, wanted);
            browser.PerformLayout();
        }
        finally { loading = wasLoading; }
        if (wanted.Id == requestedTrack) requestedTrack = null;
    }

    // Passive screenshots only: real statuses, optionally a build in progress.
    internal void ApplyPreview(CustomTrackStatus value, bool enabled, int? percent, string? line)
    {
        statuses[value.Source.Id] = value; SyncList(); Load(enabled, value.Source.Id);
        if (percent is { } shown) { cancellation = new CancellationTokenSource(); ShowSelected(); ShowProgress(shown, line ?? ""); }
        SetIdle(idle);
    }

    private void ShowSelected()
    {
        var source = Selected;
        statuses.TryGetValue(source.Id, out var value);
        title.Text = source.Venue ?? source.Label; description.Text = source.Description;
        var installed = value?.Installed;
        bool pack = source.Kind == CustomTrackKind.Pack, update = value?.Update == true;
        // A track pack published on GRID2VR's releases is downloaded by Install; no file to choose.
        var download = value?.SourceFolder is null ? value?.Download : null;
        bool available = value?.SourceFolder is not null || download is not null;
        status.Ready = installed is not null;
        status.Text = installed is not null ? (update ? "Installed · Update available" : "Installed · Ready offline") : !available ? "Needs " + source.SourceName : "Not installed";
        // The checkbox starts at the installed quality whenever another track is shown.
        if (qualityShownFor != source.Id || value is null) { highQuality.Checked = installed?.HighQuality ?? false; if (value is not null) qualityShownFor = source.Id; }
        // A track pack's quality is the pack's own.
        VerticalStack.SetShown(highQuality, !IsWorking && !pack);
        hint.Text = pack
            ? installed is not null
                ? $"Installed {installed.Built:g} · {installed.Bytes / (1024.0 * 1024):N0} MB" + (value?.SourceFolder is { } packFrom ? " · from " + packFrom : "") +
                  (!update ? (source.Venue != null ? ". Manage applies to this layout only." : ". Use Manage to reinstall or uninstall.")
                   : download is not null ? $". Track pack {download.Version} is on GRID2VR's releases: install it to update ({DownloadSize(download)} download)."
                   : ". This track pack differs from the installed one: install it to update.")
                : value?.SourceFolder is { } packPath
                    ? $"Install this track from its track pack (about 1 minute, about 550 MB). It copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. Found: {packPath}. Installed tracks work offline."
                    : download is not null
                    ? $"Install downloads this track's pack ({DownloadSize(download)}) from GRID2VR's releases, then copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 2 minutes and 550 MB. Installed tracks work offline."
                    : $"Install this track from its track pack: choose the pack's .zip file, or the folder with its {CustomTracks.PackManifestName}. GRID 2 itself is not changed."
            : installed is not null
            ? $"Built {installed.Built:g} · {(installed.HighQuality ? "High quality assets" : "Standard quality")} · {installed.Bytes / (1024.0 * 1024):N0} MB" + (value?.SourceFolder is { } from ? " · from " + from : "") +
              ". Use Manage to rebuild or uninstall" + (installed.HighQuality != highQuality.Checked ? "; rebuild to apply the quality selected below." : ".")
            : value?.SourceFolder is { } path
                ? $"Build this track from your own {source.SourceName} files (about 2 minutes, about 500 MB). Found: {path}. Installed tracks work offline."
                : $"Build this track from your own {source.SourceName} files. {source.SourceName} was not found in your Steam libraries: install it, or choose its folder.";
        install.Text = pack ? (update ? "Install update…" : "Install…") : "Build and install…";
        chooseSource.Text = folder.Text = pack ? "Choose track pack…" : "Choose Assetto Corsa folder…";
        rebuild.Text = pack ? "Reinstall from track pack…" : "Rebuild from source…";
        stop.Text = pack ? "Stop install" : "Stop build";
        CustomCondition[] offered = value is null ? [CustomTracks.Daylight] : CustomTracks.Available(value);
        bool wasLoading = loading; loading = true;
        try
        {
            conditions.Items.Clear(); conditions.Items.AddRange(offered);
            conditions.SelectedItem = offered.FirstOrDefault(c => c.Id == preferredCondition) ?? offered[0];
        }
        finally { loading = wasLoading; }
        VerticalStack.SetShown(conditionsRow, offered.Length > 1);
        UpdateInstallActions();
        chooseSource.Visible = installed is null && !IsWorking;
        manage.Text = source.Venue == null ? "Manage…" : "Manage layout…";
        manage.Visible = installed is not null && !IsWorking;
        stop.Visible = IsWorking;
        VerticalStack.SetShown(progress, IsWorking); VerticalStack.SetShown(progressText, IsWorking);
        if (IsWorking) progress.Height = LauncherAppearance.Px(this, 18);
        list.Invalidate(); downloads.Invalidate();
    }

    private static string DownloadSize(TrackPackDownload download) => $"{Math.Ceiling(download.Asset.Size / 1_000_000d):0} MB";

    private void ShowProgress(int percent, string line)
    {
        progress.Value = Math.Clamp(percent, 0, 100);
        progressText.Text = $"{percent}% · " + (line.Length > 120 ? line[..120] + "…" : line);
    }

    private async Task InstallAll()
    {
        if (IsWorking || !idle) return;
        var pending = CustomTracks.PendingLayouts(Selected, statuses);
        if (pending.Length == 0) return;
        var names = string.Join(", ", pending.Select(p => p.Source.LayoutName));
        var bytes = pending.Sum(p => p.Download?.Asset.Size ?? 0);
        var from = bytes > 0 ? $"Download up to {Math.Ceiling(bytes / 1_000_000d):0} MB." : "Use local track packs.";
        var question = $"Install or update {names}?\n\n{from} Layouts already up to date will be skipped. " +
            "Keep GRID 2 closed while the launcher copies and patches files from your game. You can stop and keep completed layouts.";
        if (MessageBox.Show(this, question, $"Install all layouts — {Selected.Venue}", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        await RunInstall(pending, "Checking track packs…");
    }

    private async Task Build()
    {
        if (IsWorking || !idle) return;
        var source = Selected;
        statuses.TryGetValue(source.Id, out var value);
        if (value?.SourceFolder is null && value?.Download is null) { await ChooseSource(); statuses.TryGetValue(source.Id, out value); if (value?.SourceFolder is null && value?.Download is null) return; }
        var rebuild = value.Installed is not null;
        bool pack = source.Kind == CustomTrackKind.Pack;
        var download = value.SourceFolder is null ? value.Download : null;
        var shared = CustomTracks.Sharing(source);
        string also = shared.Length > 0 ? $" {string.Join(" and ", shared.Select(s => s.Label))} is built at the same time." : "";
        bool hq = highQuality.Checked && !pack;
        string quality = hq ? "\n\nHigh quality assets: source texture resolutions. Uses more disk space, GPU memory and game memory, especially in VR."
            : "\n\nStandard quality.";
        var question = download is not null
            ? $"{(rebuild ? "Reinstall" : "Install")} {source.RouteLabel}?\n\nGRID2VR downloads its track pack {download.Version} ({DownloadSize(download)}) from GRID2VR's releases, then copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 2 minutes and 550 MB. Keep GRID 2 closed until it finishes."
            : pack
            ? $"{(rebuild ? "Reinstall" : "Install")} {source.Label} from its track pack?\n\n{value.SourceFolder}\n\nIt copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. About 1 minute and 550 MB. Keep GRID 2 closed until it finishes."
            : $"{(rebuild ? "Rebuild" : "Build and install")} {source.Label} from your {source.SourceName} files?{also}{quality}\n\n{value.SourceFolder}\n\nAbout 2 minutes and {(hq ? "1 GB" : "500 MB")}. Keep GRID 2 closed until it finishes.";
        if (MessageBox.Show(this, question + (rebuild ? " The installed copy is replaced only after the new one is complete." : ""),
                (pack ? (rebuild ? "Reinstall " : "Install ") : rebuild ? "Rebuild " : "Build ") + source.Label, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        await RunInstall([value], download is not null ? "Downloading the track pack…" : pack ? "Checking the track pack…" : "Checking your source files…", hq);
    }

    private async Task RunInstall(CustomTrackStatus[] pending, string message, bool hq = false)
    {
        using var stopToken = new CancellationTokenSource(); cancellation = stopToken;
        ShowSelected(); ShowProgress(0, message); SetIdle(idle); Changed?.Invoke(this, EventArgs.Empty);
        var source = pending[0].Source;
        string? failure = null;
        try
        {
            for (int i = 0; i < pending.Length; i++)
            {
                stopToken.Token.ThrowIfCancellationRequested();
                source = pending[i].Source;
                var prefix = pending.Length == 1 ? "" : $"{i + 1}/{pending.Length} · {source.LayoutName} · ";
                var report = new Progress<(int Percent, string Line)>(p =>
                {
                    if (!IsDisposed && cancellation == stopToken) ShowProgress(p.Percent, prefix + p.Line);
                });
                await Task.Run(() => source.Kind == CustomTrackKind.Pack
                    ? CustomTracks.InstallPack(root, source, report, stopToken.Token)
                    : CustomTracks.Build(root, source, report, stopToken.Token, hq));
            }
        }
        catch (OperationCanceledException)
        {
            failure = pending.Length > 1 ? "Installation stopped. Completed layouts were kept."
                : $"{source.RouteLabel} {(source.Kind == CustomTrackKind.Pack ? "installation" : "build")} stopped. Any installed copy was kept.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            failure = pending.Length > 1 ? $"{source.LayoutName} could not be installed. Completed layouts were kept.\n\n{error.Message}" : error.Message;
        }
        finally { cancellation = null; }
        if (IsDisposed) return;
        await RefreshStatuses(); SetIdle(idle);
        if (failure is not null) MessageBox.Show(this, failure, source.Label, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private async Task ChooseSource()
    {
        if (IsWorking) return;
        var source = Selected;
        if (source.Kind == CustomTrackKind.Pack)
        {
            // The pack's .zip, or track-pack.json inside an unpacked pack folder.
            using var file = new OpenFileDialog { Title = $"Choose the {source.Label} track pack", Filter = $"GRID2VR track pack (*.zip; {CustomTracks.PackManifestName})|*.zip;{CustomTracks.PackManifestName}", CheckFileExists = true };
            if (file.ShowDialog(this) != DialogResult.OK) return;
            try { await Task.Run(() => CustomTracks.ChoosePack(root, source, file.FileName)); }
            catch (IOException error) { MessageBox.Show(this, error.Message, source.Label, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            await RefreshStatuses();
            return;
        }
        using var dialog = new FolderBrowserDialog { Description = $"Choose your {source.SourceName} folder (it contains content\\tracks\\{source.SourceTrack})", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { await Task.Run(() => CustomTracks.ChooseFolder(root, source, dialog.SelectedPath)); }
        catch (IOException error) { MessageBox.Show(this, error.Message, source.Label, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        await RefreshStatuses();
    }

    private async Task Uninstall()
    {
        if (IsWorking || !idle) return;
        var source = Selected;
        var shared = CustomTracks.Sharing(source);
        string also = shared.Length > 0 ? $" This also uninstalls {string.Join(" and ", shared.Select(s => s.Label))}, built together with it." : "";
        var kept = source.Kind == CustomTrackKind.Pack
            ? "GRID 2, your saves and the track pack are unchanged, and you can install it again later."
            : $"Your {source.SourceName} installation, GRID 2 and your saves are unchanged, and you can build it again later.";
        if (MessageBox.Show(this, $"Uninstall {source.RouteLabel}?{also} {kept}",
                "Uninstall " + source.RouteLabel, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        try { await Task.Run(() => CustomTracks.Remove(root, source)); }
        catch (IOException error) { MessageBox.Show(this, error.Message, source.Label, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        await RefreshStatuses();
    }

    private void DrawTrack(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || sender is not ListBox tracks || tracks.Items[e.Index] is not CustomTrackSource source) return;
        e.DrawBackground();
        statuses.TryGetValue(source.Id, out var value);
        var state = value is null ? "Checking…" : value.Installed is not null ? (value.Update ? "Update available" : "Installed")
            : value.SourceFolder is null && value.Download is null ? "Needs " + source.SourceName : "Not installed";
        var summary = source.Summary;
        if (source.Venue != null)
        {
            var routes = Listed().Where(s => s.BrowserKey == source.BrowserKey).ToArray();
            int installed = routes.Count(s => statuses.GetValueOrDefault(s.Id)?.Installed != null);
            summary = routes.Length > 1 ? $"{routes.Length} layouts" : $"{source.LayoutName} · {source.Summary}";
            if (routes.Length > 1)
            {
                state = installed == 0 ? "Not installed" : installed < routes.Length ? $"{installed} of {routes.Length} installed"
                    : routes.Any(s => statuses.GetValueOrDefault(s.Id)?.Update == true) ? "Update available" : "Installed";
            }
        }
        var pad = LauncherAppearance.Px(this, 8); var line = (int)Math.Ceiling(Font.GetHeight());
        var bounds = new Rectangle(e.Bounds.Left + pad, e.Bounds.Top + pad, e.Bounds.Width - pad * 2, line);
        using var bold = new Font(Font, FontStyle.Bold);
        const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var ink = e.State.HasFlag(DrawItemState.Selected) && !SystemInformation.HighContrast && e.BackColor.GetBrightness() < .5f
            ? Color.White : e.ForeColor;
        TextRenderer.DrawText(e.Graphics, source.Venue ?? source.Label, bold, bounds, ink, flags);
        bounds.Offset(0, line + 2); TextRenderer.DrawText(e.Graphics, summary, Font, bounds, ink, flags);
        bounds.Offset(0, line + 2); TextRenderer.DrawText(e.Graphics, state, Font, bounds, ink, flags);
    }

    // List beside the detail when there is room; above it otherwise.
    private sealed class TrackBrowser : Panel
    {
        private readonly Label manual = new() { Text = "Manual install", Tag = "section", TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label divider = new() { BorderStyle = BorderStyle.Fixed3D };
        private readonly ListBox list, downloads;
        private readonly SectionHeader header;
        private readonly VerticalStack detail; private readonly Func<int> rowHeight; private bool arranging;
        internal TrackBrowser(ListBox list, ListBox downloads, SectionHeader header, VerticalStack detail, Func<int> rowHeight)
        {
            this.downloads = downloads; this.header = header;
            this.list = list; this.detail = detail; this.rowHeight = rowHeight; Margin = new Padding(0, 0, 0, 12); TabStop = false;
            manual.Font = header.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            header.AutoSize = false;
            Controls.AddRange([manual, list, divider, header, downloads, detail]);
            detail.SizeChanged += (_, _) => PerformLayout();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (arranging || ClientSize.Width <= 0) return;
            arranging = true;
            try
            {
                var gap = LauncherAppearance.Px(this, 20);
                // Not ListBox.GetItemHeight: during handle (re)creation the native list is still being
                // refilled and that call fails (Win32Exception 0 with three tracks in the preview).
                var wide = ClientSize.Width >= LauncherAppearance.Px(this, 620);
                var listWidth = wide ? Math.Min(LauncherAppearance.Px(this, 240), ClientSize.Width / 3) : ClientSize.Width;
                var heading = Math.Max(header.PreferredSize.Height, LauncherAppearance.Px(this, 32));
                manual.SetBounds(0, 0, listWidth, heading);
                list.SetBounds(0, manual.Bottom, listWidth, list.Items.Count * rowHeight() + 4);
                var hasDownloads = downloads.Items.Count > 0;
                divider.Visible = header.Visible = hasDownloads;
                downloads.Visible = hasDownloads && !header.Collapsed;
                divider.SetBounds(0, list.Bottom + gap / 2, listWidth, 2);
                header.SetBounds(0, divider.Bottom, listWidth, heading);
                downloads.SetBounds(0, header.Bottom, listWidth, downloads.Items.Count * rowHeight() + 4);
                var listHeight = !hasDownloads ? list.Bottom : header.Collapsed ? header.Bottom : downloads.Bottom;
                var left = wide ? listWidth + gap : 0; var top = wide ? 0 : listHeight + gap;
                detail.SetBounds(left, top, Math.Max(1, ClientSize.Width - left), detail.Height);
                detail.PerformLayout();
                Height = Math.Max(wide ? listHeight : 0, top + detail.Height);
            }
            finally { arranging = false; }
        }
        public override Size GetPreferredSize(Size proposedSize) => new(Width, Height);
    }
}

// Status headline: green when the track is ready, in either theme.
internal sealed class TrackStatusLabel : Label
{
    private bool ready;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Ready { get => ready; set { ready = value; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var dark = BackColor.GetBrightness() < 0.5f;
        var color = !ready ? ForeColor : dark ? Color.FromArgb(0x7C, 0xD9, 0x92) : Color.FromArgb(0x1E, 0x7B, 0x34);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical), color,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
    }
}
