using System.Runtime.CompilerServices;

namespace GRID2VR;

// The way into the WPF window. Nothing here names a WPF type, so the launcher's other modes and
// Classic never load WPF.
internal static class ModernLauncher
{
    // Null after a normal run; otherwise why the window could not open, for Classic to show.
    public static string? Run(SessionClient client)
    {
        try { Open(client); return null; }
        catch (Exception error)
        {
            Log(client, error);
            return "The new launcher window could not open, so Classic opened instead. " + error.Message;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Open(SessionClient client) => Wpf.ShellWindow.Run(client);

    // Only the latest error is kept.
    public static void Log(SessionClient client, Exception error)
    {
        try { Directory.CreateDirectory(client.Artifacts); File.WriteAllText(Path.Combine(client.Artifacts, "launcher-window-error.txt"), $"{DateTime.UtcNow:O} GRID2VR {Updates.CurrentVersion}{Environment.NewLine}{error}"); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
}
