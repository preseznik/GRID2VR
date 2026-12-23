extern alias trackconverter;

namespace GRID2VR;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--self-test"]) return SelfTests.Run();
        // Child process of Build: the converter compiled into this launcher.
        if (args is ["--convert-track", var convertPack, var convertSource, var convertGame, var convertOutput, ..] && args.Length <= 6 && (args.Length == 5 || args[5] == "--high-quality-assets"))
            return CustomTracks.PackSource(convertPack) is { } convert
                ? trackconverter::GRID2VR.Tracks.TrackConverterCli.Run(["visual-probe", convertSource, convert.Layout, convertGame, convertOutput, .. args[5..]])
                : 2;
        // Child process of InstallPack: the converter's install-pack (copy, patch, hash-check).
        if (args is ["--install-pack", var installPack, var installGame, var installOutput])
            return trackconverter::GRID2VR.Tracks.TrackConverterCli.Run(["install-pack", installPack, installGame, installOutput]);
        // Same build/install/remove path as the CUSTOM tracks panel, for scripted use and checks;
        // install may name the track pack (.zip or folder), remembered as the panel's choice.
        if (args is ["--custom-track", "build" or "install" or "remove" or "status", var pack]) return CustomTracks.Command(SessionClient.FindRoot(AppContext.BaseDirectory), args[1], pack);
        if (args is ["--custom-track", "install", var fromPack, var fromPath]) return CustomTracks.Command(SessionClient.FindRoot(AppContext.BaseDirectory), "install", fromPack, from: fromPath);
        if (args is ["--custom-track", "build", var hqPack, "--high-quality-assets"]) return CustomTracks.Command(SessionClient.FindRoot(AppContext.BaseDirectory), "build", hqPack, highQuality: true);
        if (args.Length > 0 && args[0] is "--discover" or "--check-install" or "--check-uninstall" or "--setup" or "--verify-package" or "--migrate-from") return Installation.Command(args);
        if (args is ["--borderless-desktop" or "--borderless-vr-mirror", var desktopRun, var desktopPid, var desktopTicks])
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                return DesktopWindow.Watch(SessionClient.FindRoot(AppContext.BaseDirectory), desktopRun, int.Parse(desktopPid), long.Parse(desktopTicks), args[0] == "--borderless-vr-mirror");
            }
            catch { return 1; }
        }
        if (args is ["--watch-recenter", var run, var binding, var pid, var ticks])
        {
            try { return DeviceRecenter.Watch(SessionClient.FindRoot(AppContext.BaseDirectory), run, binding, int.Parse(pid), long.Parse(ticks)); }
            catch { return 1; } // Hidden helper must never interrupt the game with a dialog.
        }
        if (args.Length != 0 && args is not ["--preview-custom-tracks" or "--modern" or "--classic"]) return 1;
        // Set before SetColorMode creates a WinForms handle. Unattended previews must never wait in a dialog.
        if (args is ["--preview-custom-tracks"]) Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);
        if (args is ["--preview-custom-tracks"]) return CustomTracksTests.Preview();
        try
        {
            var root = SessionClient.FindRoot(AppContext.BaseDirectory);
            if (AppPaths.Packaged(root) && !PreparationCache.IsCurrent(root))
            {
                using var preparing = new PreparationForm(root);
                Application.Run(preparing);
                if (preparing.Failure is not null) throw preparing.Failure;
            }
            var client = new SessionClient(root);
            string? failure = null;
            if (ModernLauncher.Wanted(args, client))
            {
                failure = ModernLauncher.Run(client, retry: args is ["--modern"]);
                if (failure is null) return 0;
            }
            Application.Run(new MainForm(client) { StartNotice = failure });
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "GRID2VR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
