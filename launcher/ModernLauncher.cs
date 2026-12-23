using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace GRID2VR;

// The way into the WPF window. Nothing here names a WPF type, so the launcher's other modes and
// Classic never load WPF.
internal static class ModernLauncher
{
    // The window named for this run, otherwise the one chosen in the settings.
    public static bool Wanted(string[] args, SessionClient client)
    {
        if (args is ["--modern"]) return true;
        if (args is ["--classic"]) return false;
        try { return client.Load().ModernInterface; }
        catch (Exception) { return true; } // The window itself reports settings that cannot be read.
    }

    // Null after a normal run; otherwise why the window could not open, for Classic to show.
    // retry: the player asked for this window, so an earlier failure does not count.
    public static string? Run(SessionClient client, bool retry = false)
    {
        // A graphics driver can end the process without an error to catch. Only this file tells.
        if (!retry && OpeningFailed(client))
        {
            Opened(client);
            return "The new launcher window did not finish opening last time, so Classic opened instead. " + Stay;
        }
        try { Write(OpeningPath(client), Environment.ProcessId.ToString()); Open(client); return null; }
        catch (Exception error)
        {
            Log(client, error);
            return "The new launcher window could not open, so Classic opened instead. " + error.Message.Trim() + " " + Stay;
        }
        finally { Opened(client); }
    }
    private const string Stay = "The next start tries it again. To stay with Classic, turn Modern interface off under Settings in Advanced view, and save.";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Open(SessionClient client) => Wpf.ShellWindow.Run(client);

    internal static string OpeningPath(SessionClient client) => Path.Combine(client.Artifacts, "launcher-window-opening.txt");
    // The window is on screen, or it failed with an error.
    public static void Opened(SessionClient client)
    {
        try { File.Delete(OpeningPath(client)); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
    private static bool OpeningFailed(SessionClient client)
    {
        try
        {
            if (!File.Exists(OpeningPath(client))) return false;
            // Another launcher may be opening its window right now.
            if (!int.TryParse(File.ReadAllText(OpeningPath(client)), out var id) || id == Environment.ProcessId) return true;
            using var other = Process.GetProcessById(id); using var self = Process.GetCurrentProcess();
            return other.ProcessName != self.ProcessName;
        }
        catch (ArgumentException) { return true; } // That process is gone.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    // Only the latest error is kept.
    public static void Log(SessionClient client, Exception error) =>
        Write(Path.Combine(client.Artifacts, "launcher-window-error.txt"), $"{DateTime.UtcNow:O} GRID2VR {Updates.CurrentVersion}{Environment.NewLine}{error}");
    private static void Write(string path, string text)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
}
