using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace GRID2VR;

internal static partial class DownloadCleanup
{
    // Previously shipped catalog entry. It can verify a local ZIP without offering this old pack for download.
    private static readonly TrackPackDownload LjubljanaPreview5 = new("ljubljana_city", "0.1.0-preview.5",
        CustomTracks.Asset("ljubljana_city", "0.1.0-preview.5", 123009896, "4df166749d769b455047323255dd43a909d75f9cb1c1dbcd1c00001344b94bd6"),
        "5dd9bfac27e8e784d5320dd8ac8741482511a23c8444550d86e58ba6ba508dc7");

    private static bool TrackCleanupEnabled(string settings)
    {
        Updates.PlainPath(settings);
        try
        {
            using var file = OpenPlainFile(settings, forDeletion: false);
            if (file.Length > 8192) return false;
            using var doc = JsonDocument.Parse(file, new JsonDocumentOptions { AllowDuplicateProperties = false });
            // Settings are case-insensitive. Never let a second spelling override an opt-out.
            return doc.RootElement.EnumerateObject().All(p => !p.Name.Equals(nameof(Choices.CleanTrackZips), StringComparison.OrdinalIgnoreCase) ||
                p.Value.ValueKind == JsonValueKind.True) && SessionClient.ParseChoices(doc.RootElement.GetRawText()).CleanTrackZips;
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 2) // ERROR_FILE_NOT_FOUND
        {
            return new Choices().CleanTrackZips;
        }
    }

    private static async Task<Result> CleanTrackZips(string data, string game, DateTime cutoff, Stopwatch budget, CancellationToken token)
    {
        var settings = Path.Combine(data, "launcher-settings.json");
        int removed = 0;
        long bytes = 0;
        // Never follow a chosen download path. Only consider exact catalog names in these two local folders.
        foreach (var pack in CustomTracks.Downloads.Values.Append(LjubljanaPreview5))
        foreach (var folder in new[] { "updates", "track-packs" })
        {
            var path = Path.Combine(data, folder, pack.Asset.Name);
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) >= cutoff) continue;
            if (!TrackCleanupEnabled(settings)) return new(true, removed, bytes);
            await YieldIfNeeded(budget, token).ConfigureAwait(false);
            if (!Idle(data, game)) return new(false, removed, bytes);
            var held = new List<FileStream>();
            try
            {
                using var lease = Lease(data, FileShare.None);
                Updates.PlainPath(path);
                using var zip = OpenPlainFile(path, forDeletion: true);
                if (File.GetLastWriteTimeUtc(zip.SafeFileHandle) >= cutoff || zip.Length != pack.Asset.Size ||
                    !Matches(zip, pack.Asset.Sha256) || !InstalledTrackMatches(data, path, pack, zip, held, token)) continue;
                WhileIdle(data, game, token, () =>
                {
                    if (!TrackCleanupEnabled(settings)) return;
                    DeleteVerified(zip);
                    removed++;
                    bytes += pack.Asset.Size;
                });
            }
            catch (Exception error) when (Unavailable(error)) { Debug.WriteLine("Track ZIP retained: " + error.Message); }
            finally { foreach (var file in held) file.Dispose(); }
        }
        return new(true, removed, bytes);
    }

    private static bool InstalledTrackMatches(string data, string path, TrackPackDownload pack, FileStream zip,
        List<FileStream> held, CancellationToken token)
    {
        var folder = Path.Combine(data, "custom-tracks", pack.Pack);
        FileStream Witness(string relative)
        {
            var full = Path.GetFullPath(Path.Combine(folder, relative));
            if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || relative.Contains(':'))
                throw new IOException("Track file outside installed pack.");
            Updates.PlainPath(full);
            var file = OpenPlainFile(full, forDeletion: false);
            held.Add(file);
            return file;
        }

        var receipt = Witness(CustomTracks.PackReceiptName);
        if (receipt.Length > 8192) return false;
        using var install = JsonDocument.Parse(receipt, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var record = install.RootElement;
        if (record.GetProperty("schema").GetInt32() != 1 || record.GetProperty("pack").GetString() != pack.Pack ||
            record.GetProperty("trackPackSha256").GetString() != pack.ManifestSha256 ||
            !string.Equals(record.GetProperty("from").GetString(), path, StringComparison.OrdinalIgnoreCase)) return false;

        zip.Position = 0;
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        var name = CustomTracks.ZipPrefix(archive) + CustomTracks.PackManifestName;
        var entry = archive.Entries.Single(e => e.FullName.Replace('\\', '/') == name);
        using var input = entry.Open();
        var bytes = CustomTracks.ReadBounded(input, entry.Length);
        if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != pack.ManifestSha256) return false;
        var manifest = JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var files = manifest.GetProperty("Files");
        if (manifest.GetProperty("Schema").GetInt32() != 1 || manifest.GetProperty("Kind").GetString() != "grid2vr-track-pack" ||
            manifest.GetProperty("Id").GetString() != pack.Pack || files.GetArrayLength() is < 2 or > 4096) return false;
        bool descriptor = false, overlay = false;
        foreach (var item in files.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var relative = item.GetProperty("Path").GetString() ?? "";
            var file = Witness(relative);
            if (file.Length != item.GetProperty("Bytes").GetInt64() ||
                !Matches(file, item.GetProperty("Sha256").GetString()?.ToLowerInvariant() ?? "")) return false;
            descriptor |= relative == "custom-track.json";
            overlay |= relative.StartsWith("overlay/", StringComparison.Ordinal);
        }
        return descriptor && overlay;
    }
}
