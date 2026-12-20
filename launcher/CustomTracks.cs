using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace GRID2VR;

// A track GRID2VR converts from another game the user owns, or installs from a prebuilt
// track pack. As in DiRT2VR, the converter is compiled into this launcher and runs in a
// child process of it (GRID2VR.exe --convert-track / --install-pack), and only the pinned
// source version is accepted. A track pack (tools/track-converter/TrackPack.cs) carries
// only our bytes: the GRID 2 files it needs are copied from the player's installation and
// patched there, every file hash checked. Either way the result loads through GRID 2's
// own -mod overlay (tools/session_config.py custom_tracks); the game installation is never written.
internal enum CustomTrackKind { Convert, Pack }
internal sealed record CustomTrackSource(string Id, string Label, string SteamAppId, string SourceTrack, string Layout, string Pack, string Requirement, long RequiredBytes,
    string SourceName, string Summary, string Description)
{
    // Several independently installed routes can belong to one entry in the browser.
    internal string? Venue { get; init; }
    internal string BrowserKey => Venue ?? Id;
    public string LayoutName { get; init; } = "";
    internal string RouteLabel => Venue == null ? Label : $"{Venue} {LayoutName}";
    internal CustomTrackKind Kind { get; init; } = CustomTrackKind.Convert;
    // Lighting presets the converter builds (tools/track-converter/LightingPresets.cs): the
    // launcher choice, its label and the GRID 2 lighting set it loads. Daylight is the venue's day set.
    internal CustomCondition[] Conditions { get; init; } = [CustomTracks.Daylight];
    public override string ToString() => Label;
}
internal sealed record CustomCondition(string Id, string Label, string Lighting)
{
    public override string ToString() => Label;
}
// HighQuality: built with high quality assets (manifest "quality": "high"; source texture resolutions).
// PackSha256: the track pack it was installed from (its track-pack.json), from the install receipt.
internal sealed record CustomTrackPack(string Folder, long Bytes, DateTime Built, bool HighQuality = false, string? PackSha256 = null);
// Update: a track pack other than the installed one would be installed. For a track pack, exactly
// one of SourceFolder (a pack on this PC) and Download (this release's pack) is what Install uses.
internal sealed record CustomTrackStatus(CustomTrackSource Source, string? SourceFolder, CustomTrackPack? Installed, bool Update = false, TrackPackDownload? Download = null);
// A track pack for one supported track: a folder holding track-pack.json, or a .zip of one
// (at its root or in a single top folder). Sha256 identifies the pack (its manifest).
internal sealed record TrackPackSource(string Path, bool Zip, string Sha256, long InstallBytes, long UnpackBytes, DateTime Written);
// A track pack downloaded from its own GitHub release, tagged track-<pack>-<version>
// (tools/data/track-packs.json, embedded at build time; tools/Publish-TrackPack.ps1 publishes it).
// Until that release is published with exactly this .zip, the launcher neither offers nor lists it.
internal sealed record TrackPackDownload(string Pack, string Version, ReleaseInstaller Asset, string ManifestSha256)
{
    internal string Tag => CustomTracks.TrackTag(Pack, Version);
}

internal static class CustomTracks
{
    internal static readonly CustomCondition Daylight = new("day", "Daylight", "day");
    internal static readonly CustomTrackSource[] Supported =
    [
        new("circuits/g2vr_nordschleife/route_0", "Nordschleife", "244210", "ks_nordschleife", "nordschleife", "nordschleife",
            "your own Assetto Corsa with its Nordschleife (ks_nordschleife)", 1536L * 1024 * 1024,
            "Assetto Corsa", "Circuit · 20.7 km",
            "Nürburgring Nordschleife, converted from your Assetto Corsa copy. 20.7 km circuit · Practice and Race · Desktop and VR. Experimental: AI pace is approximate."),
        // Misty Loch 1.4 is a free Assetto Corsa add-on (Reboot Team), installed by the player.
        new("circuits/g2vr_misty_loch/route_0", "Misty Loch", "244210", "rt_misty_loch", "normal", "misty_loch",
            "your own Assetto Corsa with the Misty Loch 1.4 add-on (rt_misty_loch)", 1024L * 1024 * 1024,
            "Assetto Corsa", "Circuit · 6.4 km",
            "Misty Loch, a lakeside road circuit in the Scottish mountains, converted from your Assetto Corsa copy of the Misty Loch 1.4 add-on. 6.4 km circuit · Daylight, Evening and Morning Fog · Practice and Race · Desktop and VR. Experimental: AI pace is approximate.")
        { Conditions = [Daylight, new("evening", "Evening", "day_alt"), new("morning_fog", "Morning Fog", "night_alt")] },
        // The reverse layout is route_1 of the same pack: building either entry builds both.
        new("circuits/g2vr_misty_loch/route_1", "Misty Loch Reverse", "244210", "rt_misty_loch", "reverse", "misty_loch",
            "your own Assetto Corsa with the Misty Loch 1.4 add-on (rt_misty_loch)", 1024L * 1024 * 1024,
            "Assetto Corsa", "Circuit · 6.4 km · reverse",
            "Misty Loch driven anticlockwise, built together with Misty Loch from your Assetto Corsa copy of the Misty Loch 1.4 add-on. 6.4 km circuit · Daylight, Evening and Morning Fog · Practice and Race · Desktop and VR. Experimental: AI pace is approximate.")
        { Conditions = [Daylight, new("evening", "Evening", "day_alt"), new("morning_fog", "Morning Fog", "night_alt")] },
        // GoRacer's Ljubljana City Circuit (the author's own game) ships converted, as a track pack.
        new("circuits/g2vr_ljubljana_city/route_0", "Ljubljana City Circuit", "", "LjubljanaCity", "route_0", "ljubljana_city",
            "its GRID2VR track pack (ljubljana_city)", 1024L * 1024 * 1024,
            "track pack", "Street circuit · 2.9 km",
            "Ljubljana City Circuit, a street circuit through the old town and along the Ljubljanica, from GoRacer. Installs from its track pack and your own GRID 2 files. 2.9 km street circuit · Daylight, Evening and Morning Fog · Practice and Race · Desktop and VR. Experimental: AI pace is approximate.")
        { Kind = CustomTrackKind.Pack, Conditions = [Daylight, new("evening", "Evening", "day_alt"), new("morning_fog", "Morning Fog", "night_alt")] },
        new("circuits/g2vr_spillway_nine/route_0", "Spillway Nine", "", "SpillwayNine", "route_0", "spillway_nine",
            "its GRID2VR track pack (spillway_nine)", 1024L * 1024 * 1024,
            "track pack", "3.4 km",
            "Race through the old industrial market in Daylight, a city of glass and neon at Market Night or the blue domes of Atlantis at Golden Sunset.")
        { Kind = CustomTrackKind.Pack, Venue = "Spillway Nine", LayoutName = "Forward", Conditions = [new("market_night", "Market Night", "night"), new("golden_sunset", "Golden Sunset", "day_alt"), Daylight] },
        new("circuits/g2vr_spillway_reverse/route_0", "Spillway Nine Reverse", "", "SpillwayNineReverse", "route_0", "spillway_reverse",
            "its GRID2VR track pack (spillway_reverse)", 1024L * 1024 * 1024,
            "track pack", "3.4 km",
            "Race downhill through the white colonnades and blue domes of Atlantis at Golden Sunset. Market Night brings neon towers and Daylight returns to the old city.")
        { Kind = CustomTrackKind.Pack, Venue = "Spillway Nine", LayoutName = "Reverse", Conditions = [new("golden_sunset", "Golden Sunset", "day_alt"), new("market_night", "Market Night", "night"), Daylight] },
        new("circuits/g2vr_spillway_snow/route_0", "Spillway Nine Snow Loop", "", "SpillwayNineSnow", "route_0", "spillway_snow",
            "its GRID2VR track pack (spillway_snow)", 1024L * 1024 * 1024,
            "track pack", "3.5 km",
            "Visit the Christmas market under strings of lights. The 16 m wide vertical loop is mandatory. Carry speed into the climb. Fast cars recommended. Snow is visual. Normal asphalt grip.")
        { Kind = CustomTrackKind.Pack, Venue = "Spillway Nine", LayoutName = "Snow Loop", Conditions = [new("snow_mist", "Snow Mist", "night_alt"), new("day", "Winter Sun", "day")] },
    ];

    // The entry whose layout a pack is built from (the first one naming that pack).
    internal static CustomTrackSource? PackSource(string pack) => Supported.FirstOrDefault(s => s.Pack == pack);

    // The presets an installed pack actually contains; Daylight always. Each preset is its own
    // overlay, <pack>/presets/<set>, loaded as the day set (session_config preset_overlay).
    // Older builds kept set-named files in the pack's overlay, which GRID 2 ignores.
    internal static CustomCondition[] Available(CustomTrackStatus status)
    {
        if (status.Installed is not { } pack) return [Daylight];
        string Venue(string set) => Path.Combine([pack.Folder, "presets", set, "tracks", "locations", .. status.Source.Id.Split('/')[..2]]);
        return [.. status.Source.Conditions.Where(c => c.Lighting == "day" || File.Exists(Path.Combine(Venue(c.Lighting), "lighting_day.xml")))];
    }

    // The GRID 2 lighting set for a custom track's condition; Daylight for anything unknown.
    internal static string Lighting(string trackId, string condition) =>
        Supported.SingleOrDefault(s => s.Id == trackId)?.Conditions.SingleOrDefault(c => c.Id == condition)?.Lighting ?? "day";
    const long ManifestLimit = 64 * 1024;

    internal static string Root(string root) => Path.Combine(AppPaths.Data(root), "custom-tracks");
    static string Staging(string root) => Path.Combine(AppPaths.Data(root), "custom-tracks-staging");
    static string ChoicesPath(string root) => Path.Combine(AppPaths.Data(root), "custom-track-sources.json");

    // The source track folder: a folder the user chose (the game folder or the track
    // folder itself), else the game in any Steam library. The AI line and model must exist.
    internal static string? FindSource(CustomTrackSource source, IEnumerable<string>? installs = null, string? chosen = null)
    {
        static bool Complete(CustomTrackSource source, string track) =>
            File.Exists(Path.Combine(track, source.Layout, "ai", "fast_lane.ai")) && File.Exists(Path.Combine(track, source.SourceTrack + ".kn5"));
        if (!string.IsNullOrWhiteSpace(chosen))
        {
            var direct = Path.GetFullPath(chosen);
            foreach (var track in new[] { direct, Path.Combine(direct, "content", "tracks", source.SourceTrack) })
                if (string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(track)), source.SourceTrack, StringComparison.OrdinalIgnoreCase) && Complete(source, track)) return track;
        }
        IEnumerable<string> found;
        try { found = installs ?? Installation.SteamApp(source.SteamAppId).ToArray(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { found = []; }
        foreach (var install in found)
        {
            var track = Path.Combine(install, "content", "tracks", source.SourceTrack);
            if (Complete(source, track)) return track;
        }
        return null;
    }

    internal static string? ChosenFolder(string root, CustomTrackSource source)
    {
        var path = ChoicesPath(root);
        if (!File.Exists(path) || new FileInfo(path).Length > ManifestLimit) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty(source.Pack, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    // Remembers a folder the user picked; refuses one that does not hold the source track.
    internal static string ChooseFolder(string root, CustomTrackSource source, string folder)
    {
        var track = FindSource(source, [], folder) ?? throw new IOException($"That folder does not contain {source.SourceTrack}. Choose your Assetto Corsa folder.");
        SaveChoice(root, source, folder);
        return track;
    }

    static void SaveChoice(string root, CustomTrackSource source, string path)
    {
        Directory.CreateDirectory(AppPaths.Data(root));
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(ChoicesPath(root)) && new FileInfo(ChoicesPath(root)).Length <= ManifestLimit)
            try { choices = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ChoicesPath(root))) ?? choices; } catch (JsonException) { }
        choices[source.Pack] = Path.GetFullPath(path);
        File.WriteAllText(ChoicesPath(root), JsonSerializer.Serialize(choices, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Track packs. Limits follow TrackPack.cs (8 MB manifest, 2 GB a file, 16 GB in all); a .zip
    // may hold only the pack layout (track-pack.json, files/, patches/), with safe relative names.
    internal const string PackManifestName = "track-pack.json", PackReceiptName = "track-pack-install.json";
    const long PackManifestLimit = 8L * 1024 * 1024, PackFileLimit = 2L * 1024 * 1024 * 1024, PackTotalLimit = 16L * 1024 * 1024 * 1024;
    const int PackEntryLimit = 50_000;
    // Where packs are found without a choice: <data>/track-packs, and <package>/track-packs in a release.
    internal static IEnumerable<string> PackFolders(string root) =>
        AppPaths.Packaged(root) ? [Path.Combine(AppPaths.Data(root), "track-packs"), Path.Combine(root, "track-packs")] : [Path.Combine(AppPaths.Data(root), "track-packs")];

    // The pack's prefix inside a .zip ("" or "<top>/"): track-pack.json at the root, or in the only top folder.
    internal static string ZipPrefix(ZipArchive archive)
    {
        static string Name(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/');
        if (archive.Entries.Any(e => Name(e) == PackManifestName)) return "";
        var tops = archive.Entries.Select(e => Name(e)).Where(n => n.Length > 0).Select(n => n.Split('/')[0]).Distinct(StringComparer.Ordinal).ToArray();
        if (tops.Length == 1 && archive.Entries.Any(e => Name(e) == tops[0] + "/" + PackManifestName)) return tops[0] + "/";
        throw new InvalidDataException("No " + PackManifestName + " in this .zip.");
    }

    internal static byte[] ReadBounded(Stream stream, long declared)
    {
        if (declared > PackManifestLimit) throw new InvalidDataException("The track pack manifest exceeds its limit.");
        using var buffer = new MemoryStream();
        var chunk = new byte[81920]; int read;
        while ((read = stream.Read(chunk)) > 0) { buffer.Write(chunk, 0, read); if (buffer.Length > declared) throw new InvalidDataException("The track pack manifest is damaged."); }
        return buffer.ToArray();
    }

    // This track's pack at a path (a .zip, a pack folder or its track-pack.json), or null: unreadable,
    // or a pack for another track. The converter validates everything else when it installs.
    internal static TrackPackSource? ReadPack(string path, CustomTrackSource source)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (File.Exists(path) && string.Equals(Path.GetFileName(path), PackManifestName, StringComparison.OrdinalIgnoreCase)) path = Path.GetDirectoryName(path)!;
            Updates.PlainPath(path);
            byte[] manifest; bool zip; long unpack = 0; DateTime written;
            if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(path);
                if (archive.Entries.Count > PackEntryLimit) return null;
                var prefix = ZipPrefix(archive);
                var entry = archive.Entries.Single(e => e.FullName.Replace('\\', '/') == prefix + PackManifestName);
                using (var stream = entry.Open()) manifest = ReadBounded(stream, entry.Length);
                unpack = archive.Entries.Sum(e => e.Length); zip = true; written = File.GetLastWriteTime(path);
            }
            else if (Directory.Exists(path) && File.Exists(Path.Combine(path, PackManifestName)))
            {
                var file = Path.Combine(path, PackManifestName);
                using (var stream = File.OpenRead(file)) manifest = ReadBounded(stream, stream.Length);
                zip = false; written = File.GetLastWriteTime(file);
            }
            else return null;
            using var document = JsonDocument.Parse(manifest);
            var top = document.RootElement;
            if (top.GetProperty("Schema").GetInt32() != 1 || top.GetProperty("Kind").GetString() != "grid2vr-track-pack" || top.GetProperty("Id").GetString() != source.Pack ||
                !top.GetProperty("Tracks").EnumerateArray().Any(t => t.GetProperty("Id").GetString() == source.Id)) return null;
            long install = top.GetProperty("Files").EnumerateArray().Sum(f => f.GetProperty("Bytes").GetInt64());
            return new(path, zip, Convert.ToHexString(SHA256.HashData(manifest)).ToLowerInvariant(), install, unpack, written);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException) { return null; }
    }

    // The chosen pack when it is still this track's pack; else the newest one in the pack folders.
    internal static TrackPackSource? FindPack(string root, CustomTrackSource source, string? chosen = null)
    {
        chosen ??= ChosenFolder(root, source);
        if (!string.IsNullOrWhiteSpace(chosen) && ReadPack(chosen, source) is { } picked) return picked;
        var found = new List<TrackPackSource>();
        foreach (var folder in PackFolders(root).Where(Directory.Exists))
        {
            try
            {
                Updates.PlainPath(folder);
                foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                    if (!item.Attributes.HasFlag(FileAttributes.ReparsePoint) && (item is DirectoryInfo || item.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)) &&
                        ReadPack(item.FullName, source) is { } pack) found.Add(pack);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return found.OrderByDescending(p => p.Written).FirstOrDefault();
    }

    // Remembers a track pack the user picked; refuses anything that is not this track's pack.
    internal static TrackPackSource ChoosePack(string root, CustomTrackSource source, string path)
    {
        var pack = ReadPack(path, source) ?? throw new IOException($"That is not the {source.Label} track pack. Choose its .zip file, or the folder with its {PackManifestName}.");
        SaveChoice(root, source, pack.Path);
        return pack;
    }

    // The track packs this build can download (tools/data/track-packs.json, embedded); tests swap the catalog.
    internal static IReadOnlyDictionary<string, TrackPackDownload> Downloads { get; set; } = ReadDownloads();

    static Dictionary<string, TrackPackDownload> ReadDownloads()
    {
        using var stream = typeof(CustomTracks).Assembly.GetManifestResourceStream("GRID2VR.TrackPacks.json")
            ?? throw new IOException("The build's track pack catalog is missing.");
        return ReadDownloads(stream);
    }

    // Strict: schema 1, each id a pack-kind track listed once, release-asset sized, lowercase SHA-256s.
    internal static Dictionary<string, TrackPackDownload> ReadDownloads(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        var top = document.RootElement;
        if (top.GetProperty("schema").GetInt32() != 1 || top.EnumerateObject().Count() != 2) throw new IOException("The track pack catalog has an unsupported schema.");
        var found = new Dictionary<string, TrackPackDownload>(StringComparer.Ordinal);
        foreach (var item in top.GetProperty("packs").EnumerateArray())
        {
            var id = item.GetProperty("id").GetString() ?? "";
            var version = item.GetProperty("version").GetString() ?? "";
            var bytes = item.GetProperty("zipBytes").GetInt64();
            var zipSha = item.GetProperty("zipSha256").GetString() ?? "";
            var manifestSha = item.GetProperty("manifestSha256").GetString() ?? "";
            if (item.EnumerateObject().Count() != 5 || PackSource(id) is not { Kind: CustomTrackKind.Pack } ||
                !System.Text.RegularExpressions.Regex.IsMatch(version, @"\A\d+\.\d+\.\d+(-preview\.\d+)?\z") || bytes is <= 0 or > Updates.MaxInstaller ||
                !System.Text.RegularExpressions.Regex.IsMatch(zipSha, @"\A[0-9a-f]{64}\z") || !System.Text.RegularExpressions.Regex.IsMatch(manifestSha, @"\A[0-9a-f]{64}\z") ||
                !found.TryAdd(id, new(id, version, Asset(id, version, bytes, zipSha), manifestSha)))
                throw new IOException("Invalid track pack catalog entry: " + id);
        }
        return found;
    }

    // Each pack is published as its own GitHub release, tagged track-<pack>-<version>, carrying the
    // pinned .zip. Later downloadable tracks use the same prefix; launcher releases are tagged v<version>.
    internal const string TrackTagPrefix = "track-";
    internal static string TrackTag(string pack, string version) => TrackTagPrefix + pack + "-" + version;
    internal static string AssetName(string pack, string version) => $"GRID2VR-Track-{pack}-{version}.zip";
    internal static ReleaseInstaller Asset(string pack, string version, long bytes, string sha) =>
        new(AssetName(pack, version), new(Updates.Repository + "/releases/download/" + TrackTag(pack, version) + "/" + AssetName(pack, version)), bytes, sha);

    // The catalog packs whose release is published with the pinned .zip (Updates.Published), checked
    // once per launcher run; a failed check (offline) is tried again at the next refresh.
    internal static IReadOnlySet<string> Published { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
    static Task? publishedCheck;
    internal static bool PublishedChecked => publishedCheck is { IsCompletedSuccessfully: true };
    internal static Task CheckPublished()
    {
        if (publishedCheck is null || publishedCheck.IsFaulted || publishedCheck.IsCanceled) publishedCheck = Check();
        return publishedCheck;
        static async Task Check()
        {
            using var http = Updates.CreateClient();
            Published = await QueryPublished(http, CancellationToken.None).ConfigureAwait(false);
        }
    }

    // Self-tests and previews never ask GitHub.
    internal static void SetPublished(IEnumerable<string> packs) { Published = new HashSet<string>(packs, StringComparer.Ordinal); publishedCheck = Task.CompletedTask; }

    internal static async Task<IReadOnlySet<string>> QueryPublished(HttpClient http, CancellationToken cancellation)
    {
        var updates = new Updates(http);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var download in Downloads.Values)
            if (await updates.Published(download.Tag, download.Asset, cancellation).ConfigureAwait(false)) found.Add(download.Pack);
        return found;
    }

    // A pack this launcher downloads: in its catalog, and its release is published.
    internal static TrackPackDownload? Download(CustomTrackSource source) =>
        source.Kind == CustomTrackKind.Pack && Downloads.TryGetValue(source.Pack, out var download) && Published.Contains(source.Pack) ? download : null;

    // A track pack track is listed when it can be installed or is: its release is published, a pack
    // for it is on this PC, or it is installed. Otherwise (not published yet, or offline) it is not listed.
    internal static bool Listed(CustomTrackSource source, CustomTrackStatus? status) =>
        source.Kind == CustomTrackKind.Convert || Download(source) is not null || status is { SourceFolder: not null } or { Installed: not null } or { Download: not null };

    // An earlier, complete download of this release's pack (an install that did not finish), or null.
    static string? Downloaded(string root, TrackPackDownload download)
    {
        var path = Path.Combine(AppPaths.Data(root), "updates", download.Asset.Name);
        try
        {
            if (!File.Exists(path)) return null;
            Updates.PlainPath(path);
            using var stream = File.OpenRead(path);
            return stream.Length == download.Asset.Size && Convert.ToHexStringLower(SHA256.HashData(stream)) == download.Asset.Sha256 ? path : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // Installed packs for one track id: folders with a bounded manifest naming it and an overlay.
    internal static CustomTrackPack[] Installed(string customRoot, string id)
    {
        if (!Directory.Exists(customRoot)) return [];
        Updates.PlainPath(customRoot);
        var packs = new List<CustomTrackPack>();
        foreach (var folder in Directory.EnumerateDirectories(customRoot))
        {
            var manifest = Path.Combine(folder, "custom-track.json");
            if (new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint) || !File.Exists(manifest) ||
                new FileInfo(manifest).Length > ManifestLimit || !Directory.Exists(Path.Combine(folder, "overlay"))) continue;
            bool highQuality;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(manifest));
                if (document.RootElement.GetProperty("schema").GetInt32() != 1 ||
                    !document.RootElement.GetProperty("tracks").EnumerateArray().Any(t => t.GetProperty("id").GetString() == id)) continue;
                highQuality = document.RootElement.TryGetProperty("quality", out var quality) && quality.ValueKind == JsonValueKind.String && quality.GetString() == "high";
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { continue; }
            var bytes = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
            // A track pack's files keep the pack's own times: its receipt is written at install.
            var sha = ReceiptSha256(folder);
            packs.Add(new(folder, bytes, File.GetLastWriteTime(sha is null ? manifest : Path.Combine(folder, PackReceiptName)), highQuality, sha));
        }
        return [.. packs.OrderByDescending(p => p.Built)];
    }

    // The track pack an installed folder came from (its receipt), or null for a converted build.
    static string? ReceiptSha256(string folder)
    {
        var receipt = Path.Combine(folder, PackReceiptName);
        if (!File.Exists(receipt) || new FileInfo(receipt).Length > ManifestLimit) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(receipt));
            return document.RootElement.GetProperty("schema").GetInt32() == 1 && document.RootElement.GetProperty("trackPackSha256").GetString() is { Length: 64 } sha ? sha : null;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    internal static CustomTrackStatus Status(string root, CustomTrackSource source)
    {
        var installed = Installed(Root(root), source.Id).FirstOrDefault();
        if (source.Kind == CustomTrackKind.Convert) return new(source, FindSource(source, chosen: ChosenFolder(root, source)), installed);
        // As InstallPack chooses: the pack the user picked, else this release's pack, else one found here.
        var picked = ChosenPack(root, source);
        var download = picked is null ? Download(source) : null;
        var found = picked ?? (download is null ? FindPack(root, source, chosen: "") : null);
        var wanted = found?.Sha256 ?? download?.ManifestSha256;
        return new(source, found?.Path, installed, installed is not null && wanted is not null && installed.PackSha256 != wanted, download);
    }

    // Check every route, even when a missing release has hidden it from the picker.
    // A partial installation can resume without reinstalling completed layouts.
    internal static CustomTrackStatus[] PendingLayouts(CustomTrackSource selected, IReadOnlyDictionary<string, CustomTrackStatus> statuses)
    {
        if (selected.Venue is null) return [];
        var pending = new List<CustomTrackStatus>();
        foreach (var route in Supported.Where(s => s.Venue == selected.Venue))
        {
            if (route.Kind != CustomTrackKind.Pack || !statuses.TryGetValue(route.Id, out var status)) return [];
            if (status.Installed != null && !status.Update) continue;
            if (status.SourceFolder is null && status.Download is null) return [];
            pending.Add(status);
        }
        return [.. pending];
    }

    static TrackPackSource? ChosenPack(string root, CustomTrackSource source) =>
        ChosenFolder(root, source) is { } chosen && !string.IsNullOrWhiteSpace(chosen) ? ReadPack(chosen, source) : null;

    internal static string Describe(CustomTrackStatus status)
    {
        bool pack = status.Source.Kind == CustomTrackKind.Pack;
        var installed = status.Installed is { } done
            ? $"{status.Source.Label}: installed ({(done.HighQuality ? "high quality assets, " : "")}{done.Bytes / (1024.0 * 1024):N0} MB, {(pack ? "installed" : "built")} {done.Built:g})."
            : $"{status.Source.Label}: not installed.";
        if (status.SourceFolder is null && status.Download is { } download)
            return installed + (status.Update ? " Update available: " : " Source: ") + $"track pack {download.Version} from GRID2VR's releases ({Math.Ceiling(download.Asset.Size / 1_000_000d):0} MB download).";
        return installed + (status.SourceFolder is null
            ? " Needs " + status.Source.Requirement + (pack ? ". Choose its .zip file or folder." : ". If Steam does not find it, choose its folder.")
            : (status.Update ? " Update available from: " : " Source: ") + status.SourceFolder);
    }

    // Converter output lines → approximate progress (0–100) for the launcher's bar.
    internal static int Percent(string line, int previous)
    {
        static int Fraction(string line, string prefix, int from, int to)
        {
            var text = line[prefix.Length..]; var slash = text.IndexOf('/'); var end = text.IndexOf(':');
            return slash > 0 && end > slash && int.TryParse(text[..slash], out var done) && int.TryParse(text[(slash + 1)..end], out var total) && total > 0
                ? from + (to - from) * Math.Clamp(done, 0, total) / total : from;
        }
        var value = line.StartsWith("Checked source ", StringComparison.Ordinal) ? Fraction(line, "Checked source ", 0, 10)
            : line.StartsWith("Reading ", StringComparison.Ordinal) ? Math.Min(40, Math.Max(previous, 10) + 2)
            : line.StartsWith("Course ", StringComparison.Ordinal) ? 45
            : line.StartsWith("Collision:", StringComparison.Ordinal) ? 55
            : line.StartsWith("Converting scenery", StringComparison.Ordinal) ? 60
            : line.StartsWith("Writing track tiles", StringComparison.Ordinal) ? 80
            : line.StartsWith("Visuals:", StringComparison.Ordinal) ? 92
            : line.StartsWith("Route probe built", StringComparison.Ordinal) ? 96
            // Track packs: unpacking a .zip (launcher), then install-pack's checks and files.
            : line.StartsWith("Unpacked ", StringComparison.Ordinal) ? Fraction(line, "Unpacked ", 0, 30)
            : line.StartsWith("Checked game file ", StringComparison.Ordinal) ? Fraction(line, "Checked game file ", 30, 45)
            : line.StartsWith("Installed ", StringComparison.Ordinal) ? Fraction(line, "Installed ", 45, 96) : previous;
        return Math.Max(previous, value);
    }

    // Converts into a staging folder, then replaces the installed pack in one move.
    // Requires an idle installation: no session, no GRID 2 process, no pending recovery.
    // High quality assets: source texture resolutions (larger pack, more GPU and 32-bit memory).
    internal const long HighQualityExtraBytes = 1024L * 1024 * 1024;
    internal static async Task Build(string root, CustomTrackSource source, IProgress<(int Percent, string Line)>? progress = null, CancellationToken cancellation = default, bool highQuality = false)
    {
        using var activity = AppPaths.Packaged(root) ? await DownloadCleanup.Downloading(root, cancellation).ConfigureAwait(false) : null;
        Installation.RequireIdle(root);
        var sourceFolder = FindSource(source, chosen: ChosenFolder(root, source)) ?? throw new IOException(source.Label + " needs " + source.Requirement + ".");
        var staging = Staging(root); Directory.CreateDirectory(staging); Updates.PlainPath(staging);
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(staging))!);
        long required = source.RequiredBytes + (highQuality ? HighQualityExtraBytes : 0);
        if (drive.AvailableFreeSpace < required)
            throw new IOException($"Not enough free space to build {source.Label}. Free at least {Math.Ceiling(required / 1073741824.0):0} GB on {drive.Name}");
        var output = Path.Combine(staging, $"{source.Pack}-{DateTime.Now:yyyyMMdd-HHmmss}");
        string[] arguments = ["--convert-track", source.Pack, sourceFolder, AppPaths.Game(root), output, .. highQuality ? new[] { "--high-quality-assets" } : []];
        try
        {
            await RunChild(staging, arguments, $"{source.Label} conversion failed: ", 0, progress, cancellation);
            MoveIntoPlace(root, source, staging, output, "Track conversion produced no installable pack.", progress);
        }
        finally
        {
            if (Directory.Exists(output)) DeletePack(staging, output);
            if (Directory.Exists(staging) && !Directory.EnumerateFileSystemEntries(staging).Any()) Directory.Delete(staging);
        }
    }

    // This launcher as a child process (the converter compiled into it); stdout lines are progress,
    // and stopping kills the child. Returns the last progress value.
    static async Task<int> RunChild(string workingFolder, IEnumerable<string> arguments, string failure, int percent, IProgress<(int Percent, string Line)>? progress, CancellationToken cancellation)
    {
        var self = Environment.ProcessPath ?? throw new IOException("The launcher path is unknown.");
        var info = new ProcessStartInfo(self) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = workingFolder };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        string last = "";
        using var process = Process.Start(info) ?? throw new IOException("Track converter did not start.");
        using var stop = cancellation.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } });
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        // ConfigureAwait(false): callers may block on this from a UI thread (self-tests).
        while (await process.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
            if (line.Trim().Length > 0) { last = line.Trim(); percent = Percent(last, percent); progress?.Report((percent, last)); }
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        var error = (await errors.ConfigureAwait(false)).Trim();
        if (process.ExitCode != 0) throw new IOException(failure + (error.Length > 0 ? error.Split('\n').Last().Trim() : last));
        return percent;
    }

    // Replaces every installed copy of this pack with the staged output in one move.
    static void MoveIntoPlace(string root, CustomTrackSource source, string staging, string output, string missing, IProgress<(int Percent, string Line)>? progress)
    {
        var built = Installed(staging, source.Id).FirstOrDefault(p => p.Folder == output) ?? throw new IOException(missing);
        progress?.Report((98, "Installing…"));
        Installation.RequireIdle(root);
        var installRoot = Root(root); Directory.CreateDirectory(installRoot); Updates.PlainPath(installRoot);
        foreach (var old in PackInstalls(installRoot, source)) DeletePack(installRoot, old.Folder);
        var destination = Path.Combine(installRoot, source.Pack);
        if (Directory.Exists(destination)) destination += "-" + Path.GetFileName(output)[(source.Pack.Length + 1)..];
        Directory.Move(built.Folder, destination);
        progress?.Report((100, source.Label + " installed."));
    }

    // Installs a track pack: a .zip is unpacked into staging first, then install-pack (child
    // process) copies and patches the player's own game files into a staged install, which
    // replaces the installed copy in one move. Requires an idle installation.
    // The pack comes from the user's choice, else its published release (downloaded and checked against
    // the build's catalog), else the newest pack found on this PC. Daily cleanup handles verified local ZIPs.
    internal static async Task InstallPack(string root, CustomTrackSource source, IProgress<(int Percent, string Line)>? progress = null, CancellationToken cancellation = default, HttpClient? http = null)
    {
        using var activity = AppPaths.Packaged(root) ? await DownloadCleanup.Downloading(root, cancellation).ConfigureAwait(false) : null;
        Installation.RequireIdle(root);
        var pack = ChosenPack(root, source);
        if (pack is null && Download(source) is { } download)
        {
            var downloaded = Downloaded(root, download) ?? await DownloadPack(root, source, download, progress, cancellation, http).ConfigureAwait(false);
            pack = ReadPack(downloaded, source);
            if (pack?.Sha256 != download.ManifestSha256)
            {
                // The release file matches the catalog's .zip but not its manifest: never reuse it.
                try { Updates.PlainPath(downloaded); File.Delete(downloaded); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                throw new InvalidDataException($"The downloaded {source.Label} track pack is not the one this launcher expects.");
            }
        }
        pack ??= FindPack(root, source, chosen: "") ?? throw new IOException(source.Label + " needs " + source.Requirement + ". Choose its .zip file or folder.");
        await InstallFrom(root, source, pack, progress, cancellation).ConfigureAwait(false);
    }

    // Into <data>/updates, size and SHA-256 checked as it arrives (Updates.Download); stopping discards it.
    static async Task<string> DownloadPack(string root, CustomTrackSource source, TrackPackDownload download, IProgress<(int Percent, string Line)>? progress, CancellationToken cancellation, HttpClient? http)
    {
        var data = AppPaths.Data(root); Directory.CreateDirectory(data);
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(data))!);
        long required = download.Asset.Size + source.RequiredBytes;
        if (drive.AvailableFreeSpace < required)
            throw new IOException($"Not enough free space to download {source.Label}. Free at least {Math.Ceiling(required / 1073741824.0):0} GB on {drive.Name}");
        var label = $"Downloading the track pack ({Math.Ceiling(download.Asset.Size / 1_000_000d):0} MB)…";
        progress?.Report((0, label));
        using var own = http is null ? Updates.CreateClient() : null;
        try { return await new Updates(http ?? own!).Download(download.Asset, root, new DownloadProgress(progress, label), cancellation).ConfigureAwait(false); }
        catch (HttpRequestException error)
        {
            throw new IOException(error.StatusCode == System.Net.HttpStatusCode.NotFound
                ? $"The {source.Label} track pack is not on GRID2VR's releases page ({download.Tag}). Try again later."
                : $"Could not download the {source.Label} track pack: {error.Message} Check your internet connection and try again.", error);
        }
    }

    // Synchronous, and only when the percentage changes: Progress<T> would queue each 64 KB chunk.
    sealed class DownloadProgress(IProgress<(int Percent, string Line)>? progress, string label) : IProgress<int>
    {
        int last = -1;
        public void Report(int value) { if (value != last) { last = value; progress?.Report((value, $"{label} {value}%")); } }
    }

    static async Task InstallFrom(string root, CustomTrackSource source, TrackPackSource pack, IProgress<(int Percent, string Line)>? progress, CancellationToken cancellation)
    {
        var staging = Staging(root); Directory.CreateDirectory(staging); Updates.PlainPath(staging);
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(staging))!);
        long required = pack.InstallBytes + pack.UnpackBytes + 64L * 1024 * 1024;
        if (drive.AvailableFreeSpace < required)
            throw new IOException($"Not enough free space to install {source.Label}. Free at least {Math.Ceiling(required / 1073741824.0):0} GB on {drive.Name}");
        var output = Path.Combine(staging, $"{source.Pack}-{DateTime.Now:yyyyMMdd-HHmmss}");
        try
        {
            await StagePack(source, pack, AppPaths.Game(root), output, progress, cancellation).ConfigureAwait(false);
            MoveIntoPlace(root, source, staging, output, "The track pack installed no usable track.", progress);
        }
        finally
        {
            if (Directory.Exists(output)) DeletePack(staging, output);
            if (Directory.Exists(staging) && !Directory.EnumerateFileSystemEntries(staging).Any()) Directory.Delete(staging);
        }
    }

    // The staged install of one pack into a new output folder (beside it, "<output>-pack" holds
    // an unpacked .zip until the install ends), with the receipt naming the pack it came from.
    internal static async Task StagePack(CustomTrackSource source, TrackPackSource pack, string game, string output, IProgress<(int Percent, string Line)>? progress, CancellationToken cancellation)
    {
        var unpacked = output + "-pack";
        var staging = Path.GetDirectoryName(Path.GetFullPath(output))!;
        try
        {
            int percent = 0;
            var folder = pack.Path;
            if (pack.Zip)
            {
                folder = Unpack(pack.Path, unpacked, line => { percent = Percent(line, percent); progress?.Report((percent, line)); }, cancellation);
                if (ReadPack(folder, source)?.Sha256 != pack.Sha256) throw new InvalidDataException("The track pack changed while it was unpacked. Choose it again.");
            }
            await RunChild(staging, ["--install-pack", folder, game, output], $"{source.Label} installation failed: ", percent, progress, cancellation).ConfigureAwait(false);
            File.WriteAllText(Path.Combine(output, PackReceiptName), JsonSerializer.Serialize(new { schema = 1, pack = source.Pack, trackPackSha256 = pack.Sha256, from = pack.Path }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { if (Directory.Exists(unpacked)) DeletePack(staging, unpacked); }
    }

    // Unpacks a track pack .zip into a new folder: only the pack layout, safe relative names,
    // bounded counts and sizes; each entry exactly its declared length. Returns the pack folder.
    internal static string Unpack(string zip, string folder, Action<string>? progress = null, CancellationToken cancellation = default)
    {
        folder = Path.GetFullPath(folder);
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("Unpack folder must be new: " + folder);
        using var archive = ZipFile.OpenRead(zip);
        if (archive.Entries.Count > PackEntryLimit) throw new InvalidDataException("The track pack has too many files.");
        var prefix = ZipPrefix(archive);
        var invalid = Path.GetInvalidFileNameChars();
        var files = new List<(ZipArchiveEntry Entry, string Relative)>(); long total = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/')) { if (entry.Length != 0) throw new InvalidDataException("The track pack is damaged."); continue; }
            var relative = name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : null;
            if (relative is null || !(relative == PackManifestName || relative.StartsWith("files/", StringComparison.Ordinal) || relative.StartsWith("patches/", StringComparison.Ordinal)) ||
                name.Split('/').Any(s => s.Length == 0 || s is "." or ".." || s.IndexOfAny(invalid) >= 0 || s.EndsWith('.') || s.EndsWith(' ') || Device(s)))
                throw new InvalidDataException("Unexpected file in the track pack: " + name);
            if (entry.Length > PackFileLimit || (total += entry.Length) > PackTotalLimit) throw new InvalidDataException("The track pack exceeds its size limit.");
            files.Add((entry, relative));
        }
        Directory.CreateDirectory(folder);
        var buffer = new byte[1 << 20]; int done = 0;
        foreach (var (entry, relative) in files)
        {
            cancellation.ThrowIfCancellationRequested();
            var target = Path.GetFullPath(Path.Combine(folder, relative));
            if (!target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unexpected file in the track pack: " + entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            long written = 0;
            using (var input = entry.Open())
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                for (int read; (read = input.Read(buffer)) > 0;)
                {
                    if ((written += read) > entry.Length) throw new InvalidDataException("The track pack is damaged (" + relative + "). Download it again.");
                    output.Write(buffer, 0, read);
                }
            if (written != entry.Length) throw new InvalidDataException("The track pack is damaged (" + relative + "). Download it again.");
            progress?.Invoke($"Unpacked {++done}/{files.Count}: {relative}");
        }
        return folder;
    }

    // Windows device names (CON, NUL, COM1 …), with or without an extension, never name a file.
    static bool Device(string segment) =>
        System.Text.RegularExpressions.Regex.IsMatch(segment.Split('.')[0], @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    internal static int Command(string root, string action, string pack, bool highQuality = false, string? from = null)
    {
        var source = PackSource(pack);
        if (source is null) { Console.Error.WriteLine("Unknown custom track: " + pack); return 2; }
        try
        {
            var report = new Progress<(int Percent, string Line)>(p => Console.WriteLine($"{p.Percent,3}% {p.Line}"));
            if (from is not null) { if (source.Kind != CustomTrackKind.Pack) throw new IOException(source.Label + " is built from its source, not installed from a track pack."); ChoosePack(root, source, from); }
            else if (source.Kind == CustomTrackKind.Pack && action is not "remove")
                try { CheckPublished().GetAwaiter().GetResult(); }
                catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException) { Console.Error.WriteLine("Could not check GRID2VR's releases for track packs: " + error.Message); }
            if (action is "build" or "install")
                (source.Kind == CustomTrackKind.Pack ? InstallPack(root, source, report) : Build(root, source, report, highQuality: highQuality)).GetAwaiter().GetResult();
            else if (action == "remove") Remove(root, source);
            Console.WriteLine(Describe(Status(root, source)));
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Console.Error.WriteLine(error.Message); return 1; }
    }

    internal static void Remove(string root, CustomTrackSource source)
    {
        Installation.RequireIdle(root);
        var installRoot = Root(root);
        foreach (var pack in PackInstalls(installRoot, source)) DeletePack(installRoot, pack.Folder);
    }

    // Installed packs holding any entry built into this one's pack (Misty Loch and its reverse share one).
    static CustomTrackPack[] PackInstalls(string installRoot, CustomTrackSource source) =>
        [.. Supported.Where(s => s.Pack == source.Pack).Append(source).DistinctBy(s => s.Id).SelectMany(s => Installed(installRoot, s.Id)).DistinctBy(p => p.Folder)];
    // Other entries a build or uninstall of this one also changes.
    internal static CustomTrackSource[] Sharing(CustomTrackSource source) => [.. Supported.Where(s => s.Pack == source.Pack && s != source)];

    // Only a direct, unlinked child of its parent is ever deleted.
    static void DeletePack(string parent, string folder)
    {
        var full = Path.GetFullPath(folder);
        if (!string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Refusing to delete outside the custom tracks folder.");
        Updates.PlainPath(full);
        if (new DirectoryInfo(full).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Any(i => i.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Linked files in a custom track pack were retained.");
        Directory.Delete(full, recursive: true);
    }
}
