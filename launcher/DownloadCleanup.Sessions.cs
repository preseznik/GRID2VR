using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GRID2VR;

internal static partial class DownloadCleanup
{
    internal const int KeepSessions = 5, KeepDays = 14;
    private const string RunFormat = "yyyyMMdd-HHmmss-fff";
    internal const string LogArchive = "runtime-logs.zip";
    internal const string ReportArchive = "diagnostic-reports.zip";

    private static async Task<Result> CleanSessions(string data, string game, Stopwatch budget, CancellationToken token)
    {
        var logs = Path.Combine(data, "logs");
        Updates.PlainPath(logs);
        if (!Directory.Exists(logs)) return new(true, 0, 0);
        var runs = new DirectoryInfo(logs).EnumerateDirectories().Take(10001).ToArray();
        if (runs.Length is <= KeepSessions or > 10000) return new(true, 0, 0);

        var cutoff = DateTime.UtcNow.AddDays(-KeepDays);
        var last = Path.Combine(data, "user-session-last.json");
        var latest = SessionClient.OwnedLogFolder(data, ReadReceiptPath(last, "logDirectory") ?? ReadReceiptPath(last, "run") ?? "");
        if (latest is null || ReadReceiptPath(last, "run") is { } reported && !latest.Equals(reported, StringComparison.OrdinalIgnoreCase))
            return new(true, 0, 0);
        if (Path.Exists(Path.Combine(game, "d3d11.dll")) || Path.Exists(Path.Combine(game, "dxgi.dll")))
            return new(true, 0, 0);
        if (!Idle(data, game)) return new(false, 0, 0);
        var copies = new Dictionary<string, string>(StringComparer.Ordinal);
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        // An older locked run can become eligible later. Never move a copy already referenced
        // by another session. Marker values are only compared with locally enumerated directories.
        var savedCopies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assetCopies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in runs)
        {
            token.ThrowIfCancellationRequested();
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                !DateTime.TryParseExact(dir.Name, RunFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) continue;
            var backup = Path.Combine(dir.FullName, "backup");
            if (!Directory.Exists(backup) || File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint)) continue;
            void Keep(string file, HashSet<string> retained)
            {
                var marker = Path.Combine(backup, file);
                if (File.Exists(marker) && ReadReceiptPath(marker, "retainedRun") is { } path) retained.Add(path);
            }
            Keep("duplicate-of.json", savedCopies);
            Keep("assets-duplicate-of.json", assetCopies);
        }
        int removed = 0;
        long bytes = 0;
        // Oldest first: a retained complete snapshot remains the same as more runs age into the sweep.
        var dated = runs.Where(d => DateTime.TryParseExact(d.Name, RunFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _)).OrderByDescending(d => d.Name, StringComparer.Ordinal).Skip(KeepSessions).Reverse();
        foreach (var dir in dated)
        {
            token.ThrowIfCancellationRequested();
            var run = dir.FullName;
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) || run.Equals(latest, StringComparison.OrdinalIgnoreCase) ||
                DateTime.ParseExact(dir.Name, RunFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal).ToUniversalTime() >= cutoff)
                continue;
            await YieldIfNeeded(budget, token).ConfigureAwait(false);
            bool committing = false;
            try
            {
                var backup = Path.Combine(run, "backup");
                Updates.PlainPath(backup);
                if (!Idle(data, game)) return new(false, removed, bytes);
                using var session = new RestoredSession(run, cutoff);
                var snapshot = session.Verify(game, copies);
                session.SelectFiles(assets, assetCopies.Contains(run));
                if (snapshot != null && !savedCopies.Contains(run) && copies.TryGetValue(snapshot, out var retained))
                {
                    // Verify the whole other set again and deny writes and replacement until we finish.
                    session.VerifyCopy(retained, snapshot);
                    session.RecordCopy(retained);
                }
                else if (snapshot != null) copies[snapshot] = run;
                session.SelectLogs();
                session.SelectMirrorCaptures();
                if (session.Remove.Count == 0) continue;
                committing = true;
                using var lease = Lease(data, FileShare.None);
                WhileIdle(data, game, token, () =>
                {
                    if (Path.Exists(Path.Combine(game, "d3d11.dll")) || Path.Exists(Path.Combine(game, "dxgi.dll")) ||
                        !string.Equals(ReadReceiptPath(last, "logDirectory") ?? ReadReceiptPath(last, "run"), latest, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Session changed during cleanup.");
                    bytes -= session.WriteOutputs();
                    foreach (var file in session.Remove)
                    {
                        var length = file.Length;
                        DeleteVerified(file);
                        removed++;
                        bytes += length;
                    }
                });
            }
            catch (Exception error) when (Unavailable(error))
            {
                // Incomplete, edited, locked or unfamiliar runs stay in place. Never recursively delete a log tree.
                Debug.WriteLine($"Retained session data in {dir.Name}: {error.Message}");
                if (committing) return new(false, removed, bytes);
            }
        }
        return new(true, removed, bytes);
    }

    private sealed partial class RestoredSession(string run, DateTime cutoff) : IDisposable
    {
        private readonly List<FileStream> held = [];
        private readonly List<FileStream> protectedFiles = [];
        private readonly Dictionary<string, byte[]> outputs = [];
        internal readonly List<FileStream> Remove = [];
        private JsonElement deployment;
        private bool cleanExit, failed;
        private DateTime started, finished;
        private const int MiB = 1024 * 1024;

        public void Dispose()
        {
            foreach (var file in held) file.Dispose();
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new IOException("Session ownership or restoration could not be verified.");
        }

        private FileStream Open(string path, long limit, bool delete = false)
        {
            var file = OpenPlainFile(path, delete);
            held.Add(file);
            Require(file.Length <= limit && File.GetLastWriteTimeUtc(file.SafeFileHandle) < cutoff);
            return file;
        }

        private JsonElement Read(string path, string? hash = null)
        {
            var file = Open(path, 4 * MiB);
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            if (hash != null) Require(Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash, StringComparison.OrdinalIgnoreCase));
            return JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }

        private static string Text(JsonElement record, string name) =>
            record.GetProperty(name).GetString() ?? throw new IOException("Missing session field.");

        // Runtime success and restoration are separate. Require the completed capture plan, the archived
        // deployment journal AND the settings audit and archived user journal, all for this exact run.
        internal string? Verify(string game, Dictionary<string, string> copies)
        {
            var backup = Path.Combine(run, "backup");
            var user = Read(Path.Combine(run, "user-session.json"));
            var cleanup = Read(Path.Combine(run, "capture-cleanup.json"));
            Require(Text(cleanup, "status") == "complete" && cleanup.GetProperty("schema").GetInt32() == 1);
            finished = cleanup.GetProperty("finishedUtc").GetDateTimeOffset().UtcDateTime;
            Require(finished < cutoff);
            var plan = Read(Path.Combine(run, "capture-cleanup-plan.json"), Text(cleanup, "manifestSha256"));
            var session = Read(Path.Combine(run, "session.json"), Text(plan, "sessionSha256"));
            started = session.GetProperty("startedUtc").GetDateTimeOffset().UtcDateTime;
            Require(started <= finished);
            deployment = Read(Path.Combine(run, "deployment-restored.json"), Text(plan, "deploymentSha256"));
            var evidence = Read(Path.Combine(run, "retained-evidence.json"), Text(plan, "evidenceSha256"));
            var restored = Read(Path.Combine(backup, "user-session-restored.json"));
            var audit = Read(Path.Combine(backup, "preservation-audit.json"));
            foreach (var receipt in new[] { user, cleanup, plan, deployment, evidence, restored, audit })
                Require(run.Equals(Text(receipt, "run"), StringComparison.OrdinalIgnoreCase));
            Require(Text(user, "logDirectory") == run && Text(restored, "logDirectory") == run &&
                Text(restored, "backup") == backup && Text(deployment, "gameRoot").Equals(game, StringComparison.OrdinalIgnoreCase) &&
                restored.GetProperty("schema").GetInt32() == 1 && plan.GetProperty("schema").GetInt32() == 1 &&
                user.GetProperty("workerId").GetInt32() == restored.GetProperty("workerId").GetInt32() &&
                Text(user, "state") is "complete" or "failed" && session.GetProperty("runtimeSession").GetBoolean() &&
                session.GetProperty("untilExit").GetBoolean() && !session.GetProperty("keepCaptures").GetBoolean() &&
                Text(session, "result") is "process_exited" or "session_end_requested");
            foreach (var flag in new[] { "gameRunning", "proxyPresent", "markerPresent", "sessionConfigurationPresent", "pendingJournal" })
                Require(!audit.GetProperty(flag).GetBoolean());
            var executables = audit.GetProperty("executables");
            Require(executables.GetArrayLength() == 2 && executables.EnumerateArray().All(Unchanged));
            var runtime = evidence.GetProperty("reports").GetProperty("runtime-summary.json").GetProperty("result");
            cleanExit = Text(user, "state") == "complete" && runtime.GetProperty("normalUserProcessExit").GetBoolean() &&
                runtime.GetProperty("unexpectedFaults").GetArrayLength() == 0;
            failed = Text(user, "state") == "failed";
            var marker = Path.Combine(backup, "duplicate-of.json");
            var prior = Path.Exists(marker);
            var snapshot = Snapshot(backup, audit.GetProperty("files"), delete: true,
                currentCareer: Text(session.GetProperty("career"), "id") == "current", alreadyRemoved: prior);
            if (!prior) return snapshot;

            // A previous pass can have deduplicated the save set before trace archiving was available.
            // Only use a witness independently verified in this installation, never a path from the marker.
            if (snapshot == null || !copies.TryGetValue(snapshot, out var retained) || ReadReceiptPath(marker, "retainedRun") != retained)
                throw new IOException("Missing verified backup copy.");
            VerifyCopy(retained, snapshot);
            return null;
        }

        private static bool Unchanged(JsonElement item) => item.GetProperty("unchanged").GetBoolean() &&
            Text(item, "before").Equals(Text(item, "after"), StringComparison.OrdinalIgnoreCase);

        // A save can span several files. Compare complete ordered sets of original paths and hashes,
        // including Steam metadata, settings and game assets. Never open an original path from a receipt.
        private string? Snapshot(string backup, JsonElement audit, bool delete, bool currentCareer = false, bool alreadyRemoved = false)
        {
            var files = Read(Path.Combine(backup, "manifest.json")).GetProperty("files");
            Require(files.GetArrayLength() is >= 2 and <= 128 && files.GetArrayLength() == audit.GetArrayLength());
            var set = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool saveChanged = false;
            long remaining = 100L * MiB;
            int index = 0;
            foreach (var entry in files.EnumerateArray())
            {
                var original = Text(entry, "path");
                var hash = Text(entry, "before").ToLowerInvariant();
                var path = Path.Combine(backup, $"protected-{index}.bin");
                var check = audit[index++];
                Require(Path.IsPathFullyQualified(original) && set.TryAdd(original, hash) && Text(entry, "backup") == path &&
                    Text(check, "path") == original && Text(check, "before").Equals(hash, StringComparison.OrdinalIgnoreCase));
                // Normal Steam career progress can change during play. Keep that entire pre-session
                // snapshot, even if it matches another one. Any other difference blocks all cleanup.
                if (!Unchanged(check))
                {
                    Require(currentCareer && !check.GetProperty("unchanged").GetBoolean() &&
                        Regex.IsMatch(original, @"\\userdata\\[0-9]+\\44350\\", RegexOptions.IgnoreCase));
                    saveChanged = true;
                }
                if (alreadyRemoved) continue;
                var file = Open(path, remaining, delete);
                remaining -= file.Length;
                Require(Matches(file, hash));
                if (delete) protectedFiles.Add(file);
            }
            return saveChanged ? null : Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(set)));
        }

        internal void VerifyCopy(string retained, string snapshot)
        {
            var backup = Path.Combine(retained, "backup");
            Updates.PlainPath(backup);
            var audit = Read(Path.Combine(backup, "preservation-audit.json"));
            Require(Text(audit, "run") == retained && Snapshot(backup, audit.GetProperty("files"), delete: false) == snapshot);
            Remove.AddRange(protectedFiles);
        }

        internal void RecordCopy(string retained)
        {
            var path = Path.Combine(run, "backup", "duplicate-of.json");
            outputs.Add(path, JsonSerializer.SerializeToUtf8Bytes(new { schema = 1, retainedRun = retained, protectedFiles = protectedFiles.Count }));
        }

        // All compression and file comparisons happen before the launch lock. Publish only new files.
        // Keep verified outputs locked until the last source handle is closed, including on partial failure.
        internal long WriteOutputs()
        {
            var before = held.Count;
            long written = 0;
            try
            {
                foreach (var (path, bytes) in outputs)
                {
                    Updates.PlainPath(path);
                    var file = OpenPlainFile(path, forDeletion: false, createNew: true);
                    held.Add(file);
                    file.Write(bytes);
                    file.Flush(true);
                    file.Position = 0;
                    var saved = new byte[bytes.Length];
                    file.ReadExactly(saved);
                    Require(file.Length == bytes.Length && bytes.AsSpan().SequenceEqual(saved));
                    written += file.Length;
                }
                return written;
            }
            catch
            {
                foreach (var output in held.Skip(before)) DeleteVerified(output);
                throw;
            }
        }

        private void Staged(string name, JsonElement record, string hash = "sha256") =>
            Staged(name, Text(record, hash).ToLowerInvariant());

        private void Staged(string name, string hash)
        {
            var path = Path.Combine(run, name);
            if (!File.Exists(path)) return;
            var file = Open(path, 32 * MiB, delete: true);
            if (Matches(file, hash)) Remove.Add(file);
        }
    }
}
