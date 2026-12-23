namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;

/// <summary>Finding and installing a new version. System shows it, and Help and about, which Simple view also has.</summary>
internal sealed partial class UpdatesView : UserControl
{
    private Shell shell = null!;
    private bool showing;

    public UpdatesView() => InitializeComponent();

    internal void Attach(Shell owner)
    {
        shell = owner;
        ReturnStable.Visibility = DrivePage.Shown(BuildInfo.Channel == "Experimental");
        UpdatesAtStartup.Ticked += value => { if (!showing) owner.Updating.SetCheckAtStartup(value); };
        UpdatesExperimental.Ticked += async value => { if (!showing) await owner.Updating.SetExperimental(value); };
        owner.Updating.Changed += Draw; Draw();
    }

    private void Draw()
    {
        var updates = shell.Updating;
        showing = true;
        try { UpdatesAtStartup.IsChecked = updates.Preferences.CheckAtStartup; UpdatesExperimental.IsChecked = updates.Preferences.Experimental; }
        finally { showing = false; }
        if (UpdateStatus.Text != updates.Status) UpdateStatus.Text = updates.Status; // Not read out again.
        CheckUpdates.IsEnabled = UpdatesExperimental.IsEnabled = !updates.Working;
        InstallUpdate.IsEnabled = updates.CanInstall; ReturnStable.IsEnabled = updates.CanReturnStable; ReleaseNotes.IsEnabled = updates.CanOpenNotes;
        UpdateProgress.Visibility = DrivePage.Shown(updates.Downloaded is not null); UpdateBar.Value = updates.Downloaded ?? 0;
    }

    private async void CheckClick(object sender, RoutedEventArgs e) => await shell.Updating.Check();
    private async void InstallClick(object sender, RoutedEventArgs e) => await shell.InstallUpdate();
    private void CancelUpdateClick(object sender, RoutedEventArgs e) => shell.Updating.Cancel();
    private async void StableClick(object sender, RoutedEventArgs e) => await shell.Updating.ReturnStable(candidate =>
        shell.Ask("Return to stable", $"Install Stable {candidate.Tag}?", "This may be an older version. Settings and careers are kept.", "Use stable"));
    private void NotesClick(object sender, RoutedEventArgs e) { if (shell.Updating.Release is { } release) shell.Browse(release.Page.AbsoluteUri); }
    private void ReleasesClick(object sender, RoutedEventArgs e) => shell.Browse(Updates.Repository + "/releases");
}
