// A distributable custom track pack: a finished conversion without Codemasters bytes.
// It is made on the author's PC from a converted pack (custom-track.json, overlay/,
// presets/) and the game files that conversion read (its inputs.json). Each file is
//   pack:  ours entirely, shipped as is;
//   game:  an unmodified copy of one of the player's own game files;
//   patch: a game file with our edits, rebuilt from ranges of the player's own game
//          files and our bytes.
// Installing only copies, patches and checks SHA-256 hashes; nothing in a pack runs.
// Language files are optional: a player's GRID 2 may lack some of them (or carry its own
// translation). Each language overlay is made only from that same language file, and no other
// file copies from a language file, so installing skips just the title of a language the
// player's game lacks or has changed.
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace GRID2VR.Tracks;

internal static partial class TrackPack
{
    internal const string ManifestName = "track-pack.json", PackKind = "grid2vr-track-pack", PatchSuffix = ".g2vrpatch";
    // Matching: game files are indexed in aligned Block-byte blocks with every place each
    // occurs, so every run of SharedRunLimit bytes or more that a converted file shares with
    // a game file is copied from the player's file, never shipped. A block found more than
    // CommonBlock times across the game files is boilerplate (float and index patterns, like
    // zero padding) and is not indexed. The check reads the finished pack again and fails on
    // any shipped run of SharedRunLimit bytes found in a game file.
    const int Block = 8, SharedRunLimit = 16, CommonBlock = 256;
    const int MaxFiles = 20000, MaxGameFiles = 2000, MaxTracks = 16;
    const long MaxFileBytes = 2L << 30, MaxTotalBytes = 16L << 30, ManifestLimit = 8 << 20;
    static readonly byte[] Magic = "G2VRPAT1"u8.ToArray();
    const byte EndOp = 0, LiteralOp = 1, CopyOp = 2;

    internal sealed record GameFile(string Path, long Bytes, string Sha256);
    internal sealed record PackFile(string Path, long Bytes, string Sha256, string From, int? Game = null, long? PatchBytes = null, string? PatchSha256 = null);
    internal sealed record PackTrack(string Id, string Label);
    internal sealed record Manifest(int Schema, string Kind, string Id, PackTrack[] Tracks, GameFile[] Game, PackFile[] Files);

    static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    static readonly JsonSerializerOptions ReadOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
    };

    [GeneratedRegex("^[a-z0-9][a-z0-9_]{0,39}$")] private static partial Regex IdPattern();
    [GeneratedRegex("^circuits/g2vr_[a-z0-9_]{1,40}/route_[0-9]$")] private static partial Regex TrackIdPattern();
    [GeneratedRegex("^[A-Za-z0-9_-][A-Za-z0-9_.-]{0,127}$")] private static partial Regex SegmentPattern();
    [GeneratedRegex("^[0-9A-F]{64}$")] private static partial Regex HashPattern();
    [GeneratedRegex("^language/language_[a-z]+\\.lng$")] private static partial Regex LanguagePattern();
    const string OverlayPrefix = "overlay/";

    // A game language file (optional), and the language file an overlay output is made from, if it is one.
    internal static bool OptionalGame(string gamePath) => LanguagePattern().IsMatch(gamePath);
    internal static string? OwnLanguage(string path) =>
        path.StartsWith(OverlayPrefix, StringComparison.Ordinal) && LanguagePattern().IsMatch(path[OverlayPrefix.Length..]) ? path[OverlayPrefix.Length..] : null;
    // The game files an output may come from: its own language file for a language overlay; otherwise every non-language file.
    static bool MayUse(string output, string gamePath) => OwnLanguage(output) is { } own ? gamePath == own : !OptionalGame(gamePath);

    // pack-track: a converted pack and the game it was converted against → a track pack.
    internal static void Build(string converted, string gameRoot, string id, string output)
    {
        if (!IdPattern().IsMatch(id)) throw new InvalidDataException("Pack id must be lower-case letters, digits and underscores: " + id);
        converted = Path.GetFullPath(converted); gameRoot = Path.GetFullPath(gameRoot);
        Files.NoLinks(converted);
        var tracks = ConvertedTracks(Path.Combine(converted, "custom-track.json"));
        Files.NewOutput(output, converted, gameRoot);

        // The game files the conversion read, still exactly as they were then.
        var inputs = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(converted, "inputs.json")))
            ?? throw new InvalidDataException("Unreadable inputs.json.");
        var game = new List<GameFile>(); var data = new List<byte[]>();
        foreach (var (relative, hash) in inputs.Select(p => (Relative: GameRelative(gameRoot, p.Key), Hash: p.Value))
                     .Where(p => p.Relative is not null && !p.Relative.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(p => p.Relative, StringComparer.Ordinal))
        {
            var bytes = File.ReadAllBytes(Files.Inside(gameRoot, relative!));
            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            if (!string.Equals(sha, hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Game file changed since the conversion: " + relative);
            game.Add(new(relative!, bytes.Length, sha)); data.Add(bytes);
        }
        Console.WriteLine($"Game files: {game.Count}, {data.Sum(d => (long)d.Length) / 1048576.0:N1} MB.");
        // One index of the non-language files; each language overlay gets one of its own language file.
        byte[][] Only(Func<int, bool> keep) => [.. data.Select((d, i) => keep(i) ? d : [])];
        BlockIndex? index = new(Only(i => !OptionalGame(game[i].Path)), Block, CommonBlock);
        BlockIndex IndexFor(string path) =>
            OwnLanguage(path) is { } own ? new(Only(i => game[i].Path == own), Block, CommonBlock) : index!;

        var files = new List<PackFile>(); var report = new List<object>();
        var paths = Directory.EnumerateFiles(converted, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(converted, f).Replace('\\', '/'))
            .Where(p => p == "custom-track.json" || p.StartsWith("overlay/", StringComparison.Ordinal) || p.StartsWith("presets/", StringComparison.Ordinal))
            .OrderBy(p => p, StringComparer.Ordinal).ToArray();
        int done = 0;
        foreach (var path in paths)
        {
            CheckPath(path);
            var bytes = File.ReadAllBytes(Files.Inside(converted, path));
            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            int same = game.FindIndex(g => g.Sha256 == sha && g.Bytes == bytes.Length && MayUse(path, g.Path));
            if (same >= 0)
            {
                files.Add(new(path, bytes.Length, sha, "game", Game: same));
                report.Add(new { Path = path, From = "game", Bytes = bytes.Length, Game = game[same].Path });
            }
            else
            {
                var ops = Diff(bytes, IndexFor(path));
                long copied = ops.Sum(o => (long)o.CopyLength), literal = bytes.Length - copied;
                if (copied == 0)
                {
                    var target = Files.Inside(output, "files/" + path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    files.Add(new(path, bytes.Length, sha, "pack"));
                    report.Add(new { Path = path, From = "pack", Bytes = bytes.Length });
                }
                else
                {
                    var patch = Files.Inside(output, "patches/" + path + PatchSuffix);
                    Directory.CreateDirectory(Path.GetDirectoryName(patch)!);
                    WritePatch(patch, bytes, ops);
                    files.Add(new(path, bytes.Length, sha, "patch", PatchBytes: new FileInfo(patch).Length, PatchSha256: Files.Hash(patch)));
                    report.Add(new
                    {
                        Path = path, From = "patch", Bytes = bytes.Length, CopiedBytes = copied, OurBytes = literal,
                        Games = ops.Where(o => o.CopyLength > 0).Select(o => game[o.File].Path).Distinct().Order(StringComparer.Ordinal).ToArray(),
                    });
                }
            }
            Console.WriteLine($"Packed {++done}/{paths.Length}: {path}");
        }
        index = null; data.Clear(); GC.Collect();
        var manifest = new Manifest(1, PackKind, id, tracks, [.. game], [.. files]);
        Validate(manifest);
        var manifestPath = Path.Combine(output, ManifestName);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, WriteOptions));

        // A pack that fails the check keeps its files for inspection but is not installable.
        object check;
        try { check = Check(output, gameRoot); }
        catch { File.Delete(manifestPath); throw; }
        var summary = new
        {
            Id = id, Converted = converted, Files = files.Count,
            Ours = Count(files, "pack"), Copied = Count(files, "game"), Patched = Count(files, "patch"),
            PackBytes = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length),
            InstalledBytes = files.Sum(f => f.Bytes), Check = check, PerFile = report,
        };
        File.WriteAllText(output.TrimEnd('\\', '/') + "-report.json", JsonSerializer.Serialize(summary, WriteOptions));
        Console.WriteLine($"Track pack {id}: {files.Count} files ({summary.Ours.Files} ours, {summary.Copied.Files} copied from the game, {summary.Patched.Files} patched), " +
            $"{summary.PackBytes / 1048576.0:N1} MB to ship, {summary.InstalledBytes / 1048576.0:N1} MB installed: " + output);
    }

    sealed record Tally(int Files, long Bytes);
    static Tally Count(List<PackFile> files, string from)
    {
        var mine = files.Where(f => f.From == from).ToArray();
        return new(mine.Length, mine.Sum(f => f.Bytes));
    }

    static PackTrack[] ConvertedTracks(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Unsupported custom-track.json.");
        return [.. document.RootElement.GetProperty("tracks").EnumerateArray().Select(t => new PackTrack(t.GetProperty("id").GetString()!, t.GetProperty("label").GetString()!))];
    }

    static string? GameRelative(string gameRoot, string path)
    {
        var relative = Path.GetRelativePath(gameRoot, Path.GetFullPath(path));
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? null : relative.Replace('\\', '/');
    }

    // install-pack: a track pack and the player's game → the installed pack layout
    // (custom-track.json, overlay/, presets/), each file checked against its SHA-256.
    internal static void Install(string pack, string gameRoot, string output, Action<string>? progress = null)
    {
        pack = Path.GetFullPath(pack); gameRoot = Path.GetFullPath(gameRoot);
        Files.NoLinks(pack);
        var manifest = Load(pack);
        var (gamePaths, unusable) = GamePaths(manifest, gameRoot, progress);
        Files.NewOutput(output, pack, gameRoot);
        int done = 0;
        foreach (var file in manifest.Files)
        {
            string? patch = null;
            var sources = new HashSet<int>();
            if (file.From == "game") sources.Add(file.Game!.Value);
            else if (file.From == "patch")
            {
                patch = Files.Inside(pack, "patches/" + file.Path + PatchSuffix);
                if (!File.Exists(patch) || new FileInfo(patch).Length != file.PatchBytes || Files.Hash(patch) != file.PatchSha256) throw Damaged(file.Path);
                Literals(patch, manifest.Game, file.Bytes, sources);
            }
            // A language overlay made from a language file the player's game lacks or has changed is
            // skipped (that language keeps GRID 2's own title); any other file needs every game file it uses.
            if (sources.Order().FirstOrDefault(g => unusable[g] is not null, -1) is var missing and >= 0)
            {
                if (OwnLanguage(file.Path) is null) throw unusable[missing]!;
                progress?.Invoke($"Installed {++done}/{manifest.Files.Length}: {file.Path} (skipped: {manifest.Game[missing].Path} is missing or changed in your GRID 2)");
                continue;
            }
            var target = Files.Inside(output, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            switch (file.From)
            {
                case "game":
                    File.Copy(gamePaths[file.Game!.Value], target);
                    break;
                case "pack":
                    var source = Files.Inside(pack, "files/" + file.Path);
                    if (!File.Exists(source) || new FileInfo(source).Length != file.Bytes) throw Damaged(file.Path);
                    File.Copy(source, target);
                    break;
                default:
                    ApplyPatch(patch!, manifest.Game, gamePaths, target, file.Bytes);
                    break;
            }
            if (new FileInfo(target).Length != file.Bytes || Files.Hash(target) != file.Sha256) throw Damaged(file.Path);
            progress?.Invoke($"Installed {++done}/{manifest.Files.Length}: {file.Path}");
        }
    }

    static InvalidDataException Damaged(string path) => new("This track pack is damaged (" + path + "). Download it again.");

    // The player's game files, exactly the versions the pack was made from. A missing or changed
    // language file is not fatal here (Unusable holds why); any other one is.
    static (string[] Paths, InvalidDataException?[] Unusable) GamePaths(Manifest manifest, string gameRoot, Action<string>? progress)
    {
        var paths = new string[manifest.Game.Length];
        var unusable = new InvalidDataException?[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            var game = manifest.Game[i];
            paths[i] = Files.Inside(gameRoot, game.Path);
            InvalidDataException? problem = null;
            if (!File.Exists(paths[i])) problem = new($"Your GRID 2 is missing {game.Path}. Verify the game's files in Steam.");
            else if (new FileInfo(paths[i]).Length != game.Bytes || Files.Hash(paths[i]) != game.Sha256)
                problem = new($"Your GRID 2 file {game.Path} differs from the version this track was made for. Verify the game's files in Steam; modded game files are not supported.");
            if (problem is not null && !OptionalGame(game.Path)) throw problem;
            unusable[i] = problem;
            progress?.Invoke($"Checked game file {i + 1}/{paths.Length}: {game.Path}" + (problem is null ? "" : File.Exists(paths[i]) ? " (changed, not used)" : " (not installed)"));
        }
        return (paths, unusable);
    }

    internal static Manifest Load(string pack)
    {
        var path = Files.Inside(pack, ManifestName);
        if (!File.Exists(path)) throw new InvalidDataException("Not a GRID2VR track pack: " + ManifestName + " is missing.");
        if (new FileInfo(path).Length > ManifestLimit) throw new InvalidDataException("Track pack manifest is too large.");
        Manifest manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), ReadOptions) ?? throw new InvalidDataException("Empty track pack manifest."); }
        catch (JsonException error) { throw new InvalidDataException("Unreadable track pack manifest: " + error.Message); }
        Validate(manifest);
        return manifest;
    }

    static void Validate(Manifest manifest)
    {
        static InvalidDataException Bad(string why) => new("Invalid track pack manifest: " + why);
        if (manifest.Schema != 1 || manifest.Kind != PackKind) throw Bad("unsupported schema or kind.");
        if (!IdPattern().IsMatch(manifest.Id)) throw Bad("id.");
        if (manifest.Tracks is not { Length: > 0 and <= MaxTracks }) throw Bad("tracks.");
        foreach (var track in manifest.Tracks)
            if (!TrackIdPattern().IsMatch(track.Id) || track.Label is not { Length: > 0 and <= 80 } || track.Label.Any(char.IsControl)) throw Bad("track " + track.Id + ".");
        if (manifest.Game is not { Length: <= MaxGameFiles } || manifest.Files is not { Length: > 0 and <= MaxFiles }) throw Bad("file counts.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in manifest.Game)
        {
            CheckPath(game.Path);
            if (!seen.Add(game.Path) || game.Bytes is < 0 or > MaxFileBytes || !HashPattern().IsMatch(game.Sha256)) throw Bad("game file " + game.Path + ".");
        }
        seen.Clear(); long total = 0;
        foreach (var file in manifest.Files)
        {
            CheckPath(file.Path);
            if (!(file.Path == "custom-track.json" || file.Path.StartsWith("overlay/", StringComparison.Ordinal) || file.Path.StartsWith("presets/", StringComparison.Ordinal)))
                throw Bad("file outside the pack layout: " + file.Path);
            if (!seen.Add(file.Path) || file.Bytes is < 0 or > MaxFileBytes || !HashPattern().IsMatch(file.Sha256) || (total += file.Bytes) > MaxTotalBytes) throw Bad("file " + file.Path + ".");
            bool valid = file.From switch
            {
                "pack" => file.Game is null && file.PatchBytes is null && file.PatchSha256 is null,
                "game" => file.Game is { } g && g >= 0 && g < manifest.Game.Length && file.PatchBytes is null && file.PatchSha256 is null
                    && manifest.Game[g].Bytes == file.Bytes && manifest.Game[g].Sha256 == file.Sha256,
                "patch" => file.Game is null && file.PatchBytes is > 0 and <= MaxFileBytes && file.PatchSha256 is { } h && HashPattern().IsMatch(h),
                _ => false,
            };
            if (!valid) throw Bad("file " + file.Path + ".");
        }
        if (!seen.Contains("custom-track.json")) throw Bad("custom-track.json is missing.");
    }

    static void CheckPath(string path)
    {
        if (path.Length > 260 || !path.Split('/').All(s => SegmentPattern().IsMatch(s) && s != ".." && !s.EndsWith('.')))
            throw new InvalidDataException("Unsupported path in track pack: " + path);
    }

    // ---- Patches: literal runs of our bytes and copies of ranges of the player's game files.

    internal readonly record struct Op(int LiteralStart, int LiteralLength, int File, long Offset, int CopyLength);

    // Greedy: at each position the longest run shared with a game file, if long enough,
    // becomes a copy; everything between copies is shipped as our bytes.
    static List<Op> Diff(byte[] target, BlockIndex index)
    {
        var ops = new List<Op>();
        int literal = 0;
        foreach (var run in index.Runs(target, 0, SharedRunLimit))
        {
            ops.Add(new(literal, run.Start - literal, run.File, run.Offset, run.Length));
            literal = run.Start + run.Length;
        }
        if (literal < target.Length) ops.Add(new(literal, target.Length - literal, 0, 0, 0));
        return ops;
    }

    static void WritePatch(string path, byte[] target, List<Op> ops)
    {
        using var output = new BinaryWriter(new FileStream(path, FileMode.CreateNew));
        output.Write(Magic);
        foreach (var op in ops)
        {
            if (op.LiteralLength > 0) { output.Write(LiteralOp); output.Write7BitEncodedInt64(op.LiteralLength); output.Write(target, op.LiteralStart, op.LiteralLength); }
            if (op.CopyLength > 0) { output.Write(CopyOp); output.Write7BitEncodedInt(op.File); output.Write7BitEncodedInt64(op.Offset); output.Write7BitEncodedInt64(op.CopyLength); }
        }
        output.Write(EndOp);
    }

    // Literal runs of a patch: (start in the patch file, length), and into sources the game files
    // it copies from. Validates the whole stream.
    static List<(long Start, long Length)> Literals(string patch, IReadOnlyList<GameFile> game, long bytes, HashSet<int>? sources = null)
    {
        var literals = new List<(long, long)>();
        using var input = new BinaryReader(File.OpenRead(patch));
        if (!input.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Not a track pack patch: " + patch);
        long written = 0;
        while (true)
        {
            byte op = input.ReadByte();
            if (op == EndOp) break;
            if (op == LiteralOp)
            {
                long length = input.Read7BitEncodedInt64();
                if (length <= 0 || (written += length) > bytes || input.BaseStream.Position + length > input.BaseStream.Length) throw new InvalidDataException("Bad patch literal: " + patch);
                literals.Add((input.BaseStream.Position, length));
                input.BaseStream.Seek(length, SeekOrigin.Current);
            }
            else if (op == CopyOp)
            {
                int file = input.Read7BitEncodedInt(); long offset = input.Read7BitEncodedInt64(), length = input.Read7BitEncodedInt64();
                if (file < 0 || file >= game.Count || offset < 0 || length <= 0 || offset + length > game[file].Bytes || (written += length) > bytes) throw new InvalidDataException("Bad patch copy: " + patch);
                sources?.Add(file);
            }
            else throw new InvalidDataException("Bad patch operation: " + patch);
        }
        if (input.BaseStream.Position != input.BaseStream.Length || written != bytes) throw new InvalidDataException("Bad patch length: " + patch);
        return literals;
    }

    static void ApplyPatch(string patch, IReadOnlyList<GameFile> game, string[] gamePaths, string target, long bytes)
    {
        Literals(patch, game, bytes); // the whole stream is valid before anything is written
        var handles = new Dictionary<int, SafeFileHandle>();
        try
        {
            using var input = new BinaryReader(File.OpenRead(patch));
            using var output = new FileStream(target, FileMode.CreateNew);
            input.ReadBytes(Magic.Length);
            var buffer = new byte[1 << 20];
            while (true)
            {
                byte op = input.ReadByte();
                if (op == EndOp) break;
                if (op == LiteralOp)
                {
                    for (long left = input.Read7BitEncodedInt64(); left > 0;)
                    {
                        int chunk = (int)Math.Min(left, buffer.Length);
                        input.BaseStream.ReadExactly(buffer, 0, chunk); output.Write(buffer, 0, chunk); left -= chunk;
                    }
                }
                else
                {
                    int file = input.Read7BitEncodedInt(); long offset = input.Read7BitEncodedInt64(), left = input.Read7BitEncodedInt64();
                    if (!handles.TryGetValue(file, out var handle)) handles[file] = handle = File.OpenHandle(gamePaths[file]);
                    while (left > 0)
                    {
                        int read = RandomAccess.Read(handle, buffer.AsSpan(0, (int)Math.Min(left, buffer.Length)), offset);
                        if (read <= 0) throw new InvalidDataException("Game file shorter than expected: " + game[file].Path);
                        output.Write(buffer, 0, read); offset += read; left -= read;
                    }
                }
            }
        }
        finally { foreach (var handle in handles.Values) handle.Dispose(); }
    }

    // ---- The check: no file the pack ships, and no literal run of a patch, shares a run of
    // SharedRunLimit bytes or more with any game file the pack depends on.
    internal static object Check(string pack, string gameRoot)
    {
        var manifest = Load(pack);
        var data = new List<byte[]>();
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var game in manifest.Game)
        {
            var bytes = File.ReadAllBytes(Files.Inside(gameRoot, game.Path));
            if (Convert.ToHexString(SHA256.HashData(bytes)) != game.Sha256) throw new InvalidDataException("Game file differs from the pack's: " + game.Path);
            data.Add(bytes); hashes.Add(game.Sha256);
        }
        var index = new BlockIndex(data, Block, CommonBlock);
        long shipped = 0, longest = 0, shared = 0; int runs = 0; string? worst = null;
        var perFile = new Dictionary<string, long>(StringComparer.Ordinal);
        void Scan(string path, byte[] bytes)
        {
            shipped += bytes.Length;
            if (hashes.Contains(Convert.ToHexString(SHA256.HashData(bytes)))) throw new InvalidDataException("Track pack ships a game file: " + path);
            foreach (var run in index.Runs(bytes, 0, SharedRunLimit))
            {
                if (Content(bytes.AsSpan(run.Start, run.Length)) < SharedRunLimit) continue;
                runs++; shared += run.Length; perFile[path] = perFile.GetValueOrDefault(path) + run.Length;
                if (run.Length > longest) { longest = run.Length; worst = path; }
            }
        }
        foreach (var file in manifest.Files)
        {
            var sources = new HashSet<int>();
            if (file.From == "game") sources.Add(file.Game!.Value);
            else if (file.From == "pack") Scan(file.Path, File.ReadAllBytes(Files.Inside(pack, "files/" + file.Path)));
            else
            {
                var patch = Files.Inside(pack, "patches/" + file.Path + PatchSuffix);
                using var input = File.OpenRead(patch);
                foreach (var (start, length) in Literals(patch, manifest.Game, file.Bytes, sources))
                {
                    var bytes = new byte[length]; input.Position = start; input.ReadExactly(bytes);
                    Scan(file.Path, bytes);
                }
            }
            // A missing language file must cost only its own title (see Install).
            foreach (var g in sources)
                if (!MayUse(file.Path, manifest.Game[g].Path)) throw new InvalidDataException($"Track pack file {file.Path} is made from {manifest.Game[g].Path}, which a player's GRID 2 may lack.");
        }
        var result = new
        {
            ShippedBytes = shipped, Limit = SharedRunLimit, CommonBlock, CommonBlocksIgnored = index.CommonBlocks, SharedRuns = runs, SharedBytes = shared, LongestSharedRun = longest, LongestIn = worst,
            SharedByFile = perFile.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(20).ToDictionary(p => p.Key, p => p.Value),
        };
        Console.WriteLine($"Check: {shipped / 1048576.0:N1} MB of our bytes; runs of {SharedRunLimit}+ bytes shared with a game file: {runs} ({shared:N0} bytes" +
            (worst is null ? ")." : $", longest {longest} in {worst})."));
        if (runs > 0) throw new InvalidDataException($"Track pack carries game bytes: {runs} runs of {SharedRunLimit}+ bytes shared with game files, longest {longest} in {worst}.");
        return result;
    }

    // A shared run without padding (Block or more bytes of one value) at either end: as flat blocks
    // are not indexed, padding is boilerplate, not game content. Our track.jpk holds 18 zero bytes and
    // a 4-byte value that a language file holds too.
    static int Content(ReadOnlySpan<byte> run)
    {
        int lead = 1; while (lead < run.Length && run[lead] == run[0]) lead++;
        if (lead == run.Length) return 0;
        int trail = 1; while (run[^(trail + 1)] == run[^1]) trail++;
        return run.Length - (lead >= Block ? lead : 0) - (trail >= Block ? trail : 0);
    }

    // Aligned blocks of the game files, found again anywhere in other data by a rolling hash.
    // Each block keeps a chain of all its places, so repeated content still finds its longest
    // run. Blocks of one repeated byte, and blocks with more than `common` places, are not indexed.
    sealed class BlockIndex
    {
        const ulong Prime = 0x100000001B3UL;
        const int BloomBits = 27;
        readonly int block; readonly ulong top = 1;
        internal readonly int CommonBlocks;
        readonly Dictionary<ulong, int> head;
        readonly long[] at; readonly int[] next;
        readonly ulong[] bloom = new ulong[(1 << BloomBits) / 64];
        readonly IReadOnlyList<byte[]> data;

        internal readonly record struct Run(int Start, int Length, int File, long Offset);

        internal BlockIndex(IReadOnlyList<byte[]> data, int block, int common)
        {
            this.data = data; this.block = block;
            for (int i = 1; i < block; i++) top *= Prime;
            long blocks = data.Sum(d => (long)(d.Length / block));
            if (blocks > int.MaxValue / 4) throw new InvalidDataException("Too much game data to index.");
            at = new long[blocks]; next = new int[blocks]; head = new((int)Math.Min(blocks, 1 << 24));
            int count = 0;
            for (int f = 0; f < data.Count; f++)
                for (int o = 0; o + block <= data[f].Length; o += block)
                {
                    if (Flat(data[f], o)) continue;
                    ulong h = Hash(data[f], o);
                    at[count] = ((long)f << 40) | (uint)o;
                    next[count] = head.TryGetValue(h, out var previous) ? previous : -1;
                    head[h] = count++;
                    ulong m = Mix(h); bloom[m >> 6] |= 1UL << (int)(m & 63);
                }
            var boilerplate = new List<ulong>();
            foreach (var (h, newest) in head)
            {
                int places = 0;
                for (int c = newest; c >= 0 && places <= common; c = next[c]) places++;
                if (places > common) boilerplate.Add(h);
            }
            foreach (var h in boilerplate) head.Remove(h);
            CommonBlocks = boilerplate.Count;
        }
        static ulong Mix(ulong h) => (h * 0x9E3779B97F4A7C15UL) >> (64 - BloomBits);
        bool Flat(byte[] d, int o) { for (int i = 1; i < block; i++) if (d[o + i] != d[o]) return false; return true; }
        ulong Hash(byte[] d, int o) { ulong h = 0; for (int i = 0; i < block; i++) h = h * Prime + d[o + i]; return h; }
        ulong Roll(ulong h, byte leaving, byte entering) => (h - leaving * top) * Prime + entering;

        // The longest run through bytes[p..p+block) that a game file shares, not reaching before floor.
        Run Longest(byte[] bytes, int p, int floor, ulong h)
        {
            ulong m = Mix(h);
            if ((bloom[m >> 6] & (1UL << (int)(m & 63))) == 0 || !head.TryGetValue(h, out var c)) return default;
            Run best = default;
            for (; c >= 0; c = next[c])
            {
                int file = (int)(at[c] >> 40); long offset = at[c] & 0xFFFFFFFFFFL; var source = data[file];
                if (!bytes.AsSpan(p, block).SequenceEqual(source.AsSpan((int)offset, block))) continue;
                int start = p; long from = offset;
                while (start > floor && from > 0 && bytes[start - 1] == source[from - 1]) { start--; from--; }
                int end = p + block; long to = offset + block;
                while (end < bytes.Length && to < source.Length && bytes[end] == source[to]) { end++; to++; }
                if (end - start > best.Length) best = new(start, end - start, file, from);
            }
            return best;
        }

        // Non-overlapping runs of `minimum` bytes or more that bytes[floor..] shares with the game files.
        internal IEnumerable<Run> Runs(byte[] bytes, int floor, int minimum)
        {
            int n = bytes.Length, p = floor;
            if (n - p < block) yield break;
            ulong h = Hash(bytes, p);
            while (true)
            {
                var run = Longest(bytes, p, floor, h);
                if (run.Length >= minimum)
                {
                    yield return run;
                    floor = p = run.Start + run.Length;
                    if (p + block > n) yield break;
                    h = Hash(bytes, p);
                    continue;
                }
                if (p + block >= n) yield break;
                h = Roll(h, bytes[p], bytes[p + block]); p++;
            }
        }
    }
}
