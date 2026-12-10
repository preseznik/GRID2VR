using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace GRID2VR;

internal static class DownloadCleanup
{
    private sealed record Pin(string Name, long Size, string Sha256, bool Experimental);
    // Older launchers left no download receipts. Use published release pins even offline.
    // Normal update checks also supply pins for releases made after this build.
    private static readonly ConcurrentDictionary<string, Pin> Installers = LoadInstallers();
    private static ConcurrentDictionary<string, Pin> LoadInstallers()
    {
        using var stream = typeof(DownloadCleanup).Assembly.GetManifestResourceStream("GRID2VR.ReleasedInstallers.json")!;
        var pins = JsonSerializer.Deserialize<Pin[]>(stream, JsonSerializerOptions.Web)!;
        return new(pins.ToDictionary(pin => pin.Name, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    internal static void Remember(ReleaseInstaller asset, bool experimental) =>
        Installers[asset.Name] = new(asset.Name, asset.Size, asset.Sha256, experimental);

    private static readonly object LaunchGate = new();
    private static long pauseUntil;
    internal static void PauseForLaunch()
    {
        // Drain a disposition already holding the session mutex before handing off
        // to the session worker, whose own WaitOne(0) must succeed when idle.
        lock (LaunchGate) Volatile.Write(ref pauseUntil, Environment.TickCount64 + 600_000);
    }

    // Shared by downloaders (including the install handoff). Cleanup takes exclusive
    // access for one candidate at a time. A crashed process leaves no live lease.
    private static FileStream Lease(string data, FileShare share)
    {
        var path = Path.Combine(data, "download-activity.lock");
        Updates.PlainPath(path);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, share);
    }

    internal static async Task<FileStream> Downloading(string root, CancellationToken token)
    {
        var data = AppPaths.Data(root);
        Updates.PlainPath(data);
        Directory.CreateDirectory(data);
        var wait = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return Lease(data, FileShare.ReadWrite); }
            catch (IOException error) when (((error.HResult & 0xffff) is 32 or 33) && wait.Elapsed < TimeSpan.FromSeconds(30))
            { await Task.Delay(100, token).ConfigureAwait(false); }
        }
    }

    internal static async Task WhileOpen(string root, Task startupCheck, CancellationToken token)
    {
        if (!AppPaths.Packaged(root)) return;
        try
        {
            await startupCheck.ConfigureAwait(false);
            await Task.Run(async () =>
            {
                var data = AppPaths.Data(root);
                var receipt = Path.Combine(data, "download-cleanup-v1.json");
                while (!token.IsCancellationRequested)
                {
                    var delay = TimeSpan.FromMinutes(1);
                    try
                    {
                        Updates.PlainPath(receipt);
                        var remaining = File.GetLastWriteTimeUtc(receipt).AddDays(1) - DateTime.UtcNow;
                        if (remaining > TimeSpan.Zero && remaining <= TimeSpan.FromDays(1)) delay = remaining;
                        else
                        {
                            var pass = await Sweep(root, CockpitTexturePack.Catalog, token).ConfigureAwait(false);
                            if (pass.Complete)
                            {
                                Directory.CreateDirectory(data);
                                var temporary = receipt + "." + Guid.NewGuid().ToString("N") + ".tmp";
                                try
                                {
                                    File.WriteAllText(temporary, JsonSerializer.Serialize(pass));
                                    File.Move(temporary, receipt, true);
                                }
                                finally { File.Delete(temporary); }
                                delay = TimeSpan.FromDays(1);
                            }
                        }
                    }
                    catch (Exception error) when (Unavailable(error)) { Debug.WriteLine(error.Message); }
                    await Task.Delay(delay, token).ConfigureAwait(false);
                }
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { Debug.WriteLine("Download cleanup deferred: " + error.Message); }
    }

    private static bool Unavailable(Exception error) => error is IOException or UnauthorizedAccessException or
        JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or Win32Exception;

    private static string? ReadReceiptPath(string file, string key)
    {
        Updates.PlainPath(file);
        using var stream = File.OpenRead(file);
        if (stream.Length > 256 * 1024) return null;
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.TryGetProperty(key, out var value) ? value.GetString() : null;
    }

    private static string? OtherGame(string data)
    {
        var run = ReadReceiptPath(Path.Combine(data, "user-session-last.json"), "run");
        if (run is null || SessionClient.OwnedLogFolder(data, run) is not { } owned) return null;
        var game = ReadReceiptPath(Path.Combine(owned, "deployment-restored.json"), "gameRoot");
        if (game is null || !Path.IsPathFullyQualified(game) || !char.IsAsciiLetter(game[0]) || game[1] != ':') return null;
        game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game));
        return AppPaths.InstallId(game) == Path.GetFileName(data) ? game : null;
    }

    private static bool Idle(string data, string game)
    {
        if (Environment.TickCount64 < Volatile.Read(ref pauseUntil) || Directory.EnumerateFileSystemEntries(data, "*pending*.json").Any() ||
            Path.Exists(Path.Combine(game, "GRID2VR.diagnostic-session")) || Path.Exists(Path.Combine(game, "GRID2VR.session.xml"))) return false;
        var processes = Process.GetProcesses();
        try
        {
            return !processes.Any(p => p.Id != Environment.ProcessId &&
                (p.ProcessName.ToLowerInvariant() is "grid2" or "grid2_avx" or "grid2vr" ||
                 p.ProcessName.Contains("GRID2VR", StringComparison.OrdinalIgnoreCase) && p.ProcessName.Contains("setup", StringComparison.OrdinalIgnoreCase)));
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal sealed record Result(bool Complete, int FilesRemoved, long BytesRemoved);
    internal static async Task<Result> Sweep(string root, JsonElement cockpit, CancellationToken token)
    {
        if (!AppPaths.Packaged(root)) return new(true, 0, 0);
        var current = AppPaths.Data(root);
        var parent = Path.GetDirectoryName(current)!;
        if (!Directory.Exists(parent)) return new(true, 0, 0);
        Updates.PlainPath(parent);
        var folders = Directory.EnumerateDirectories(parent).Where(p => Regex.IsMatch(Path.GetFileName(p), @"\A[0-9A-F]{24}\z")).Take(1001).ToArray();
        if (folders.Length > 1000) return new(false, 0, 0);
        var cutoff = DateTime.UtcNow.AddDays(-1);
        var budget = Stopwatch.StartNew();
        var complete = true;
        int removed = 0;
        long bytes = 0;
        foreach (var data in folders)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var updates = Path.Combine(data, "updates");
                Updates.PlainPath(updates);
                if (!Directory.Exists(updates)) continue;
                var game = data.Equals(current, StringComparison.OrdinalIgnoreCase) ? AppPaths.Game(root) : OtherGame(data);
                if (game is null || !Directory.Exists(game)) continue;
                Updates.PlainPath(game);
                var files = Inventory(updates);
                var newest = NewestInstaller(files);
                var zip = "GRID2VR-CockpitTextures-" + cockpit.GetProperty("version").GetString() + ".zip";
                foreach (var file in files)
                {
                    if (file.LastWriteTimeUtc >= cutoff || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    var partial = Regex.Match(file.Name, @"\A(.+)\.[0-9a-f]{32}\.part\z");
                    var name = partial.Success ? partial.Groups[1].Value : file.Name;
                    var texture = name == zip;
                    Installers.TryGetValue(name, out var pin);
                    if (!texture && (pin is null || !partial.Success && (!pin.Experimental || newest is null || file.LastWriteTimeUtc >= newest.LastWriteTimeUtc))) continue;
                    if (budget.Elapsed > TimeSpan.FromSeconds(5))
                    {
                        await Task.Delay(TimeSpan.FromMinutes(1), token).ConfigureAwait(false);
                        budget.Restart();
                    }
                    token.ThrowIfCancellationRequested();
                    if (!Idle(data, game)) { complete = false; break; }
                    try
                    {
                        using var lease = Lease(data, FileShare.None);
                        Updates.PlainPath(file.FullName);
                        // Re-read the ordering after acquiring the lease. A newer, verified
                        // installer must actually exist before we discard an older one.
                        using var witness = !texture && !partial.Success ? NewerVerifiedInstaller(file, updates) : null;
                        if (!texture && !partial.Success && witness is null) continue;
                        var size = texture ? cockpit.GetProperty("zipBytes").GetInt64() : pin!.Size;
                        var hash = texture ? cockpit.GetProperty("zipSha256").GetString()! : pin!.Sha256;
                        var newestTime = witness is null ? cutoff : File.GetLastWriteTimeUtc(witness.SafeFileHandle);
                        var retireBefore = newestTime < cutoff ? newestTime : cutoff;
                        var retired = Retire(file.FullName, size, partial.Success ? null : hash, retireBefore, data, game,
                            texture && !partial.Success ? cockpit : null, token);
                        if (retired.HasValue) { removed++; bytes += retired.Value; }
                    }
                    catch (Exception error) when (Unavailable(error)) { complete = false; Debug.WriteLine(error.Message); }
                }
            }
            catch (FileNotFoundException) { } // No usable last-session receipt for this sibling.
            catch (DirectoryNotFoundException) { }
            catch (Exception error) when (Unavailable(error)) { complete = false; Debug.WriteLine(error.Message); }
        }
        return new(complete, removed, bytes);
    }

    private static FileInfo[] Inventory(string folder)
    {
        var files = new DirectoryInfo(folder).EnumerateFiles().Take(1001).ToArray();
        return files.Length <= 1000 ? files : [];
    }

    private const string InstallerPrefix = "GRID2VR-", InstallerSuffix = "-Setup.exe";
    private static FileInfo? NewestInstaller(FileInfo[] files) => files
        .Where(f => f.Name.StartsWith(InstallerPrefix, StringComparison.Ordinal) && f.Name.EndsWith(InstallerSuffix, StringComparison.Ordinal) &&
            f.Name.Length > InstallerPrefix.Length + InstallerSuffix.Length && ReleaseVersion.Parse(f.Name[InstallerPrefix.Length..^InstallerSuffix.Length]) is not null)
        .MaxBy(f => f.LastWriteTimeUtc);

    private static FileStream? NewerVerifiedInstaller(FileInfo candidate, string updates)
    {
        var newest = NewestInstaller(Inventory(updates));
        candidate.Refresh();
        if (newest is null || !candidate.Exists || newest.LastWriteTimeUtc <= candidate.LastWriteTimeUtc ||
            !Installers.TryGetValue(newest.Name, out var pin)) return null;
        Updates.PlainPath(newest.FullName);
        var stream = File.OpenRead(newest.FullName);
        try
        {
            if (stream.Length == pin.Size && Matches(stream, pin.Sha256)) return stream;
            stream.Dispose();
            return null;
        }
        catch { stream.Dispose(); throw; }
    }

    private static bool InstalledPackMatches(string game, JsonElement cockpit, List<FileStream> held)
    {
        var folder = Path.Combine(game, "GRID2VR", "addons", "cockpit-textures", cockpit.GetProperty("version").GetString()!);
        Updates.PlainPath(folder);
        var expected = cockpit.GetProperty("files");
        if (!Directory.Exists(folder)) return false;
        var count = expected.EnumerateObject().Count();
        var entries = new DirectoryInfo(folder).EnumerateFileSystemInfos().Take(count + 1).ToArray();
        if (entries.Length != count) return false;
        foreach (var entry in entries)
        {
            if (entry is not FileInfo file || file.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                !expected.TryGetProperty(file.Name, out var hash) || file.Length > 2796344) return false;
            var stream = file.OpenRead();
            held.Add(stream); // Deny replacement or removal through the final ZIP disposition.
            if (!Matches(stream, hash.GetString()!)) return false;
        }
        return true;
    }

    private static bool Matches(Stream stream, string hash) => Convert.ToHexStringLower(SHA256.HashData(stream)) == hash;

    private static long? Retire(string path, long size, string? hash, DateTime cutoff, string data, string game, JsonElement? cockpit, CancellationToken token)
    {
        // Verify and delete the same exclusively opened object. A replacement at
        // the pathname can never be deleted on the strength of an earlier hash.
        const uint readAndDelete = 0x80000000 | 0x10000, openExisting = 3, openReparsePoint = 0x00200000;
        using var handle = CreateFileW(path, readAndDelete, 0, IntPtr.Zero, openExisting, openReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var finalPath = new StringBuilder(path.Length + 16);
        uint length = GetFinalPathNameByHandleW(handle, finalPath, (uint)finalPath.Capacity, 0);
        if (length == 0 || length >= finalPath.Capacity || !finalPath.ToString().Equals(@"\\?\" + path, StringComparison.OrdinalIgnoreCase)) return null;
        using var stream = new FileStream(handle, FileAccess.Read);
        if (File.GetAttributes(handle).HasFlag(FileAttributes.ReparsePoint) || File.GetLastWriteTimeUtc(handle) >= cutoff ||
            (hash is null ? stream.Length > size : stream.Length != size || !Matches(stream, hash))) return null;
        var held = new List<FileStream>();
        try
        {
            if (cockpit is { } pack && !InstalledPackMatches(game, pack, held)) return null;
            token.ThrowIfCancellationRequested();
            // Only the final disposition excludes game launches. Hashing never holds the session lock.
            lock (LaunchGate)
            {
                using var mutex = new Mutex(false, Installation.MutexName);
                try { if (!mutex.WaitOne(0)) throw new IOException("Session active."); } catch (AbandonedMutexException) { }
                try
                {
                    if (!Idle(data, game)) throw new IOException("Download cleanup deferred during a session or update.");
                    var bytes = stream.Length;
                    byte delete = 1;
                    const int fileDispositionInfo = 4;
                    if (!SetFileInformationByHandle(handle, fileDispositionInfo, ref delete, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    return bytes;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
        finally { foreach (var file in held) file.Dispose(); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint capacity, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref byte info, uint size);
}
