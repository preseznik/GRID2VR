namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

/// <summary>The custom track in place of the game's tracks, and its installation. The words, the
/// rules and the installation are Classic's own (CustomTrackLibrary); this only shows them.</summary>
internal sealed partial class CustomTracksView : UserControl
{
    // One browser row: a track, or a venue with several layouts.
    private sealed record Row(CustomTrackSource Source, string Title, string Summary, string State, string Group);

    private Shell shell = null!;
    private Row[] rows = [];
    private bool showing;
    private bool highQuality;
    private string? qualityFor;

    public CustomTracksView() { showing = true; InitializeComponent(); showing = false; }

    internal void Attach(Shell owner) { shell = owner; shell.Library.Progressed += ShowProgress; }

    internal void Show(LauncherState now)
    {
        showing = true;
        try
        {
            var library = shell.Library; var selected = shell.CustomTrack;
            Row[] listed = [.. library.Listed().DistinctBy(s => s.BrowserKey).OrderBy(CustomTrackLibrary.Supplied).Select(s =>
            {
                var (summary, state) = CustomTrackText.Row(library, s);
                return new Row(s, s.Venue ?? s.Label, summary, state, CustomTrackLibrary.Supplied(s) ? "In-app download" : "Manual install");
            })];
            if (!listed.SequenceEqual(rows))
            {
                rows = listed;
                var view = new ListCollectionView(rows); view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Row.Group)));
                CustomTrackList.ItemsSource = view;
            }
            var row = rows.FirstOrDefault(r => r.Source.BrowserKey == selected?.BrowserKey);
            if (!Equals(CustomTrackList.SelectedItem, row)) { CustomTrackList.SelectedItem = row; if (row is not null) CustomTrackList.ScrollIntoView(row); }
            var working = library.IsWorking; var change = now.Editable && !working;
            CustomTrackList.IsEnabled = change;
            CustomTrackDetail.Visibility = DrivePage.Shown(selected is not null);
            if (selected is null) return;

            var status = library.Status(selected); var text = new CustomTrackText(selected, status); var installed = status?.Installed;
            // The checkbox starts at the installed quality whenever another track is shown.
            if (qualityFor != selected.Id || status is null) { highQuality = installed?.HighQuality ?? false; if (status is not null) qualityFor = selected.Id; }
            CustomTrackTitle.Text = text.Title; CustomTrackDescription.Text = selected.Description;
            CustomTrackStatus.Text = status is null ? "Checking…" : text.Status;
            CustomTrackHint.Text = status is null ? "" : text.Hint(highQuality);
            CustomTrackHint.Visibility = CustomTrackActions.Visibility = DrivePage.Shown(status is not null);
            var layouts = library.Layouts(selected);
            DrivePage.Fill(CustomTrackLayout, layouts, s => s.Id == selected.Id);
            CustomTrackLayoutRow.Visibility = DrivePage.Shown(selected.Venue is not null);
            var offered = shell.CustomConditions;
            DrivePage.Fill(CustomTrackConditions, offered, c => c.Id == shell.CustomCondition);
            CustomTrackConditionsRow.Visibility = DrivePage.Shown(offered.Length > 1);
            CustomTrackChoices.Visibility = DrivePage.Shown(selected.Venue is not null || offered.Length > 1);
            CustomTrackLayout.IsEnabled = CustomTrackConditions.IsEnabled = change;

            CustomTrackHighQuality.IsChecked = highQuality; CustomTrackHighQuality.IsEnabled = change;
            CustomTrackHighQuality.Visibility = DrivePage.Shown(!working && status is not null && selected.Kind != CustomTrackKind.Pack);
            BuildCustomTrack.Content = text.Install; BuildCustomTrack.IsEnabled = change && text.Available;
            BuildCustomTrack.Visibility = DrivePage.Shown(!working && (installed is null || status!.Update));
            var pending = !working && library.PendingLayouts(selected).Length > 0;
            InstallAllLayouts.Visibility = DrivePage.Shown(pending); InstallAllLayouts.IsEnabled = change && pending;
            ChooseCustomTrackSource.Content = ManageCustomTrackSource.Header = text.Choose;
            ChooseCustomTrackSource.Visibility = DrivePage.Shown(!working && installed is null); ChooseCustomTrackSource.IsEnabled = change;
            ManageCustomTrack.Content = text.Manage; RebuildCustomTrack.Header = text.Rebuild;
            ManageCustomTrack.Visibility = DrivePage.Shown(!working && installed is not null); ManageCustomTrack.IsEnabled = change;
            StopCustomTrack.Content = text.Stop; StopCustomTrack.IsEnabled = library.CanStop;
            StopCustomTrack.Visibility = CustomTrackProgressPart.Visibility = DrivePage.Shown(working);
        }
        finally { showing = false; }
    }

    internal void ShowProgress(int percent, string line)
    {
        CustomTrackProgress.Value = Math.Clamp(percent, 0, 100);
        CustomTrackProgressText.Text = CustomTrackText.Progress(percent, line);
    }

    private void TrackChanged(object sender, SelectionChangedEventArgs e)
    {
        if (showing || CustomTrackList.SelectedItem is not Row row) return;
        var layouts = shell.Library.Layouts(row.Source);
        shell.SelectCustomTrack(layouts.FirstOrDefault(shell.Library.Installed) ?? row.Source);
    }
    private void LayoutChanged(object sender, SelectionChangedEventArgs e) { if (!showing && CustomTrackLayout.SelectedItem is CustomTrackSource source) shell.SelectCustomTrack(source); }
    private void ConditionsChanged(object sender, SelectionChangedEventArgs e) { if (!showing && CustomTrackConditions.SelectedItem is CustomCondition item) shell.Edit(c => c with { CustomConditions = item.Id }); }
    private void QualityChanged(object sender, RoutedEventArgs e) { if (highQuality == CustomTrackHighQuality.IsChecked) return; highQuality = !highQuality; shell.Refresh(); }

    private void InstallClick(object sender, RoutedEventArgs e) => shell.CustomTrackWork(source => shell.Installs.Install(source, highQuality, shell.Refresh));
    private void InstallAllClick(object sender, RoutedEventArgs e) => shell.CustomTrackWork(source => shell.Installs.InstallAll(source, shell.Refresh));
    private void ChooseClick(object sender, RoutedEventArgs e) => shell.CustomTrackWork(shell.Installs.ChooseSource);
    private void UninstallClick(object sender, RoutedEventArgs e) => shell.CustomTrackWork(shell.Installs.Uninstall);
    private void StopClick(object sender, RoutedEventArgs e) { shell.Library.Stop(); shell.Refresh(); }
    private void ManageClick(object sender, RoutedEventArgs e)
    {
        var menu = ManageCustomTrack.ContextMenu!;
        menu.PlacementTarget = ManageCustomTrack; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true;
    }
}
