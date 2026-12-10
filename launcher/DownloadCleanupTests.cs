using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GRID2VR;

internal static class DownloadCleanupTests
{
    internal static void Run(string fixture)
    {
        var saved = Environment.GetEnvironmentVariable("GRID2VR_USER_BASE");
        try
        {
            Environment.SetEnvironmentVariable("GRID2VR_USER_BASE", Path.Combine(fixture, "cleanup-data"));
            Exercise(fixture);
        }
        finally { Environment.SetEnvironmentVariable("GRID2VR_USER_BASE", saved); }
    }

    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? message = null)
    { if (!value) throw new InvalidOperationException("Download cleanup check failed: " + message); }

    private static void Exercise(string fixture)
    {
        string Package(string game)
        {
            var path = Path.Combine(fixture, game, "GRID2VR");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "package.json"), "{}");
            return path;
        }
        var root = Package("cleanup game");
        var data = AppPaths.Data(root);
        var updates = Directory.CreateDirectory(Path.Combine(data, "updates")).FullName;
        byte[] content = [1, 2, 3];
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        string Put(string folder, string name, int days)
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, content);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
            return path;
        }
        string Installer(string version, bool preview, int days)
        {
            var name = $"GRID2VR-{version}-Setup.exe";
            DownloadCleanup.Remember(new(name, new Uri(Updates.Repository + "/releases/download/v" + version + "/" + name), 3, hash), preview);
            return Put(updates, name, days);
        }
        var stable = Installer("8.0.0", false, 9);
        var old = Installer("8.0.3", true, 6);
        var newest = Installer("8.0.1", true, 0); // Last downloaded, even though its version is lower.
        var fresh = Installer("8.0.2", true, 0);
        File.SetLastWriteTimeUtc(newest, DateTime.UtcNow);
        var modified = Installer("8.0.4", true, 7);
        File.WriteAllBytes(modified, [3, 2, 1]); File.SetLastWriteTimeUtc(modified, DateTime.UtcNow.AddDays(-7));
        var unknown = Put(updates, "GRID2VR-7.9.9-Setup.exe", 10);
        var partial = Put(updates, Path.GetFileName(old) + "." + Guid.NewGuid().ToString("N") + ".part", 3);
        var foreignPart = Put(updates, Path.GetFileName(old) + ".other.part", 3);
        var freshPart = Put(updates, Path.GetFileName(old) + "." + Guid.NewGuid().ToString("N") + ".part", 0);
        var prefs = Put(Path.Combine(updates, "rollback-preferences"), Path.GetFileName(old), 9);
        var log = Put(Path.Combine(data, "logs"), Path.GetFileName(old), 9);
        var source = Put(Path.Combine(data, "track-packs"), "track.zip", 9);
        var pack = JsonSerializer.SerializeToElement(new {version = "1.0.0", zipBytes = 3, zipSha256 = hash, files = new Dictionary<string, string> { ["123.dds"] = hash }});
        var zip = Put(updates, "GRID2VR-CockpitTextures-1.0.0.zip", 3);
        var installed = Path.Combine(root, "addons", "cockpit-textures", "1.0.0");
        var texture = Put(installed, "123.dds", 7);
        var extra = Put(installed, "user.txt", 7);
        var sibling = Package("other cleanup game");
        var otherData = AppPaths.Data(sibling);
        var otherUpdates = Path.Combine(otherData, "updates");
        var siblingOld = Put(otherUpdates, Path.GetFileName(old), 6);
        Put(otherUpdates, Path.GetFileName(newest), 1);
        var run = Directory.CreateDirectory(Path.Combine(otherData, "logs", "20261010-111111-111")).FullName;
        File.WriteAllText(Path.Combine(otherData, "user-session-last.json"), JsonSerializer.Serialize(new { run }));
        var restored = Path.Combine(run, "deployment-restored.json");
        File.WriteAllText(restored, JsonSerializer.Serialize(new { gameRoot = AppPaths.Game(root) })); // Wrong installation.

        DownloadCleanup.Result Sweep() => DownloadCleanup.Sweep(root, pack, CancellationToken.None).GetAwaiter().GetResult();
        using (var lease = DownloadCleanup.Downloading(root, CancellationToken.None).GetAwaiter().GetResult())
            Check(!Sweep().Complete && File.Exists(old) && File.Exists(partial));
        var journal = Put(data, "diagnostic-pending.json", 3);
        Check(!Sweep().Complete && File.Exists(old));
        File.Delete(journal);
        var marker = Put(AppPaths.Game(root), "GRID2VR.diagnostic-session", 2);
        Check(!Sweep().Complete && File.Exists(old));
        File.Delete(marker);
        // An unverified or busy replacement cannot be a witness for deleting an older installer.
        var unknownNewest = Put(updates, "GRID2VR-10.0.0-Setup.exe", 0);
        File.SetLastWriteTimeUtc(unknownNewest, DateTime.UtcNow.AddHours(1));
        Check(Sweep().FilesRemoved == 1 && !File.Exists(partial) && File.Exists(old) && File.Exists(zip));
        File.Delete(unknownNewest);
        using (File.Open(newest, FileMode.Open, FileAccess.Read, FileShare.None)) Check(!Sweep().Complete && File.Exists(old));
        using (File.Open(old, FileMode.Open, FileAccess.Read, FileShare.None)) Check(!Sweep().Complete && File.Exists(old));
        using (var mutex = new Mutex(false, Installation.MutexName))
        {
            Check(mutex.WaitOne(0));
            try { Check(!Task.Run(Sweep).GetAwaiter().GetResult().Complete && File.Exists(old)); }
            finally { mutex.ReleaseMutex(); }
        }
        Check(Sweep() is { Complete: true, FilesRemoved: 1, BytesRemoved: 3 } && !File.Exists(old) && File.Exists(siblingOld));
        File.WriteAllText(restored, JsonSerializer.Serialize(new { gameRoot = AppPaths.Game(sibling) }));
        File.Delete(extra);
        File.WriteAllBytes(texture, [0, 0, 0]);
        Check(Sweep().FilesRemoved == 1 && !File.Exists(siblingOld) && File.Exists(zip));
        File.WriteAllBytes(texture, content);
        File.WriteAllBytes(zip, [0, 0, 0]); File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddDays(-2));
        Check(Sweep().FilesRemoved == 0 && File.Exists(zip));
        Put(updates, Path.GetFileName(zip), 3);
        Check(Sweep().FilesRemoved == 1 && !File.Exists(zip));
        Check(Sweep().FilesRemoved == 0);
        // A junction can sit at the exact expected updates path. Never inventory its target.
        var foreign = Path.Combine(fixture, "foreign downloads");
        var foreignOld = Put(foreign, Path.GetFileName(old), 6);
        Put(foreign, Path.GetFileName(newest), 1);
        Directory.Move(otherUpdates, otherUpdates + ".saved");
        var junction = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "/d", "/c", "mklink", "/J", otherUpdates, foreign }) junction.ArgumentList.Add(arg);
        using (var process = Process.Start(junction)!) { process.WaitForExit(); Check(process.ExitCode == 0); }
        try { Check(Sweep().FilesRemoved == 0 && File.Exists(foreignOld)); }
        finally
        {
            Check(File.GetAttributes(otherUpdates).HasFlag(FileAttributes.ReparsePoint));
            Directory.Delete(otherUpdates);
        }
        foreach (var kept in new[] { stable, newest, fresh, modified, unknown, foreignPart, freshPart, prefs, log, source, texture })
            Check(File.Exists(kept), kept);
        // Exercise the same scheduled entry point used on Shown, including its durable daily receipt.
        Put(updates, Path.GetFileName(old), 7);
        var receipt = Path.Combine(data, "download-cleanup-v1.json");
        using var lifetime = new CancellationTokenSource();
        var worker = DownloadCleanup.WhileOpen(root, Task.CompletedTask, lifetime.Token);
        try { Check(SpinWait.SpinUntil(() => File.Exists(receipt), TimeSpan.FromSeconds(15))); }
        finally { lifetime.Cancel(); worker.GetAwaiter().GetResult(); }
        Check(!File.Exists(old) && JsonSerializer.Deserialize<DownloadCleanup.Result>(File.ReadAllText(receipt))?.FilesRemoved == 1);
        Put(updates, Path.GetFileName(old), 7);
        DownloadCleanup.PauseForLaunch();
        Check(!Sweep().Complete && File.Exists(old));
        Console.WriteLine("Automatic download cleanup passed for two isolated installations.");
    }
}
