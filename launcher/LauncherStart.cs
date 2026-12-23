using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace GRID2VR;

// The way into the launcher window. Nothing outside Open names a WPF type, so the launcher's other
// modes never load WPF.
internal static class LauncherStart
{
    public static void Run(SessionClient client)
    {
        var software = OpeningFailed(client);
        Write(OpeningPath(client), Environment.ProcessId.ToString());
        try { Open(client, software); }
        catch (Exception error)
        {
            Log(client, error);
            throw new IOException($"The launcher window could not open. {error.Message.Trim()}\n\nDetails: {ErrorPath(client)}", error);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Open(SessionClient client, bool software) => Wpf.ShellWindow.Run(client, software);

    // A graphics driver can end the process without an error to catch, before the window is on
    // screen. Only this file tells: it holds the process that is opening its window. The next start
    // then draws without the graphics card, and does so until the next version.
    internal static string OpeningPath(SessionClient client) => Path.Combine(client.Artifacts, "launcher-window-opening.txt");
    // The window is on screen.
    public static void Opened(SessionClient client, bool software)
    {
        if (software) { Write(OpeningPath(client), Updates.CurrentVersion); return; }
        try { File.Delete(OpeningPath(client)); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
    internal static bool OpeningFailed(SessionClient client)
    {
        try
        {
            if (!File.Exists(OpeningPath(client))) return false;
            var text = File.ReadAllText(OpeningPath(client));
            if (!int.TryParse(text, out var id)) return text == Updates.CurrentVersion;
            if (id == Environment.ProcessId) return true;
            // Another launcher may be opening its window right now.
            using var other = Process.GetProcessById(id); using var self = Process.GetCurrentProcess();
            return other.ProcessName != self.ProcessName;
        }
        catch (ArgumentException) { return true; } // That process is gone.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    private static string ErrorPath(SessionClient client) => Path.Combine(client.Artifacts, "launcher-window-error.txt");
    // Only the latest error is kept.
    public static void Log(SessionClient client, Exception error) =>
        Write(ErrorPath(client), $"{DateTime.UtcNow:O} GRID2VR {Updates.CurrentVersion}{Environment.NewLine}{error}");
    private static void Write(string path, string text)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
}
