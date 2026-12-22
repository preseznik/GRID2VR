using System.Diagnostics;
using System.Text.Json;

namespace GRID2VR;

internal sealed record UpdatePreferences(bool CheckAtStartup = true, bool Experimental = false)
{
    public static UpdatePreferences Load(string root)
    {
        var path = Path.Combine(AppPaths.Data(root), "update-preferences.json");
        if (!File.Exists(path)) return new();
        if (new FileInfo(path).Length > 4096) throw new IOException("Update settings exceed their size limit.");
        return JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(path)) ?? new();
    }
    public void Save(string root)
    {
        var path = Path.Combine(AppPaths.Data(root), "update-preferences.json");
        Updates.PlainPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

// Classic's view of the update flow, also in Help / About.
internal sealed class UpdatesPanel : UserControl
{
    private readonly CheckBox startup = new() { Text = "Check for updates at startup", AutoSize = true };
    private readonly CheckBox experimental = new() { Text = "Include experimental releases", AutoSize = true };
    private readonly Label status = new() { Name = "UpdateStatus", AutoSize = true };
    private readonly Button check = new() { Text = "Check for updates", AutoSize = true };
    private readonly Button install = new() { Text = "Download and install…", AutoSize = true };
    private readonly Button cancel = new() { Text = "Cancel download", AutoSize = true, Visible = false };
    private readonly Button notes = new() { Text = "Release notes", AutoSize = true };
    private readonly Button stable = new() { Text = "Return to stable…", AutoSize = true, Visible = BuildInfo.Channel == "Experimental" };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Visible = false };
    private bool showing;
    internal UpdateFlow Flow { get; }
    public event Action<AppRelease?>? UpdateAvailable { add => Flow.UpdateAvailable += value; remove => Flow.UpdateAvailable -= value; }
    public AppRelease? AvailableUpdate => Flow.AvailableUpdate;

    public UpdatesPanel(string path, bool about = false, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null)
    {
        Flow = new UpdateFlow(path, releaseCheck);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Dock = DockStyle.Top; Name = "Updates";
        var layout = new VerticalStack(); Controls.Add(layout);
        if (!about)
        {
            layout.Controls.Add(new Label { Text = "GRID2VR " + Updates.CurrentVersion, AutoSize = true });
            layout.Controls.Add(startup);
        }
        layout.Controls.Add(experimental);
        var actions=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Top, WrapContents=true };
        actions.Controls.AddRange([check,install,notes,stable,cancel]); layout.Controls.Add(actions);layout.Controls.Add(status);layout.Controls.Add(progress);
        var releases = new LinkLabel { Text = "GitHub releases", AutoSize = true };
        releases.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(Updates.Repository + "/releases") { UseShellExecute = true });
        if (!about) layout.Controls.Add(releases);
        layout.SizeChanged += (_, _) => status.MaximumSize = new(Math.Max(1, layout.Width - 10), 0);
        check.Click += async (_, _) => await Flow.Check(); install.Click += async (_, _) => await Flow.Download();
        cancel.Click += (_, _) => Flow.Cancel();
        notes.Click+=(_,_)=>{if(Flow.Release is { } release)Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri){UseShellExecute=true});};
        stable.Click += async (_, _) => await Flow.ReturnStable(candidate => MessageBox.Show(this,
            $"Install Stable {candidate.Tag}? This may be an older version. Settings and careers are kept.", "Return to stable", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
        startup.CheckedChanged += (_, _) => { if (!showing) Flow.SetCheckAtStartup(startup.Checked); };
        experimental.CheckedChanged += async (_, _) => { if (!showing) await Flow.SetExperimental(experimental.Checked); };
        Flow.Changed += Display; Display();
    }

    private void Display()
    {
        if (IsDisposed) return;
        showing = true;
        try { startup.Checked = Flow.Preferences.CheckAtStartup; experimental.Checked = Flow.Preferences.Experimental; }
        finally { showing = false; }
        if (status.Text != Flow.Status) status.Text = Flow.Status;
        check.Enabled = experimental.Enabled = !Flow.Working;
        notes.Enabled = Flow.CanOpenNotes; stable.Enabled = Flow.CanReturnStable; install.Enabled = Flow.CanInstall;
        progress.Value = Flow.Downloaded ?? 0; progress.Visible = cancel.Visible = Flow.Downloaded is not null;
    }

    public Task Start(bool checkAtStartup = true, bool forceCheck = false) => Flow.Start(checkAtStartup, forceCheck);
    internal void SetInstallBlock(string? reason) => Flow.SetInstallBlock(reason);
    internal void SetRelease(AppRelease? value) => Flow.SetRelease(value);

    protected override void Dispose(bool disposing)
    {
        if (disposing) Flow.Dispose();
        base.Dispose(disposing);
    }
}
