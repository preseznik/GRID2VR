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

internal static partial class DownloadCleanup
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

    // Development artifacts and GRID2VR_USER_BASE overrides are never maintenance targets.
    // Only the self-tests supply an isolated base in place of Windows LocalAppData.
    private static string? PlayerData(string root, string? fixtureBase = null)
    {
        if (!AppPaths.Packaged(root)) return null;
        var data = AppPaths.Data(root);
        return string.Equals(Path.GetDirectoryName(data), fixtureBase ?? AppPaths.LocalDataBase, StringComparison.OrdinalIgnoreCase) ? data : null;
    }

    internal static async Task WhileOpen(string root, Task startupCheck, CancellationToken token, string? fixtureBase = null)
    {
        try
        {
            if (PlayerData(root, fixtureBase) is not { } data) return;
            await startupCheck.ConfigureAwait(false);
            await Task.Run(async () =>
            {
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
                            var pass = await Sweep(root, CockpitTexturePack.Catalog, token, fixtureBase).ConfigureAwait(false);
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

    private static bool Unavailable(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or Win32Exception or FormatException;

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
    internal static async Task<Result> Sweep(string root, JsonElement cockpit, CancellationToken token, string? fixtureBase = null)
    {
        if (PlayerData(root, fixtureBase) is not { } current) return new(true, 0, 0);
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
                Updates.PlainPath(data);
                var game = data.Equals(current, StringComparison.OrdinalIgnoreCase) ? AppPaths.Game(root) : OtherGame(data);
                if (game is null || !Directory.Exists(game)) continue;
                Updates.PlainPath(game);
                try
                {
                    var sessions = await CleanSessions(data, game, budget, token).ConfigureAwait(false);
                    complete &= sessions.Complete;
                    removed += sessions.FilesRemoved;
                    bytes += sessions.BytesRemoved;
                }
                catch (Exception error) when (Unavailable(error)) { Debug.WriteLine("Session history retained: " + error.Message); }
                try
                {
                    var tracks = await CleanTrackZips(data, game, cutoff, budget, token).ConfigureAwait(false);
                    complete &= tracks.Complete;
                    removed += tracks.FilesRemoved;
                    bytes += tracks.BytesRemoved;
                }
                catch (Exception error) when (Unavailable(error)) { Debug.WriteLine("Track archives retained: " + error.Message); }
                var updates = Path.Combine(data, "updates");
                Updates.PlainPath(updates);
                if (!Directory.Exists(updates)) continue;
                var files = Inventory(updates);
                var package = Path.Combine(game, "GRID2VR");
                string? verifiedManifest = null;
                var zip = "GRID2VR-CockpitTextures-" + cockpit.GetProperty("version").GetString() + ".zip";
                foreach (var file in files)
                {
                    if (file.LastWriteTimeUtc >= cutoff || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    var partial = Regex.Match(file.Name, @"\A(.+)\.[0-9a-f]{32}\.part\z");
                    var name = partial.Success ? partial.Groups[1].Value : file.Name;
                    var texture = name == zip;
                    Installers.TryGetValue(name, out var pin);
                    if (!texture && pin is null) continue;
                    await YieldIfNeeded(budget, token).ConfigureAwait(false);
                    if (!Idle(data, game)) { complete = false; break; }
                    try
                    {
                        using var lease = Lease(data, FileShare.None);
                        Updates.PlainPath(file.FullName);
                        var installer = !texture && !partial.Success;
                        using var witness = installer ? VerifiedInstallation(package, pin!, ref verifiedManifest) : null;
                        if (installer && witness is null) continue;
                        var size = texture ? cockpit.GetProperty("zipBytes").GetInt64() : pin!.Size;
                        var hash = texture ? cockpit.GetProperty("zipSha256").GetString()! : pin!.Sha256;
                        var retired = Retire(file.FullName, size, partial.Success ? null : hash, cutoff, data, game,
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

    private static async Task YieldIfNeeded(Stopwatch budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (budget.Elapsed <= TimeSpan.FromSeconds(5)) return;
        await Task.Delay(TimeSpan.FromMinutes(1), token).ConfigureAwait(false);
        budget.Restart();
    }

    private static FileInfo[] Inventory(string folder)
    {
        var files = new DirectoryInfo(folder).EnumerateFiles().Take(1001).ToArray();
        return files.Length <= 1000 ? files : [];
    }

    private const string InstallerPrefix = "GRID2VR-", InstallerSuffix = "-Setup.exe";
    // Both channels, including the last download, require a completed preparation for this
    // installation and a verified package at least as new. A failed upgrade leaves its EXE.
    private static FileStream? VerifiedInstallation(string root, Pin pin, ref string? verifiedManifest)
    {
        if (!pin.Name.StartsWith(InstallerPrefix, StringComparison.Ordinal) || !pin.Name.EndsWith(InstallerSuffix, StringComparison.Ordinal) ||
            pin.Name.Length <= InstallerPrefix.Length + InstallerSuffix.Length ||
            ReleaseVersion.Parse(pin.Name[InstallerPrefix.Length..^InstallerSuffix.Length]) is not { } target ||
            !AppPaths.Packaged(root) || !PreparationCache.IsCurrent(root)) return null;
        var stream = OpenPlainFile(Path.Combine(root, "package.json"), forDeletion: false);
        try
        {
            if (stream.Length > 2 * 1024 * 1024) throw new IOException("Oversized package manifest.");
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var manifest = JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var channel = manifest.GetProperty("channel").GetString();
            if (channel is "Stable" or "Experimental" &&
                ReleaseVersion.Parse(manifest.GetProperty("version").GetString() ?? "") is { } installed &&
                (installed.CompareTo(target) > 0 || installed == target && pin.Experimental == (channel == "Experimental")) &&
                manifest.GetProperty("files").TryGetProperty("GRID2VR.exe", out _))
            {
                var digest = Convert.ToHexString(SHA256.HashData(bytes));
                if (verifiedManifest != digest) AppPaths.VerifyPackage(root);
                if (PreparationCache.IsCurrent(root))
                {
                    verifiedManifest = digest;
                    return stream;
                }
            }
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

    private static FileStream OpenPlainFile(string path, bool forDeletion, bool createNew = false)
    {
        // Keep witnesses read-only and deletion candidates exclusive from verification through disposition.
        const uint read = 0x80000000, write = 0x40000000, delete = 0x10000, create = 1, openExisting = 3, openReparsePoint = 0x00200000;
        var access = createNew ? read | write | delete : forDeletion ? read | delete : read;
        // Raw Win32 calls need the extended prefix for deep user profiles and track overlays.
        // Only pass canonical local paths and require the open handle to resolve to that exact path.
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            Path.GetFullPath(path) != path) throw new IOException("Noncanonical cleanup path retained.");
        var target = @"\\?\" + path;
        var handle = CreateFileW(target, access, createNew || forDeletion ? 0u : (uint)FileShare.Read,
            IntPtr.Zero, createNew ? create : openExisting, openReparsePoint, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var finalPath = new StringBuilder(path.Length + 16);
            uint length = GetFinalPathNameByHandleW(handle, finalPath, (uint)finalPath.Capacity, 0);
            if (length == 0 || length >= finalPath.Capacity || !finalPath.ToString().Equals(target, StringComparison.OrdinalIgnoreCase) ||
                File.GetAttributes(handle).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Unverified cleanup path retained.");
            return new FileStream(handle, createNew ? FileAccess.ReadWrite : FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    private static void WhileIdle(string data, string game, CancellationToken token, Action disposition)
    {
        // Hashing never holds the session lock. PauseForLaunch drains this short final step.
        lock (LaunchGate)
        {
            using var mutex = new Mutex(false, Installation.MutexName);
            try { if (!mutex.WaitOne(0)) throw new IOException("Session active."); } catch (AbandonedMutexException) { }
            try
            {
                if (!Idle(data, game)) throw new IOException("Cleanup deferred during a session or update.");
                token.ThrowIfCancellationRequested();
                disposition();
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    private static void DeleteVerified(FileStream file)
    {
        byte delete = 1;
        const int fileDispositionInfo = 4;
        if (!SetFileInformationByHandle(file.SafeFileHandle, fileDispositionInfo, ref delete, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private static long? Retire(string path, long size, string? hash, DateTime cutoff, string data, string game, JsonElement? cockpit, CancellationToken token)
    {
        using var stream = OpenPlainFile(path, forDeletion: true);
        if (File.GetLastWriteTimeUtc(stream.SafeFileHandle) >= cutoff ||
            (hash is null ? stream.Length > size : stream.Length != size || !Matches(stream, hash))) return null;
        var held = new List<FileStream>();
        try
        {
            if (cockpit is { } pack && !InstalledPackMatches(game, pack, held)) return null;
            var bytes = stream.Length;
            WhileIdle(data, game, token, () => DeleteVerified(stream));
            return bytes;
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
