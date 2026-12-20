using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace GRID2VR;

internal static class SessionCleanupTests
{
    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? message = null)
    { if (!value) throw new InvalidOperationException("Session cleanup check failed: " + message); }

    internal static void Run(string fixture, string fixtureBase)
    {
        var root = Directory.CreateDirectory(Path.Combine(fixture, "session cleanup", "GRID2VR")).FullName;
        File.WriteAllText(Path.Combine(root, "package.json"), "{}");
        var data = AppPaths.Data(root);
        var game = AppPaths.Game(root);
        var logs = Directory.CreateDirectory(Path.Combine(data, "logs")).FullName;
        var last = Path.Combine(data, "user-session-last.json");
        var old = DateTime.UtcNow.Date.AddDays(-16); // Would have been protected by the earlier 30-day policy.
        int sequence = 0;
        string Put(string path, string value)
        {
            File.WriteAllText(path, value);
            File.SetLastWriteTimeUtc(path, old);
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        string Json(string path, object value) => Put(path, JsonSerializer.Serialize(value));
        string[] traces = ["trace.log", "engine.log.previous", "replay-work.txt", "openxr-session.log"];
        string[] generated = ["diagnostic-proxy.dll", "practice-flow.bin", "cinema-matte.pssg", "device-preset.xml",
            "device-preset-paths.xml", "instance-capacity-prepared/ornament-system-capacity.bin", "cockpit-assets/s20-applied.xml"];
        string[] originals = ["practice-flow-original.bin", "cinema-matte-original.pssg", "device-preset-paths-original.xml",
            "instance-capacity-original.bin", "cockpit-assets/s20-original.xml"];
        string Session(string first = "A", string second = "B", bool failed = false, bool pending = false,
            bool otherGame = false, bool otherAccount = false, bool recent = false, int changedFile = -1,
            string flow = "original flow", string camera = "original camera", bool tiny = false)
        {
            var stamp = (recent ? DateTime.Now.AddDays(-13) : old).AddMinutes(++sequence);
            var run = Directory.CreateDirectory(Path.Combine(logs, stamp.ToString("yyyyMMdd-HHmmss-fff"))).FullName;
            var backup = Directory.CreateDirectory(Path.Combine(run, "backup")).FullName;
            string FileInRun(string name) => Path.Combine(run, name);
            const int workerId = 987;
            Json(FileInRun("user-session.json"), new { run, logDirectory = run, workerId, state = failed ? "failed" : "complete" });
            Json(Path.Combine(backup, "user-session-restored.json"), new { schema = 1, run, logDirectory = run, backup, workerId });
            var files = new[] { first, second, "settings", "display" }.Select((value, i) =>
            {
                var path = i < 2 ? Path.Combine(fixture, "userdata", otherAccount ? "2" : "1", "44350", "remote", "savegame@profile0#" + i)
                    : Path.Combine(fixture, i == 2 ? "hardware_settings_config.xml" : "hardware_settings_info.xml");
                var bin = Path.Combine(backup, $"protected-{i}.bin");
                return new { path, backup = bin, before = Put(bin, value) };
            }).ToArray();
            Json(Path.Combine(backup, "manifest.json"), new { files });
            var executables = files.Take(2).Select(f => new { f.before, after = f.before, unchanged = true });
            Json(Path.Combine(backup, "preservation-audit.json"), new { run, gameRunning = false, proxyPresent = false,
                markerPresent = false, sessionConfigurationPresent = false, pendingJournal = pending, executables,
                files = files.Select((f, i) => new { f.path, f.before, after = i == changedFile ? new string('A', 64) : f.before, unchanged = i != changedFile }) });
            string source = FileInRun("diagnostic-proxy.dll");
            var proxy = new { name = "d3d11.dll", source, sha256 = Put(source, "proxy") };
            Directory.CreateDirectory(FileInRun("cockpit-assets"));
            Directory.CreateDirectory(FileInRun("instance-capacity-prepared"));
            var practiceFlow = new { name = "system/flow.bin", sha256 = Put(FileInRun("practice-flow.bin"), "flow"),
                originalSha256 = Put(FileInRun("practice-flow-original.bin"), flow) };
            var cinemaMatte = new { name = "frontend/databases/overlayPersistent.pssg", sha256 = Put(FileInRun("cinema-matte.pssg"), "matte"),
                originalSha256 = Put(FileInRun("cinema-matte-original.pssg"), "original matte") };
            var cockpitAssets = new[] { new { car = "s20", name = "cars/models/s20/cameras.xml",
                sha256 = Put(FileInRun("cockpit-assets/s20-applied.xml"), "camera"),
                originalSha256 = Put(FileInRun("cockpit-assets/s20-original.xml"), camera) } };
            var instanceCapacity = new { name = "tracks/generic/ornament_system_settings.xml",
                sha256 = Put(FileInRun("instance-capacity-prepared/ornament-system-capacity.bin"), "capacity"),
                originalSha256 = Put(FileInRun("instance-capacity-original.bin"), "original capacity") };
            var devicePreset = new { name = "input/paths.xml", presetName = "input/grid2vr_device.xml",
                sha256 = Put(FileInRun("device-preset-paths.xml"), "paths"), presetSha256 = Put(FileInRun("device-preset.xml"), "preset"),
                originalSha256 = Put(FileInRun("device-preset-paths-original.xml"), "original paths") };
            var deploymentSha256 = Json(FileInRun("deployment-restored.json"), new { run, gameRoot = otherGame ? fixture : game,
                files = new[] { proxy }, practiceFlow, cinemaMatte, cockpitAssets, instanceCapacity, devicePreset });
            var sessionSha256 = Json(FileInRun("session.json"), new { runtimeSession = true, untilExit = true, career = new { id = "current" }, startedUtc = old.AddMinutes(-1),
                keepCaptures = false, result = "process_exited" });
            var reports = new Dictionary<string, object> { ["runtime-summary.json"] = new { result = new {
                normalUserProcessExit = !failed, unexpectedFaults = Array.Empty<string>() } } };
            var evidenceSha256 = Json(FileInRun("retained-evidence.json"), new { run, reports });
            var manifestSha256 = Json(FileInRun("capture-cleanup-plan.json"), new { schema = 1, run, sessionSha256, deploymentSha256, evidenceSha256 });
            Json(FileInRun("capture-cleanup.json"), new { schema = 1, run, manifestSha256, finishedUtc = old.AddHours(1), status = "complete" });
            foreach (var trace in traces) Put(FileInRun(trace), tiny ? "x" : trace + new string('X', 4096));
            foreach (var name in new[] { "engine-faults.txt", "my-notes.log", "user-session.log", "backup/protected-99.bin" })
                Put(FileInRun(name), "log");
            return run;
        }

        string Bin(string run, int i = 0) => Path.Combine(run, "backup", $"protected-{i}.bin");
        bool Exists(string run, string name) => File.Exists(Path.Combine(run, name));
        DownloadCleanup.Result Sweep() => DownloadCleanup.Sweep(root, CockpitTexturePack.Catalog, CancellationToken.None, fixtureBase).GetAwaiter().GetResult();

        var locked = Session();
        var original = Session();
        var duplicate = Session();
        var mixed = Session("A", "C", camera: "modified");
        var other = Session("D", "B", flow: "modified");
        var combined = Session("D", "C", camera: "modified", flow: "modified"); // Both files exist elsewhere, but never together.
        var otherAccount = Session(otherAccount: true);
        var progress = Session(changedFile: 0);
        var settings = Session(changedFile: 2);
        var failed = Session("F", "G", failed: true);
        var expected = traces.ToDictionary(name => name, name => File.ReadAllBytes(Path.Combine(failed, name)));
        var details = string.Concat(Enumerable.Repeat("{\"frame\":123}\n", 512));
        Put(Path.Combine(failed, "camera-path.jsonl"), details);
        Put(Path.Combine(original, "preview-mirror.jsonl"), details);
        Put(Path.Combine(original, "unrelated.jsonl"), details);
        Put(Path.Combine(original, "rear-mirror.request"), "capture");
        Put(Path.Combine(original, "rear-mirror-state.log"), "frame=15 dumped=rear-mirror-0\r\nframe=16 dumped=rear-mirror-1\r\n");
        Put(Path.Combine(original, "rear-mirror-0.ppm"), "P6\n2 1\n255\nabcdef");
        Put(Path.Combine(original, "rear-mirror-1.ppm"), "P6\n2 1\n255\nshort");
        Put(Path.Combine(original, "rear-mirror-2.ppm"), "P6\n2 1\n255\nabcdef");
        var tiny = Session(failed: true, tiny: true);
        var archived = Session(failed: true);
        Put(Path.Combine(archived, DownloadCleanup.LogArchive), "existing");
        var badOriginal = Session();
        Put(Path.Combine(badOriginal, originals.Last()), "damaged");
        var partial = Session();
        File.Delete(Path.Combine(partial, originals[0]));
        var incomplete = Session(pending: true);
        Put(Path.Combine(incomplete, "camera-path.jsonl"), details);
        var wrong = Session(otherGame: true);
        var missing = Session();
        File.Delete(Path.Combine(missing, "backup", "user-session-restored.json"));
        var changed = Session();
        Put(Path.Combine(changed, "session.json"), "{}");
        var corrupted = Session();
        Put(Bin(corrupted, 1), "X");
        var damagedWitness = Session("E", "E");
        Put(Bin(damagedWitness, 2), "changed");
        var onlyGood = Session("E", "E");
        var changedPayload = Session("Y", "Z");
        Put(Path.Combine(changedPayload, "diagnostic-proxy.dll"), "other");
        Put(Path.Combine(changedPayload, "device-preset.xml"), "edited");
        Put(Path.Combine(changedPayload, "cockpit-assets/s20-applied.xml"), "edited");
        File.SetLastWriteTimeUtc(Path.Combine(changedPayload, "trace.log"), old.AddHours(2));
        var referenced = Session();
        Json(last, new { run = referenced, logDirectory = referenced });
        var client = new SessionClient(root);
        Check(client.LogHistoryFolder() == logs && client.LogsFolder() == referenced);
        var edited = Session();
        File.SetLastWriteTimeUtc(Bin(edited, 1), DateTime.UtcNow);
        var linked = Session();
        var backup = Path.Combine(linked, "backup");
        var foreign = Path.Combine(fixture, "foreign recovery");
        Directory.Move(backup, foreign);
        var newest = Enumerable.Range(0, 5).Select(_ => Session()).ToArray();

        foreach (var journal in new[] { "session-pending.json", "diagnostic-pending.json", "practice-flow-pending.json", "steamvr-theater-pending.json" })
        {
            var path = Path.Combine(data, journal);
            Put(path, "{}");
            Check(!Sweep().Complete && File.Exists(Bin(duplicate)) && Exists(original, "trace.log"));
            File.Delete(path);
        }
        var marker = Path.Combine(game, "GRID2VR.session.xml");
        Put(marker, "busy");
        Check(!Sweep().Complete && Exists(original, "trace.log"));
        File.Delete(marker);
        using (var lease = DownloadCleanup.Downloading(root, CancellationToken.None).GetAwaiter().GetResult())
            Check(!Sweep().Complete && Exists(original, "diagnostic-proxy.dll"));
        using (var mutex = new Mutex(false, Installation.MutexName))
        {
            Check(mutex.WaitOne(0));
            try { Check(!Task.Run(Sweep).GetAwaiter().GetResult().Complete && File.Exists(Bin(duplicate))); }
            finally { mutex.ReleaseMutex(); }
        }

        // Real scheduled entry point, with no updates directory. A locked member protects the entire set.
        var receipt = Path.Combine(data, "download-cleanup-v1.json");
        long LogSize() => Directory.EnumerateFiles(logs, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
        var before = LogSize();
        DownloadCleanupTests.Junction(backup, foreign);
        try
        {
            using var busy = File.Open(Bin(locked, 1), FileMode.Open, FileAccess.Read, FileShare.None);
            using var lifetime = new CancellationTokenSource();
            var worker = DownloadCleanup.WhileOpen(root, Task.CompletedTask, lifetime.Token, fixtureBase);
            try { Check(SpinWait.SpinUntil(() => File.Exists(receipt), TimeSpan.FromSeconds(15))); }
            finally { lifetime.Cancel(); worker.GetAwaiter().GetResult(); }
            Check(Exists(locked, "trace.log") && Exists(linked, "trace.log") && Exists(foreign, "protected-0.bin"));
        }
        finally
        {
            Check(File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint));
            Directory.Delete(backup);
        }
        var result = JsonSerializer.Deserialize<DownloadCleanup.Result>(File.ReadAllText(receipt));
        Check(result is { Complete: true, FilesRemoved: > 0 } && result.BytesRemoved == before - LogSize());
        foreach (var run in new[] { original, duplicate })
        {
            foreach (var name in traces.Concat(generated)) Check(!Exists(run, name), name);
            foreach (var name in new[] { "engine-faults.txt", "my-notes.log", "user-session.log",
                "backup/protected-99.bin", "backup/manifest.json", "retained-evidence.json" }) Check(Exists(run, name), name);
        }
        using var pointer = JsonDocument.Parse(File.ReadAllText(Path.Combine(duplicate, "backup", "duplicate-of.json")));
        Check(pointer.RootElement.GetProperty("retainedRun").GetString() == original);
        for (int i = 0; i < 4; i++) Check(!File.Exists(Bin(duplicate, i)) && File.Exists(Bin(original, i)));
        using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(duplicate, "backup", "assets-duplicate-of.json")));
        Check(assets.RootElement.GetProperty("retainedRun").GetString() == original);
        foreach (var name in originals) Check(!Exists(duplicate, name) && Exists(original, name));
        Check(Exists(failed, "user-session.log") && Exists(failed, "engine-faults.txt") && !Exists(failed, "diagnostic-proxy.dll"));
        Check(!Exists(original, "rear-mirror-0.ppm") && Exists(original, "rear-mirror-1.ppm") && Exists(original, "rear-mirror-2.ppm"));
        Check(Exists(original, "unrelated.jsonl") && Exists(incomplete, "camera-path.jsonl") && !Exists(incomplete, DownloadCleanup.ReportArchive));
        foreach (var (run, name) in new[] { (original, "preview-mirror.jsonl"), (failed, "camera-path.jsonl") })
        {
            using var zip = ZipFile.OpenRead(Path.Combine(run, DownloadCleanup.ReportArchive));
            using var input = new StreamReader(zip.GetEntry(name)!.Open());
            Check(input.ReadToEnd() == details && !Exists(run, name));
        }
        using (var zip = ZipFile.OpenRead(Path.Combine(failed, DownloadCleanup.LogArchive)))
        {
            Check(zip.Entries.Count == expected.Count);
            foreach (var (name, bytes) in expected)
            {
                Check(!Exists(failed, name));
                using var input = zip.GetEntry(name)!.Open();
                using var restored = new MemoryStream();
                input.CopyTo(restored);
                Check(restored.ToArray().SequenceEqual(bytes));
            }
        }
        Check(!Exists(tiny, DownloadCleanup.LogArchive) && Exists(tiny, "trace.log"));
        Check(File.ReadAllText(Path.Combine(archived, DownloadCleanup.LogArchive)) == "existing" && Exists(archived, "trace.log"));
        Check(Exists(changedPayload, "diagnostic-proxy.dll") && Exists(changedPayload, "trace.log") && !Exists(changedPayload, "practice-flow.bin"));
        Check(Exists(changedPayload, "device-preset.xml") && Exists(changedPayload, "cockpit-assets/s20-applied.xml"));
        Check(!Exists(progress, "trace.log") && !Exists(progress, "diagnostic-proxy.dll"));
        foreach (var run in newest.Concat([incomplete, wrong, missing, changed, corrupted, damagedWitness, referenced, edited, settings, badOriginal, partial]))
            Check(Exists(run, "trace.log") && Exists(run, "diagnostic-proxy.dll") && File.Exists(Bin(run)));

        Check(Sweep().FilesRemoved == traces.Length + generated.Length && !Exists(locked, "trace.log"));
        Check(Sweep().FilesRemoved == 0);
        foreach (var run in new[] { locked, original, mixed, other, combined })
            foreach (var name in originals) Check(Exists(run, name), name);
        foreach (var run in new[] { original, mixed, other, combined, otherAccount, onlyGood, failed, progress })
            for (int i = 0; i < 4; i++) Check(File.Exists(Bin(run, i)));
        Check(File.ReadAllText(Bin(mixed, 1)) == "C" && File.ReadAllText(Bin(other)) == "D");
        // A previous pass already deduplicated both backup sets. Archiving can still proceed
        // once a conflicting file is gone, provided every retained original is still intact.
        Check(Exists(archived, "backup/duplicate-of.json") && Exists(archived, "backup/assets-duplicate-of.json"));
        File.Delete(Path.Combine(archived, DownloadCleanup.LogArchive));
        using (File.Open(Path.Combine(original, originals.Last()), FileMode.Open, FileAccess.Read, FileShare.None))
            Check(Sweep().FilesRemoved == 0 && Exists(archived, "trace.log"));
        Check(Sweep().FilesRemoved == traces.Length && Exists(archived, DownloadCleanup.LogArchive));
        var recent = Enumerable.Range(0, 6).Select(_ => Session(recent: true)).ToArray();
        Check(Sweep().FilesRemoved > 0);
        foreach (var run in recent) Check(File.Exists(Bin(run)) && Exists(run, "trace.log"));
        Console.WriteLine("Session cleanup passed with isolated save and asset sets, verified ZIPs, restoration receipts and daily scheduling.");
    }
}
