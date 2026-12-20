using System.Diagnostics;
using System.IO.Compression;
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
            var sessions = Path.Combine(fixture, "session-cleanup-data");
            Environment.SetEnvironmentVariable("GRID2VR_USER_BASE", sessions);
            SessionCleanupTests.Run(fixture, sessions);
            var downloads = Path.Combine(fixture, "cleanup-data");
            Environment.SetEnvironmentVariable("GRID2VR_USER_BASE", downloads);
            Exercise(fixture, downloads);
        }
        finally { Environment.SetEnvironmentVariable("GRID2VR_USER_BASE", saved); }
    }

    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? message = null)
    { if (!value) throw new InvalidOperationException("Download cleanup check failed: " + message); }

    internal static void Junction(string path, string target)
    {
        var junction = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "/d", "/c", "mklink", "/J", path, target }) junction.ArgumentList.Add(arg);
        using var process = Process.Start(junction)!;
        process.WaitForExit();
        Check(process.ExitCode == 0);
    }

    private static void Prepare(string root, string version, string channel)
    {
        var game = AppPaths.Game(root);
        foreach (var name in new[] { "GRID2VR.exe", "grid2.exe", "grid2_avx.exe", "system/flow.bin", "system/states.bin",
            "cutscene/intro_buildup.xml", "cutscene/startsequence.xml", "GRID2VR/tools/data/cockpit-assets.json" })
        {
            var path = Path.Combine(game, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name.EndsWith(".json") ? "{\"cars\":[]}" : "fixture");
        }
        foreach (var bank in PreparationCache.Banks) Directory.CreateDirectory(Path.Combine(AppPaths.Data(root), bank));
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(game, "GRID2VR.exe"))));
        var files = new Dictionary<string, string> { ["GRID2VR.exe"] = hash };
        File.WriteAllText(Path.Combine(root, "package.json"), JsonSerializer.Serialize(new { schema = 1, version, channel, files }));
        AppPaths.VerifyPackage(root);
        PreparationCache.SaveVerified(root);
    }

    private static void TrackZips(string root, Func<DownloadCleanup.Result> sweep)
    {
        var data = AppPaths.Data(root);
        var client = new SessionClient(root);
        var folder = Path.Combine(data, "custom-tracks", "test_pack");
        var overlayPath = "overlay/" + new string('a', 100) + "/" + new string('b', 80) + "/track.jpk";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, overlayPath))!);
        string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
        var files = new[] { "custom-track.json", overlayPath }.Select(name =>
        {
            byte[] content = [1, 2, 3];
            File.WriteAllBytes(Path.Combine(folder, name), content);
            return new { Path = name, Bytes = content.Length, Sha256 = Sha(content) };
        }).ToArray();
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new { Schema = 1, Kind = "grid2vr-track-pack", Id = "test_pack", Files = files });
        var name = CustomTracks.AssetName("test_pack", "1.0.0");
        var path = Path.Combine(data, "track-packs", name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var output = zip.CreateEntry("nested/track-pack.json").Open()) output.Write(manifest);
        var contents = File.ReadAllBytes(path);
        var pin = new TrackPackDownload("test_pack", "1.0.0", CustomTracks.Asset("test_pack", "1.0.0", contents.Length, Sha(contents)), Sha(manifest));
        var saved = CustomTracks.Downloads;
        var overlay = Path.Combine(folder, files[1].Path);
        var foreign = Path.Combine(data, "my-pack.zip");
        var settings = Path.Combine(data, "launcher-settings.json");
        var packaged = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "track-packs")).FullName, name);
        File.Copy(path, foreign);
        void Receipt(string from) => File.WriteAllText(Path.Combine(folder, CustomTracks.PackReceiptName),
            JsonSerializer.Serialize(new { schema = 1, pack = pin.Pack, trackPackSha256 = pin.ManifestSha256, from }));
        try
        {
            CustomTracks.Downloads = new Dictionary<string, TrackPackDownload> { [pin.Pack] = pin };
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-4));
            File.Copy(path, packaged);
            Receipt(packaged);
            Check(!File.Exists(settings) && client.Load().CleanTrackZips);
            Check(sweep().FilesRemoved == 0 && File.Exists(packaged) && File.Exists(path));
            Receipt(path);
            Check(sweep().FilesRemoved == 1 && !File.Exists(path) && File.Exists(packaged));
            File.WriteAllBytes(path, contents);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-4));
            client.Save(new Choices { CleanTrackZips = false });
            Check(!client.Load().CleanTrackZips && sweep().FilesRemoved == 0 && File.Exists(path));
            File.WriteAllText(settings, "{\"CleanTrackZips\":false,\"cleantrackzips\":true}");
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            File.WriteAllText(settings, "{");
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            client.Save(new Choices { CleanTrackZips = true });
            Check(client.Load().CleanTrackZips);
            using (File.Open(settings, FileMode.Open, FileAccess.Read, FileShare.None))
                Check(sweep().FilesRemoved == 0 && File.Exists(path));
            Receipt(foreign);
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            Receipt(path);
            File.Delete(overlay);
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            File.WriteAllBytes(overlay, [3, 2, 1]);
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            File.WriteAllBytes(overlay, [1, 2, 3]);
            using (File.Open(overlay, FileMode.Open, FileAccess.Read, FileShare.None))
                Check(sweep().FilesRemoved == 0 && File.Exists(path));
            using (var lease = DownloadCleanup.Downloading(root, CancellationToken.None).GetAwaiter().GetResult())
                Check(sweep().FilesRemoved == 0 && File.Exists(path));
            Check(sweep().FilesRemoved == 1 && !File.Exists(path) && File.Exists(foreign) && File.Exists(overlay));
            File.WriteAllText(settings, "{}"); // Existing settings from before the option was introduced.
            Check(client.Load().CleanTrackZips);
            path = Path.Combine(data, "updates", name);
            File.WriteAllBytes(path, contents); Receipt(path);
            Check(sweep().FilesRemoved == 0 && File.Exists(path));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
            Check(sweep().FilesRemoved == 1 && !File.Exists(path) && File.Exists(packaged));
        }
        finally { CustomTracks.Downloads = saved; }
    }

    private static void Exercise(string fixture, string fixtureBase)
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
        var stable = Installer("8.1.0", false, 9);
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
        Put(otherUpdates, Path.GetFileName(newest), 0);
        var run = Directory.CreateDirectory(Path.Combine(otherData, "logs", "20261010-111111-111")).FullName;
        File.WriteAllText(Path.Combine(otherData, "user-session-last.json"), JsonSerializer.Serialize(new { run }));
        var restored = Path.Combine(run, "deployment-restored.json");
        File.WriteAllText(restored, JsonSerializer.Serialize(new { gameRoot = AppPaths.Game(root) })); // Wrong installation.

        // A data override alone must never redirect client cleanup to a development folder.
        Check(DownloadCleanup.Sweep(root, pack, CancellationToken.None).GetAwaiter().GetResult().FilesRemoved == 0 && File.Exists(partial));
        using (var guard = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            DownloadCleanup.WhileOpen(root, Task.CompletedTask, guard.Token).GetAwaiter().GetResult();
            Check(!guard.IsCancellationRequested && !File.Exists(Path.Combine(data, "download-cleanup-v1.json")) && File.Exists(partial));
        }
        DownloadCleanup.Result Sweep() => DownloadCleanup.Sweep(root, pack, CancellationToken.None, fixtureBase).GetAwaiter().GetResult();
        using (var lease = DownloadCleanup.Downloading(root, CancellationToken.None).GetAwaiter().GetResult())
            Check(!Sweep().Complete && File.Exists(old) && File.Exists(partial));
        var journal = Put(data, "diagnostic-pending.json", 3);
        Check(!Sweep().Complete && File.Exists(old));
        File.Delete(journal);
        var marker = Put(AppPaths.Game(root), "GRID2VR.diagnostic-session", 2);
        Check(!Sweep().Complete && File.Exists(old));
        File.Delete(marker);
        // Even a verified download cannot prove installation. An absent or stale success receipt blocks removal.
        var unknownNewest = Put(updates, "GRID2VR-10.0.0-Setup.exe", 0);
        File.SetLastWriteTimeUtc(unknownNewest, DateTime.UtcNow.AddHours(1));
        Check(Sweep().FilesRemoved == 1 && !File.Exists(partial) && File.Exists(old) && File.Exists(zip));
        File.Delete(unknownNewest);
        Prepare(root, "8.0.3", "Experimental");
        File.AppendAllText(Path.Combine(AppPaths.Game(root), "GRID2VR.exe"), "changed");
        Check(Sweep().FilesRemoved == 0 && File.Exists(old));
        Prepare(root, "8.0.3", "Experimental");
        Prepare(sibling, "8.0.3", "Experimental");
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
        Junction(otherUpdates, foreign);
        try { Check(Sweep().FilesRemoved == 0 && File.Exists(foreignOld)); }
        finally
        {
            Check(File.GetAttributes(otherUpdates).HasFlag(FileAttributes.ReparsePoint));
            Directory.Delete(otherUpdates);
        }
        foreach (var kept in new[] { stable, newest, fresh, modified, unknown, foreignPart, freshPart, prefs, log, source, texture })
            Check(File.Exists(kept), kept);
        TrackZips(root, Sweep);
        File.SetLastWriteTimeUtc(newest, DateTime.UtcNow.AddDays(-2));
        Check(Sweep().FilesRemoved == 1 && !File.Exists(newest) && File.Exists(stable));
        Prepare(root, "8.1.0", "Stable");
        Check(Sweep().FilesRemoved == 1 && !File.Exists(stable) && File.Exists(modified) && File.Exists(unknown));
        // Exercise the same scheduled entry point used on Shown, including its durable daily receipt.
        Put(updates, Path.GetFileName(old), 7);
        var receipt = Path.Combine(data, "download-cleanup-v1.json");
        using var lifetime = new CancellationTokenSource();
        var worker = DownloadCleanup.WhileOpen(root, Task.CompletedTask, lifetime.Token, fixtureBase);
        try { Check(SpinWait.SpinUntil(() => File.Exists(receipt), TimeSpan.FromSeconds(15))); }
        finally { lifetime.Cancel(); worker.GetAwaiter().GetResult(); }
        Check(!File.Exists(old) && JsonSerializer.Deserialize<DownloadCleanup.Result>(File.ReadAllText(receipt))?.FilesRemoved == 1);
        Put(updates, Path.GetFileName(old), 7);
        DownloadCleanup.PauseForLaunch();
        Check(!Sweep().Complete && File.Exists(old));
        Console.WriteLine("Automatic download cleanup passed for two isolated installations.");
    }
}
