namespace GRID2VR;

// Launcher-tab CUSTOM tracks panel, modelled on DiRT2VR's launcher/CustomTrackPanel.vb:
// a toggle, the supported tracks with their status, and the selected track's detail
// with Build and install / Manage / Stop build. While the toggle is on, the selected
// custom track replaces the Event/Track choice for Practice and Race; turning it off
// restores the original selection.
internal sealed class CustomTrackPanel : VerticalStack
{
    internal event EventHandler? Changed;
    private readonly CustomTrackLibrary library;
    private readonly CustomTrackActions installs;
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
    private bool idle = true, loading;

    internal CustomTrackPanel(string launcherRoot)
    {
        Name = "CustomTrackPanel";
        library = new CustomTrackLibrary(launcherRoot); installs = new CustomTrackActions(launcherRoot, library, this);
        library.Refreshed += () => { SyncList(); ShowSelected(); Changed?.Invoke(this, EventArgs.Empty); };
        library.Progressed += ShowProgress;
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
        folder.Click += async (_, _) => await installs.ChooseSource(Selected);
        uninstall.Click += async (_, _) => { if (idle) await installs.Uninstall(Selected); };
        install.Click += async (_, _) => await Build();
        installAll.Click += async (_, _) => { if (!idle) return; await installs.InstallAll(Selected, Started); if (!IsDisposed) SetIdle(idle); };
        chooseSource.Click += async (_, _) => await installs.ChooseSource(Selected);
        manage.Click += (_, _) => menu.Show(manage, new Point(0, manage.Height));
        stop.Click += (_, _) => { stop.Enabled = false; library.Stop(); };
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
        Disposed += (_, _) => { library.Dispose(); menu.Dispose(); if (browser.Parent is null) browser.Dispose(); };
        SyncList(); ShowSelected();
    }

    // Every row: name, summary and status lines plus padding.
    private int RowHeight() => (int)Math.Ceiling(Font.GetHeight() * 3 + LauncherAppearance.Px(this, 18));
    internal bool CustomEnabled => toggle.Checked;
    internal bool IsWorking => library.IsWorking;
    internal CustomTrackSource Selected => layouts.SelectedItem as CustomTrackSource ?? downloads.SelectedItem as CustomTrackSource ?? list.SelectedItem as CustomTrackSource ?? CustomTracks.Supported[0];
    internal bool SelectedInstalled => library.Installed(Selected);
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

    internal string LaunchBlockReason() => CustomEnabled ? library.LaunchBlockReason(Selected) : "";

    internal void SetIdle(bool value)
    {
        idle = value;
        toggle.Enabled = value && !IsWorking;
        list.Enabled = downloads.Enabled = DownloadHeader.Enabled = !IsWorking;
        layouts.Enabled = conditions.Enabled = value && !IsWorking;
        chooseSource.Enabled = manage.Enabled = highQuality.Enabled = value && !IsWorking;
        UpdateInstallActions();
        stop.Enabled = library.CanStop;
    }

    private void UpdateInstallActions()
    {
        var current = library.Status(Selected);
        install.Visible = !IsWorking && (current?.Installed is null || current.Update);
        install.Enabled = idle && !IsWorking && new CustomTrackText(Selected, current).Available;
        bool pending = !IsWorking && library.PendingLayouts(Selected).Length > 0;
        installAll.Visible = pending;
        installAll.Enabled = idle && pending;
    }

    internal Task RefreshStatuses() => library.Refresh();

    private void SelectLayout(CustomTrackSource row, CustomTrackSource? keep)
    {
        bool wasLoading = loading; loading = true;
        try
        {
            layouts.Items.Clear();
            VerticalStack.SetShown(layoutRow, row.Venue != null);
            if (row.Venue == null) return;
            var options = library.Layouts(row);
            layouts.Items.AddRange(options);
            layouts.SelectedItem = keep ?? options.FirstOrDefault(library.Installed) ?? row;
        }
        finally { loading = wasLoading; }
    }

    // The listed tracks follow their statuses (CustomTracks.Listed); the selection is kept when it
    // stays listed, and a saved track that just became listed is selected.
    private void SyncList()
    {
        static void Fill(ListBox target, CustomTrackSource[] rows)
        {
            if (target.Items.Cast<CustomTrackSource>().SequenceEqual(rows)) return;
            target.BeginUpdate();
            try { target.Items.Clear(); target.Items.AddRange(rows); }
            finally { target.EndUpdate(); }
        }
        var sources = library.Listed().ToArray();
        var rows = sources.DistinctBy(s => s.BrowserKey).ToArray();
        var visible = DownloadHeader.Collapsed ? sources.Where(s => !CustomTrackLibrary.Supplied(s)).ToArray() : sources;
        var wanted = visible.FirstOrDefault(s => s.Id == requestedTrack)
            ?? (visible.Contains(Selected) ? Selected : visible.FirstOrDefault(s => s.BrowserKey == Selected.BrowserKey) ?? visible[0]);
        var row = rows.First(s => s.BrowserKey == wanted.BrowserKey);
        bool wasLoading = loading; loading = true;
        try
        {
            Fill(list, rows.Where(s => !CustomTrackLibrary.Supplied(s)).ToArray());
            Fill(downloads, rows.Where(CustomTrackLibrary.Supplied).ToArray());
            var target = CustomTrackLibrary.Supplied(row) ? downloads : list;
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
        library.Preview(value); SyncList(); Load(enabled, value.Source.Id);
        if (percent is { } shown) { library.Preview(value, working: true); ShowSelected(); ShowProgress(shown, line ?? ""); }
        SetIdle(idle);
    }

    private void ShowSelected()
    {
        var source = Selected;
        var value = library.Status(source); var installed = value?.Installed;
        var text = new CustomTrackText(source, value);
        title.Text = text.Title; description.Text = source.Description;
        status.Ready = installed is not null; status.Text = text.Status;
        // The checkbox starts at the installed quality whenever another track is shown.
        if (qualityShownFor != source.Id || value is null) { highQuality.Checked = installed?.HighQuality ?? false; if (value is not null) qualityShownFor = source.Id; }
        // A track pack's quality is the pack's own.
        VerticalStack.SetShown(highQuality, !IsWorking && source.Kind != CustomTrackKind.Pack);
        hint.Text = text.Hint(highQuality.Checked);
        install.Text = text.Install;
        chooseSource.Text = folder.Text = text.Choose;
        rebuild.Text = text.Rebuild;
        stop.Text = text.Stop;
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
        manage.Text = text.Manage;
        manage.Visible = installed is not null && !IsWorking;
        stop.Visible = IsWorking;
        VerticalStack.SetShown(progress, IsWorking); VerticalStack.SetShown(progressText, IsWorking);
        if (IsWorking) progress.Height = LauncherAppearance.Px(this, 18);
        list.Invalidate(); downloads.Invalidate();
    }

    private void ShowProgress(int percent, string line)
    {
        progress.Value = Math.Clamp(percent, 0, 100);
        progressText.Text = CustomTrackText.Progress(percent, line);
    }

    private async Task Build()
    {
        if (!idle) return;
        await installs.Install(Selected, highQuality.Checked, Started);
        if (!IsDisposed) SetIdle(idle);
    }

    private void Started() { ShowSelected(); SetIdle(idle); Changed?.Invoke(this, EventArgs.Empty); }

    private void DrawTrack(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || sender is not ListBox tracks || tracks.Items[e.Index] is not CustomTrackSource source) return;
        e.DrawBackground();
        var (summary, state) = CustomTrackText.Row(library, source);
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
