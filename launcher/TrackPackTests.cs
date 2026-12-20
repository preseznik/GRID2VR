extern alias trackconverter;
using System.Security.Cryptography;
using System.Text.Json;
using TrackConverterCli = trackconverter::GRID2VR.Tracks.TrackConverterCli;

namespace GRID2VR;

// Track packs (tools/track-converter/TrackPack.cs) through the converter's command line, as
// the launcher runs it: a pack ships only our bytes and patches of the player's own game
// files, installs byte-identical, builds deterministically, and refuses a changed game file,
// a damaged patch and a manifest with unknown fields or unsafe paths.
internal static class TrackPackTests
{
    internal static void Run(string fixture)
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception("Track packs: " + message); }
        var root = Path.Combine(fixture, "track-pack-test");
        string game = Path.Combine(root, "game"), converted = Path.Combine(root, "converted");
        var random = new Random(2026);
        byte[] Bytes(int count) { var bytes = new byte[count]; random.NextBytes(bytes); return bytes; }
        static void Write(string path, byte[] bytes) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); }
        static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

        // The player's game: a donor venue file and two language files (the executable is not a base).
        // The languages share a block, and one shares a block with the venue file.
        byte[] venue = Bytes(8192), language = [.. Bytes(3000), .. venue[5000..5100], .. Bytes(996)], french = [.. language[..1000], .. Bytes(3000)];
        string gameVenue = Path.Combine(game, "tracks", "locations", "circuits", "brands_hatch", "venue.bin"), gameLanguage = Path.Combine(game, "language", "language_eng.lng"),
            gameFrench = Path.Combine(game, "language", "language_fre.lng");
        Write(Path.Combine(game, "grid2_avx.exe"), Bytes(64)); Write(gameVenue, venue); Write(gameLanguage, language); Write(gameFrench, french);

        // A conversion: an unmodified copy, edited copies and a file entirely our own. The track
        // file holds bytes that are in a language file too, but must come from the venue file.
        string location = Path.Combine(converted, "overlay", "tracks", "locations", "circuits", "g2vr_test");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(converted).FullName, "custom-track.json"),
            "{\"schema\":1,\"tracks\":[{\"id\":\"circuits/g2vr_test/route_0\",\"label\":\"Test\"}],\"source\":\"test\",\"kind\":\"route-probe\",\"quality\":\"standard\"}");
        Write(Path.Combine(location, "venue.bin"), venue);
        Write(Path.Combine(converted, "overlay", "language", "language_eng.lng"), [.. language[..2000], .. Bytes(40), .. language[2040..], .. Bytes(30)]);
        Write(Path.Combine(converted, "overlay", "language", "language_fre.lng"), [.. french[..900], .. Bytes(20), .. french[900..], .. Bytes(30)]);
        Write(Path.Combine(location, "route_0", "track.jpk"), [.. Bytes(2000), .. venue[5000..5100], .. Bytes(2900)]);
        File.WriteAllText(Path.Combine(converted, "inputs.json"), JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [Path.Combine(game, "grid2_avx.exe")] = Hash(Path.Combine(game, "grid2_avx.exe")), [gameVenue] = Hash(gameVenue), [gameLanguage] = Hash(gameLanguage), [gameFrench] = Hash(gameFrench),
        }));

        string error = "";
        int Cli(params string[] args)
        {
            var (output, errors) = (Console.Out, Console.Error); var captured = new StringWriter();
            Console.SetOut(TextWriter.Null); Console.SetError(captured);
            try { return TrackConverterCli.Run(args); }
            finally { Console.SetOut(output); Console.SetError(errors); error = captured.ToString(); }
        }
        static string[] Tree(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal)];
        static void Copy(string from, string to) { foreach (var file in Tree(from)) Write(Path.Combine(to, file), File.ReadAllBytes(Path.Combine(from, file))); }

        string pack = Path.Combine(root, "pack"), again = Path.Combine(root, "pack-again");
        Check(Cli("pack-track", converted, game, "test_pack", pack) == 0, "pack-track failed: " + error);
        Check(Cli("pack-track", converted, game, "test_pack", again) == 0 && Tree(pack).SequenceEqual(Tree(again)) &&
              Tree(pack).All(f => File.ReadAllBytes(Path.Combine(pack, f)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(again, f)))), "packing is deterministic");
        using (var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(pack, "track-pack.json"))))
        {
            var from = manifest.RootElement.GetProperty("Files").EnumerateArray().ToDictionary(f => f.GetProperty("Path").GetString()!, f => f.GetProperty("From").GetString());
            Check(from.Count == 5 && from["custom-track.json"] == "pack" && from["overlay/tracks/locations/circuits/g2vr_test/venue.bin"] == "game" &&
                  from["overlay/language/language_eng.lng"] == "patch" && from["overlay/language/language_fre.lng"] == "patch" &&
                  from["overlay/tracks/locations/circuits/g2vr_test/route_0/track.jpk"] == "patch", "file sources");
            Check(manifest.RootElement.GetProperty("Game").GetArrayLength() == 3, "the executable is not a pack dependency");
        }
        // No 16-byte run of a game file is anywhere in the pack.
        var windows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bytes in new[] { venue, language, french }) for (int i = 0; i + 16 <= bytes.Length; i++) windows.Add(Convert.ToHexString(bytes, i, 16));
        foreach (var file in Tree(pack))
        {
            var bytes = File.ReadAllBytes(Path.Combine(pack, file));
            for (int i = 0; i + 16 <= bytes.Length; i++) Check(!windows.Contains(Convert.ToHexString(bytes, i, 16)), "game bytes in " + file);
        }

        string installed = Path.Combine(root, "installed");
        Check(Cli("install-pack", pack, game, installed) == 0, "install-pack failed: " + error);
        var expected = Tree(converted).Where(f => f != "inputs.json").ToArray();
        Check(Tree(installed).SequenceEqual(expected) && expected.All(f => Hash(Path.Combine(installed, f)) == Hash(Path.Combine(converted, f))), "installed files equal the conversion");

        // A player's game without one language and with another changed: only those two titles are skipped.
        string languages = Path.Combine(root, "game-languages"); Copy(game, languages);
        File.Delete(Path.Combine(languages, "language", "language_fre.lng"));
        var edited = File.ReadAllBytes(Path.Combine(languages, "language", "language_eng.lng")); edited[100] ^= 1; File.WriteAllBytes(Path.Combine(languages, "language", "language_eng.lng"), edited);
        string partial = Path.Combine(root, "installed-languages");
        Check(Cli("install-pack", pack, languages, partial) == 0, "missing and changed language files are skipped: " + error);
        var withoutLanguages = expected.Where(f => !f.StartsWith(Path.Combine("overlay", "language"), StringComparison.Ordinal)).ToArray();
        Check(withoutLanguages.Length == expected.Length - 2 && Tree(partial).SequenceEqual(withoutLanguages) &&
              withoutLanguages.All(f => Hash(Path.Combine(partial, f)) == Hash(Path.Combine(converted, f))), "only the language overlays are skipped");
        // Any other game file that differs from the pack's version, or is missing, is refused.
        string changed = Path.Combine(root, "game-changed"); Copy(game, changed);
        var venueEdited = File.ReadAllBytes(Path.Combine(changed, Path.GetRelativePath(game, gameVenue))); venueEdited[100] ^= 1; File.WriteAllBytes(Path.Combine(changed, Path.GetRelativePath(game, gameVenue)), venueEdited);
        Check(Cli("install-pack", pack, changed, Path.Combine(root, "installed-changed")) == 1 && error.Contains("differs from the version this track was made for"), "a changed game file is refused: " + error);
        File.Delete(Path.Combine(changed, Path.GetRelativePath(game, gameVenue)));
        Check(Cli("install-pack", pack, changed, Path.Combine(root, "installed-missing")) == 1 && error.Contains("Your GRID 2 is missing tracks/locations/circuits/brands_hatch/venue.bin"), "a missing game file is refused: " + error);
        // A damaged patch.
        string damaged = Path.Combine(root, "pack-damaged"); Copy(pack, damaged);
        var patch = Path.Combine(damaged, "patches", "overlay", "language", "language_eng.lng.g2vrpatch");
        var patchBytes = File.ReadAllBytes(patch); patchBytes[^2] ^= 1; File.WriteAllBytes(patch, patchBytes);
        Check(Cli("install-pack", damaged, game, Path.Combine(root, "installed-damaged")) == 1 && error.Contains("damaged"), "a damaged patch is refused: " + error);
        // Manifests: an unknown field, and a path out of the pack layout.
        string Manifest(string name, Func<string, string> edit)
        {
            var folder = Path.Combine(root, name); Copy(pack, folder);
            var path = Path.Combine(folder, "track-pack.json"); File.WriteAllText(path, edit(File.ReadAllText(path)));
            return folder;
        }
        var unknown = Manifest("pack-unknown", json => json.Replace("\"Schema\": 1,", "\"Schema\": 1, \"Run\": \"x\","));
        Check(Cli("install-pack", unknown, game, Path.Combine(root, "installed-unknown")) == 1 && error.Contains("Unreadable track pack manifest"), "an unknown manifest field is refused: " + error);
        var escape = Manifest("pack-escape", json => json.Replace("overlay/tracks/locations/circuits/g2vr_test/route_0/track.jpk", "overlay/../track.jpk"));
        Check(Cli("install-pack", escape, game, Path.Combine(root, "installed-escape")) == 1 && error.Contains("Unsupported path") && !File.Exists(Path.Combine(root, "track.jpk")), "an unsafe path is refused: " + error);

        Launcher(root, game, converted, pack, expected, Check);
    }

    // The launcher side (CustomTracks): reading a pack from a folder or .zip, unpacking only the
    // pack layout, the staged install through GRID2VR.exe --install-pack, discovery and updates.
    static void Launcher(string root, string game, string converted, string pack, string[] expected, Action<bool, string> Check)
    {
        static string[] Tree(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal)];
        static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        var source = new CustomTrackSource("circuits/g2vr_test/route_0", "Test", "", "test", "route_0", "test_pack", "its test pack", 1, "track pack", "", "") { Kind = CustomTrackKind.Pack };
        var manifestSha = Sha(Path.Combine(pack, CustomTracks.PackManifestName));

        var folder = CustomTracks.ReadPack(pack, source);
        Check(folder is { Zip: false } && folder.Sha256 == manifestSha && folder.InstallBytes == Tree(converted).Where(f => f != "inputs.json").Sum(f => new FileInfo(Path.Combine(converted, f)).Length) &&
              CustomTracks.ReadPack(Path.Combine(pack, CustomTracks.PackManifestName), source)?.Path == folder.Path, "a pack folder (or its manifest) is read");
        Check(CustomTracks.ReadPack(pack, source with { Pack = "other_pack" }) is null && CustomTracks.ReadPack(pack, source with { Id = "circuits/g2vr_other/route_0" }) is null &&
              CustomTracks.ReadPack(Path.Combine(root, "missing"), source) is null && CustomTracks.ReadPack(game, source) is null, "another track's pack, or no pack, is not this track's");
        string flat = Path.Combine(root, "pack-flat.zip"), nested = Path.Combine(root, "pack-nested.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(pack, flat);
        System.IO.Compression.ZipFile.CreateFromDirectory(pack, nested, System.IO.Compression.CompressionLevel.Fastest, includeBaseDirectory: true);
        var zipped = CustomTracks.ReadPack(nested, source);
        Check(CustomTracks.ReadPack(flat, source) is { Zip: true } flatPack && flatPack.Sha256 == manifestSha && zipped is { Zip: true } && zipped.Sha256 == manifestSha && zipped.UnpackBytes > 0,
              "a .zip with the pack at its root or in one top folder is read");
        var unpacked = CustomTracks.Unpack(nested, Path.Combine(root, "unpacked"));
        Check(Tree(unpacked).SequenceEqual(Tree(pack)) && Tree(pack).All(f => Sha(Path.Combine(pack, f)) == Sha(Path.Combine(unpacked, f))), "unpacking restores the pack");

        // A .zip may hold only the pack layout, with safe names.
        var manifestBytes = File.ReadAllBytes(Path.Combine(pack, CustomTracks.PackManifestName));
        string Zip(string name, string entry)
        {
            var path = Path.Combine(root, name);
            using var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
            using (var stream = archive.CreateEntry(CustomTracks.PackManifestName).Open()) stream.Write(manifestBytes);
            using (var stream = archive.CreateEntry(entry).Open()) stream.Write(new byte[16]);
            return path;
        }
        foreach (var (name, entry) in new[] { ("escape.zip", "../escaped.bin"), ("extra.zip", "readme.txt"), ("device.zip", "files/CON.txt"), ("colon.zip", "files/a:b"), ("rooted.zip", "/files/x.bin") })
        {
            bool refused = false;
            try { CustomTracks.Unpack(Zip(name, entry), Path.Combine(root, "unpacked-" + name)); } catch (InvalidDataException) { refused = true; }
            Check(refused && !Directory.Exists(Path.Combine(root, "unpacked-" + name)) && !File.Exists(Path.Combine(root, "escaped.bin")), "an unsafe or unexpected .zip entry is refused: " + entry);
        }
        var empty = Path.Combine(root, "empty.zip");
        using (System.IO.Compression.ZipFile.Open(empty, System.IO.Compression.ZipArchiveMode.Create)) { }
        bool noManifest = false; try { CustomTracks.Unpack(empty, Path.Combine(root, "unpacked-empty")); } catch (InvalidDataException) { noManifest = true; }
        Check(noManifest && CustomTracks.ReadPack(empty, source) is null, "a .zip without track-pack.json is no pack");

        // The staged install from a .zip: the conversion's files plus the receipt naming the pack.
        var staging = Path.Combine(root, "staging"); Directory.CreateDirectory(staging);
        var output = Path.Combine(staging, "test_pack-1");
        Task.Run(() => CustomTracks.StagePack(source, zipped!, game, output, null, CancellationToken.None)).GetAwaiter().GetResult();
        Check(Tree(output).SequenceEqual(expected.Append(CustomTracks.PackReceiptName).Order(StringComparer.Ordinal)) &&
              expected.All(f => Sha(Path.Combine(output, f)) == Sha(Path.Combine(converted, f))) && !Directory.Exists(output + "-pack"), "a staged install equals the conversion, and the unpacked .zip is removed");
        var staged = CustomTracks.Installed(staging, source.Id).Single();
        Check(staged.PackSha256 == manifestSha, "the receipt names the installed pack");
        bool failed = false;
        try { Task.Run(() => CustomTracks.StagePack(source, folder! with { Path = Path.Combine(root, "pack-damaged") }, game, Path.Combine(staging, "test_pack-2"), null, CancellationToken.None)).GetAwaiter().GetResult(); }
        catch (IOException install) { failed = install.Message.Contains("damaged"); }
        Check(failed, "a damaged pack fails the staged install with its message");
        var percents = new[] { "Unpacked 5/10: x", "Checked game file 1/2: x", "Installed 91/91: x" }.Select(l => CustomTracks.Percent(l, 0)).ToArray();
        Check(percents.SequenceEqual([15, 37, 96]), "track pack progress is staged");

        // Discovery: the newest pack in <data>/track-packs, unless the chosen one is still this track's.
        var launcherRoot = Path.Combine(root, "launcher-root");
        var packs = Path.Combine(AppPaths.Data(launcherRoot), "track-packs"); Directory.CreateDirectory(packs);
        var older = Path.Combine(packs, "test_pack-folder"); Directory.CreateDirectory(older);
        foreach (var file in Tree(pack)) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(older, file))!); File.Copy(Path.Combine(pack, file), Path.Combine(older, file)); }
        File.SetLastWriteTime(Path.Combine(older, CustomTracks.PackManifestName), DateTime.Now.AddHours(-1));
        var newer = Path.Combine(packs, "test_pack.zip"); File.Copy(flat, newer);
        File.Copy(empty, Path.Combine(packs, "unrelated.zip"));
        Check(CustomTracks.FindPack(launcherRoot, source)?.Path == newer, "the newest pack in the track-packs folder is found");
        Check(CustomTracks.ChoosePack(launcherRoot, source, older).Path == older && CustomTracks.FindPack(launcherRoot, source)?.Path == older, "a chosen pack wins");
        bool wrong = false; try { CustomTracks.ChoosePack(launcherRoot, source, Path.Combine(root, "empty.zip")); } catch (IOException) { wrong = true; }
        Check(wrong && CustomTracks.FindPack(launcherRoot, source)?.Path == older, "anything else is refused and the choice kept");

        // Updates: a pack other than the installed one (another manifest) is offered as an update.
        var installs = CustomTracks.Root(launcherRoot); Directory.CreateDirectory(installs);
        Directory.Move(output, Path.Combine(installs, "test_pack"));
        var status = CustomTracks.Status(launcherRoot, source);
        Check(status.Installed?.PackSha256 == manifestSha && !status.Update && CustomTracks.Describe(status).Contains("installed ("), "the installed pack is current");
        var changed = Path.Combine(packs, "test_pack-changed"); Directory.CreateDirectory(changed);
        foreach (var file in Tree(pack)) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(changed, file))!); File.Copy(Path.Combine(pack, file), Path.Combine(changed, file)); }
        File.AppendAllText(Path.Combine(changed, CustomTracks.PackManifestName), "\n");
        CustomTracks.ChoosePack(launcherRoot, source, changed);
        status = CustomTracks.Status(launcherRoot, source);
        Check(status.Update && status.SourceFolder == changed && CustomTracks.Describe(status).Contains("Update available"), "a different pack is an update");
        Check(CustomTracks.Describe(status with { Installed = null, SourceFolder = null, Update = false }).Contains("Choose its .zip file or folder"), "a missing pack names the choice");

        // The build's catalog (tools/data/track-packs.json): Ljubljana City's pack, downloaded from its own
        // release, tagged track-ljubljana_city-<version>. Until that release is published the track is not listed.
        var ljubljana = CustomTracks.PackSource("ljubljana_city")!;
        Dictionary<string, TrackPackDownload> Read(string json) => CustomTracks.ReadDownloads(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        using (var embedded = typeof(CustomTracks).Assembly.GetManifestResourceStream("GRID2VR.TrackPacks.json")!)
        {
            var shipped = CustomTracks.ReadDownloads(embedded)["ljubljana_city"];
            Check(shipped.Tag == "track-ljubljana_city-" + shipped.Version && shipped.Asset.Name == $"GRID2VR-Track-ljubljana_city-{shipped.Version}.zip" &&
                  shipped.Asset.Url.AbsoluteUri == Updates.Repository + "/releases/download/" + shipped.Tag + "/" + shipped.Asset.Name && shipped.Asset.Size > 0 &&
                  CustomTracks.Downloads["ljubljana_city"] == shipped, "the build's catalog pins Ljubljana City's pack to its own track release");
        }
        // Self-tests start with nothing published (SelfTests.Run).
        Check(CustomTracks.Download(ljubljana) is null && !CustomTracks.Listed(ljubljana, null) && !CustomTracks.Listed(ljubljana, new(ljubljana, null, null)) &&
              CustomTracks.Listed(ljubljana, new(ljubljana, pack, null)) && CustomTracks.Supported.Where(s => s.Kind == CustomTrackKind.Convert).All(s => CustomTracks.Listed(s, null)),
              "an unpublished pack is listed only once a pack is on this PC or it is installed");
        string Entry(string id = "ljubljana_city", string version = "1.0.0", string zip = "", string manifest = "", long bytes = 10, string extra = "") =>
            $"{{\"id\":\"{id}\",\"version\":\"{version}\",\"zipBytes\":{bytes},\"zipSha256\":\"{(zip.Length > 0 ? zip : new string('a', 64))}\",\"manifestSha256\":\"{(manifest.Length > 0 ? manifest : new string('b', 64))}\"{extra}}}";
        Check(Read($"{{\"schema\":1,\"packs\":[{Entry()}]}}")["ljubljana_city"] is { Version: "1.0.0", Tag: "track-ljubljana_city-1.0.0" } read && read.Asset.Size == 10 &&
              read.Asset.Url.AbsoluteUri == Updates.Repository + "/releases/download/track-ljubljana_city-1.0.0/GRID2VR-Track-ljubljana_city-1.0.0.zip", "a catalog entry is read");
        foreach (var (json, why) in new[] {
            ($"{{\"schema\":1,\"packs\":[{Entry("misty_loch")}]}}", "a converted track"), ($"{{\"schema\":1,\"packs\":[{Entry("unknown")}]}}", "an unknown pack"),
            ($"{{\"schema\":1,\"packs\":[{Entry(zip: new string('A', 64))}]}}", "an uppercase hash"), ($"{{\"schema\":1,\"packs\":[{Entry(version: "1.0")}]}}", "a bad version"),
            ($"{{\"schema\":1,\"packs\":[{Entry(bytes: Updates.MaxInstaller + 1)}]}}", "an oversized pack"), ($"{{\"schema\":1,\"packs\":[{Entry()},{Entry()}]}}", "a pack listed twice"),
            ($"{{\"schema\":1,\"packs\":[{Entry(extra: ",\"public\":true")}]}}", "an unknown field"), ($"{{\"schema\":2,\"packs\":[]}}", "another schema") })
        {
            bool refused = false; try { Read(json); } catch (Exception) { refused = true; }
            Check(refused, "the catalog refuses " + why);
        }

        // Published: the track-<pack>-<version> release, not a draft, carrying the pinned asset (uploaded,
        // its size, SHA-256 digest and download URL). Anything else is not published; failures are errors.
        var (ok, notFound, failing) = (System.Net.HttpStatusCode.OK, System.Net.HttpStatusCode.NotFound, System.Net.HttpStatusCode.InternalServerError);
        var probe = Read($"{{\"schema\":1,\"packs\":[{Entry(zip: new string('c', 64), bytes: 1234)}]}}")["ljubljana_city"];
        string Release(bool draft = false, string? tag = null, string? name = null, long size = 1234, string? digest = null, string state = "uploaded", string? url = null) =>
            JsonSerializer.Serialize(new { draft, tag_name = tag ?? probe.Tag, assets = new[] { new { name = name ?? probe.Asset.Name, state, size,
                digest = digest ?? "sha256:" + probe.Asset.Sha256, browser_download_url = url ?? probe.Asset.Url.AbsoluteUri } } });
        bool Published(System.Net.HttpStatusCode code, string body)
        {
            using var api = new ReleaseApi(probe.Tag, code, body); using var client = new HttpClient(api);
            return Task.Run(() => new Updates(client).Published(probe.Tag, probe.Asset, CancellationToken.None)).GetAwaiter().GetResult();
        }
        Check(Published(ok, Release()), "a published track release with the pinned asset is published");
        foreach (var (code, body, why) in new[] {
            (notFound, "{}", "a missing tag"), (ok, Release(draft: true), "a draft"), (ok, Release(tag: "v1.0.0"), "another tag"), (ok, Release(name: "other.zip"), "another asset"),
            (ok, Release(size: 1233), "another size"), (ok, Release(digest: "sha256:" + new string('d', 64)), "another digest"), (ok, Release(state: "starter"), "an unfinished upload"),
            (ok, Release(url: "https://example.com/x.zip"), "another download URL") })
            Check(!Published(code, body), "not published: " + why);
        bool Fails(System.Net.HttpStatusCode code, string body) { try { Published(code, body); return false; } catch (Exception error) when (error is HttpRequestException or IOException) { return true; } }
        Check(Fails(failing, "{}") && Fails(ok, "not json") && Fails(ok, "{\"draft\":false}"), "a failed or unreadable response is an error, not an answer");

        // This pack once published: downloaded (size and SHA-256 checked), its manifest checked against the
        // catalog and installed. Keep the download unless cleanup was requested.
        var zipBytes = File.ReadAllBytes(nested);
        var offered = new TrackPackDownload("test_pack", "1.0.0", new("GRID2VR-Track-test_pack-1.0.0.zip",
            new(Updates.Repository + "/releases/download/track-test_pack-1.0.0/GRID2VR-Track-test_pack-1.0.0.zip"), zipBytes.Length, Sha(nested)), manifestSha);
        var savedCatalog = CustomTracks.Downloads; var savedGame = Environment.GetEnvironmentVariable("GRID2VR_GAME_ROOT");
        var downloadRoot = Path.Combine(root, "download-root"); Directory.CreateDirectory(downloadRoot);
        string updates = Path.Combine(AppPaths.Data(downloadRoot), "updates");
        bool NoDownloads() => !Directory.Exists(updates) || !Directory.EnumerateFileSystemEntries(updates).Any();
        void Offer(TrackPackDownload entry, bool published = true) { CustomTracks.Downloads = new Dictionary<string, TrackPackDownload> { [entry.Pack] = entry }; CustomTracks.SetPublished(published ? [entry.Pack] : []); }
        T? Refusal<T>(Func<Task> install) where T : Exception { try { Task.Run(install).GetAwaiter().GetResult(); return null; } catch (T error) { return error; } }
        try
        {
            Environment.SetEnvironmentVariable("GRID2VR_GAME_ROOT", game);
            Offer(offered);
            using (var api = new ReleaseApi("track-test_pack-1.0.0", ok, JsonSerializer.Serialize(new { draft = false, tag_name = "track-test_pack-1.0.0", assets = new[] {
                new { name = offered.Asset.Name, state = "uploaded", size = offered.Asset.Size, digest = "sha256:" + offered.Asset.Sha256, browser_download_url = offered.Asset.Url.AbsoluteUri } } })))
            using (var client = new HttpClient(api))
                Check(Task.Run(() => CustomTracks.QueryPublished(client, CancellationToken.None)).GetAwaiter().GetResult().SetEquals(["test_pack"]) && api.Calls == 1, "the catalog's packs are looked up by their tag");
            Offer(offered, published: false);
            Check(CustomTracks.Status(downloadRoot, source) is { Download: null, SourceFolder: null } unpublished && !CustomTracks.Listed(source, unpublished),
                  "a pack whose release is not published is neither offered nor listed");
            Offer(offered);
            var fresh = CustomTracks.Status(downloadRoot, source);
            Check(fresh.Download == offered && fresh.SourceFolder is null && fresh.Installed is null && !fresh.Update && CustomTracks.Listed(source, fresh) &&
                  CustomTracks.Describe(fresh).Contains("from GRID2VR's releases"), "the published pack is what Install uses");
            using var handler = new PackDownloads(zipBytes, offered.Asset.Url);
            using var http = new HttpClient(handler);
            var lines = new List<(int Percent, string Line)>();
            Task.Run(() => CustomTracks.InstallPack(downloadRoot, source, new Lines(lines), CancellationToken.None, http)).GetAwaiter().GetResult();
            var done = CustomTracks.Status(downloadRoot, source);
            Check(handler.Calls == 1 && done.Installed is { } installedPack && installedPack.PackSha256 == manifestSha && !done.Update && done.Download == offered &&
                  Tree(installedPack.Folder).SequenceEqual(expected.Append(CustomTracks.PackReceiptName).Order(StringComparer.Ordinal)) &&
                  expected.All(f => Sha(Path.Combine(installedPack.Folder, f)) == Sha(Path.Combine(converted, f))) &&
                  Sha(Path.Combine(updates, offered.Asset.Name)) == offered.Asset.Sha256,
                  "the downloaded pack installs byte-identical and the ZIP remains until scheduled cleanup");
            Check(lines.Any(l => l.Line.StartsWith("Downloading the track pack", StringComparison.Ordinal) && l.Percent == 100) &&
                  lines.Count(l => l.Line.StartsWith("Downloading", StringComparison.Ordinal)) <= 102 && lines.Last().Line == "Test installed.", "download, then install progress");
            Offer(offered with { ManifestSha256 = new string('0', 64) });
            Check(CustomTracks.Status(downloadRoot, source) is { Update: true } later && CustomTracks.Describe(later).Contains("Update available"), "a published newer pack offers an update");

            // A file that is not the catalog's .zip, or whose manifest is not the catalog's, installs nothing.
            CustomTracks.Remove(downloadRoot, source);
            File.Delete(Path.Combine(updates, offered.Asset.Name));
            Offer(offered); handler.Bytes = File.ReadAllBytes(flat);
            Check(Refusal<IOException>(() => CustomTracks.InstallPack(downloadRoot, source, null, CancellationToken.None, http)) is not null &&
                  CustomTracks.Status(downloadRoot, source).Installed is null && NoDownloads(), "a download that differs from the catalog is discarded");
            handler.Bytes = zipBytes; Offer(offered with { ManifestSha256 = new string('0', 64) });
            Check(Refusal<InvalidDataException>(() => CustomTracks.InstallPack(downloadRoot, source, null, CancellationToken.None, http)) is not null &&
                  CustomTracks.Status(downloadRoot, source).Installed is null && NoDownloads(), "a download whose pack is not the catalog's is refused and removed");
            // A release taken down after the check: a plain message (the panel shows IOException messages).
            handler.Status = notFound; Offer(offered);
            Check(Refusal<IOException>(() => CustomTracks.InstallPack(downloadRoot, source, null, CancellationToken.None, http))?.Message.Contains("not on GRID2VR's releases page (track-test_pack-1.0.0)") == true &&
                  CustomTracks.Status(downloadRoot, source).Installed is null, "a missing release download installs nothing and says so");
            CustomTracks.ChoosePack(downloadRoot, source, older);
            Check(CustomTracks.Status(downloadRoot, source) is { Download: null } chosen && chosen.SourceFolder == older, "a pack the user chose wins over the published one");
        }
        finally { CustomTracks.Downloads = savedCatalog; CustomTracks.SetPublished([]); Environment.SetEnvironmentVariable("GRID2VR_GAME_ROOT", savedGame); }
    }

    // GitHub's release-by-tag endpoint for one tag.
    private sealed class ReleaseApi(string tag, System.Net.HttpStatusCode status, string body) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            ++Calls;
            if (request.RequestUri?.AbsoluteUri != Updates.Feed + "/tags/" + tag) throw new Exception("Track packs: asked " + request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    // Serves one release asset from memory.
    private sealed class PackDownloads(byte[] bytes, Uri url) : HttpMessageHandler
    {
        internal byte[] Bytes { get; set; } = bytes;
        internal System.Net.HttpStatusCode Status { get; set; } = System.Net.HttpStatusCode.OK;
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            ++Calls;
            if (request.RequestUri != url) throw new Exception("Track packs: downloaded from " + request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new ByteArrayContent(Bytes) });
        }
    }

    // Progress in order, on the reporting thread.
    private sealed class Lines(List<(int Percent, string Line)> lines) : IProgress<(int Percent, string Line)>
    {
        public void Report((int Percent, string Line) value) { lock (lines) lines.Add(value); }
    }
}
