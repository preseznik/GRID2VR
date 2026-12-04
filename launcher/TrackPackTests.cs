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

        // The player's game: a donor venue file and a language file (the executable is not a base).
        byte[] venue = Bytes(8192), language = Bytes(4096);
        string gameVenue = Path.Combine(game, "tracks", "locations", "circuits", "brands_hatch", "venue.bin"), gameLanguage = Path.Combine(game, "language", "language_eng.lng");
        Write(Path.Combine(game, "grid2_avx.exe"), Bytes(64)); Write(gameVenue, venue); Write(gameLanguage, language);

        // A conversion: an unmodified copy, an edited copy and a file entirely our own.
        string location = Path.Combine(converted, "overlay", "tracks", "locations", "circuits", "g2vr_test");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(converted).FullName, "custom-track.json"),
            "{\"schema\":1,\"tracks\":[{\"id\":\"circuits/g2vr_test/route_0\",\"label\":\"Test\"}],\"source\":\"test\",\"kind\":\"route-probe\",\"quality\":\"standard\"}");
        Write(Path.Combine(location, "venue.bin"), venue);
        Write(Path.Combine(converted, "overlay", "language", "language_eng.lng"), [.. language[..2000], .. Bytes(40), .. language[2040..], .. Bytes(30)]);
        Write(Path.Combine(location, "route_0", "track.jpk"), Bytes(5000));
        File.WriteAllText(Path.Combine(converted, "inputs.json"), JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [Path.Combine(game, "grid2_avx.exe")] = Hash(Path.Combine(game, "grid2_avx.exe")), [gameVenue] = Hash(gameVenue), [gameLanguage] = Hash(gameLanguage),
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
            Check(from.Count == 4 && from["custom-track.json"] == "pack" && from["overlay/tracks/locations/circuits/g2vr_test/venue.bin"] == "game" &&
                  from["overlay/language/language_eng.lng"] == "patch" && from["overlay/tracks/locations/circuits/g2vr_test/route_0/track.jpk"] == "pack", "file sources");
            Check(manifest.RootElement.GetProperty("Game").GetArrayLength() == 2, "the executable is not a pack dependency");
        }
        // No 16-byte run of a game file is anywhere in the pack.
        var windows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bytes in new[] { venue, language }) for (int i = 0; i + 16 <= bytes.Length; i++) windows.Add(Convert.ToHexString(bytes, i, 16));
        foreach (var file in Tree(pack))
        {
            var bytes = File.ReadAllBytes(Path.Combine(pack, file));
            for (int i = 0; i + 16 <= bytes.Length; i++) Check(!windows.Contains(Convert.ToHexString(bytes, i, 16)), "game bytes in " + file);
        }

        string installed = Path.Combine(root, "installed");
        Check(Cli("install-pack", pack, game, installed) == 0, "install-pack failed: " + error);
        var expected = Tree(converted).Where(f => f != "inputs.json").ToArray();
        Check(Tree(installed).SequenceEqual(expected) && expected.All(f => Hash(Path.Combine(installed, f)) == Hash(Path.Combine(converted, f))), "installed files equal the conversion");

        // A player's game file that differs from the pack's version.
        string changed = Path.Combine(root, "game-changed"); Copy(game, changed);
        var edited = File.ReadAllBytes(Path.Combine(changed, "language", "language_eng.lng")); edited[100] ^= 1; File.WriteAllBytes(Path.Combine(changed, "language", "language_eng.lng"), edited);
        Check(Cli("install-pack", pack, changed, Path.Combine(root, "installed-changed")) == 1 && error.Contains("differs from the version this track was made for"), "a changed game file is refused: " + error);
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
    }
}
