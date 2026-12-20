using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GRID2VR;

internal static partial class DownloadCleanup
{
    private sealed partial class RestoredSession
    {
        internal void SelectLogs()
        {
            // These are standalone telemetry streams. Keep status, summaries and all recovery
            // inputs loose, including the reports whose digests are part of the cleanup plan.
            var reports = Path.Combine(run, ReportArchive);
            if (!Path.Exists(reports))
            {
                var details = new Dictionary<string, FileStream>();
                foreach (var name in new[] { "preview-mirror", "instance-capacity", "camera-path", "screen-ui-cameras",
                    "opponent-lod-runtime", "spotlight-witness", "opponent-lod-transaction", "cockpit-animation",
                    "scene-readiness", "compute-schedules", "alternate-visibility", "visibility-handoff" })
                {
                    var segment = name + ".jsonl";
                    var source = Path.Combine(run, segment);
                    if (!File.Exists(source) || new FileInfo(source).Length > MiB) continue;
                    var file = Open(source, MiB, delete: true);
                    if (file.Length > 0 && DuringSession(file)) details.Add(segment, file);
                }
                Archive(reports, details);
            }
            // Fault reports, the worker log and recovery evidence always stay beside the archive.
            var path = Path.Combine(run, LogArchive);
            if (!cleanExit && (!failed || Path.Exists(path))) return;
            var traces = new Dictionary<string, FileStream>();
            foreach (var name in new[] { "engine.log", "trace.log", "openxr-session.log", "replay-work.txt" })
                foreach (var segment in new[] { name, name + ".previous" })
                {
                    var source = Path.Combine(run, segment);
                    if (!File.Exists(source)) continue;
                    var file = Open(source, MiB, delete: true);
                    if (!DuringSession(file)) continue;
                    if (cleanExit) Remove.Add(file);
                    else if (file.Length > 0) traces.Add(segment, file);
                }
            Archive(path, traces);
        }

        private bool DuringSession(FileStream file)
        {
            var written = File.GetLastWriteTimeUtc(file.SafeFileHandle);
            return written >= started && written <= finished;
        }

        internal void SelectMirrorCaptures()
        {
            var state = Path.Combine(run, "rear-mirror-state.log");
            var request = Path.Combine(run, "rear-mirror.request");
            if (!File.Exists(state) || !File.Exists(request)) return;
            // The request is written during launch preparation, before the session starts.
            if (Open(request, 4096).Length == 0) return;
            var log = Open(state, MiB);
            if (!DuringSession(log)) return;
            using var reader = new StreamReader(log, leaveOpen: true);
            var lines = reader.ReadToEnd();
            for (int i = 0; i < 4; i++)
            {
                var name = $"rear-mirror-{i}";
                var path = Path.Combine(run, name + ".ppm");
                if (!File.Exists(path) || !Regex.IsMatch(lines, $@"(?m)^frame=[0-9]+ dumped={name}\r?$")) continue;
                var file = Open(path, 8 * MiB, delete: true);
                if (!DuringSession(file)) continue;
                var prefix = new byte[Math.Min(32, file.Length)];
                file.ReadExactly(prefix);
                var header = Regex.Match(Encoding.ASCII.GetString(prefix), @"\AP6\n([1-9][0-9]{0,3}) ([1-9][0-9]{0,3})\n255\n");
                if (!header.Success) continue;
                int width = int.Parse(header.Groups[1].Value), height = int.Parse(header.Groups[2].Value);
                if (width <= 1024 && height <= 2048 && file.Length == header.Length + 3L * width * height) Remove.Add(file);
            }
        }

        private void Archive(string path, Dictionary<string, FileStream> traces)
        {
            if (traces.Count == 0) return;

            // At most twelve 1 MiB segments. Keep the original names so a standard ZIP reader
            // can extract them straight into a troubleshooting copy of this session.
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var (name, file) in traces)
                {
                    var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                    entry.LastWriteTime = File.GetLastWriteTimeUtc(file.SafeFileHandle).ToLocalTime();
                    using var output = entry.Open();
                    file.CopyTo(output);
                }
            if (buffer.Length >= traces.Values.Sum(file => file.Length)) return;

            buffer.Position = 0;
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true))
            {
                Require(zip.Entries.Count == traces.Count);
                foreach (var (name, source) in traces)
                {
                    var entry = zip.GetEntry(name) ?? throw new IOException("Missing archived trace.");
                    Require(entry.Length == source.Length);
                    using var input = entry.Open();
                    var restored = new byte[entry.Length];
                    input.ReadExactly(restored);
                    var original = new byte[source.Length];
                    source.Position = 0;
                    source.ReadExactly(original);
                    Require(input.ReadByte() == -1 && original.AsSpan().SequenceEqual(restored));
                }
            }
            outputs.Add(path, buffer.ToArray());
            Remove.AddRange(traces.Values);
        }
    }
}
