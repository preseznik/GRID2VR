using EgoEngineLibrary.Language;

namespace GRID2VR.Tracks;

// Race-intro title for a custom location. GRID 2's database has no row for a g2vr_
// location, so events fall back to its placeholder location/route, whose language entries
// are db_various ("VARIOUS") and db_skipfe ("{SKIPFE}") - the title iztok saw in the 0.2.23
// test build. Overlay copies of every installed language file (loaded only by custom-track
// sessions through -mod) give those two entries the track's names. The copy keeps the
// original's bytes: the two names are appended to the value block (LNGB) and their offsets
// (SIDA) repointed, so a track pack can patch the player's own file with only those bytes.
internal static class TrackTitle
{
    internal const string LocationKey = "db_various", RouteKey = "db_skipfe";

    internal static object Write(string gameRoot, string overlay, string location, string route, IDictionary<string, string> inputs)
    {
        string languages = Files.Inside(gameRoot, "language");
        var written = new List<object>();
        foreach (var source in Directory.EnumerateFiles(languages, "language_*.lng").Order(StringComparer.Ordinal))
        {
            Files.NoLinks(source); inputs[source] = Files.Hash(source);
            var original = File.ReadAllBytes(source);
            LngFile Read(byte[] bytes) { using var stream = new MemoryStream(bytes, false); return new LngFile(stream); }
            var file = Read(original);
            if (!file.ContainsKey(LocationKey) || !file.ContainsKey(RouteKey)) throw new InvalidDataException("Language file lacks the placeholder names: " + Path.GetFileName(source));
            var before = Entries(file);
            var bytes = Retitle(original, new() { [LocationKey] = location, [RouteKey] = route }, Path.GetFileName(source));
            var after = Entries(Read(bytes));
            if (after.Count != before.Count || after[LocationKey] != location || after[RouteKey] != route ||
                before.Any(e => e.Key is not (LocationKey or RouteKey) && after[e.Key] != e.Value))
                throw new InvalidDataException("Language overlay changed other entries: " + Path.GetFileName(source));
            string target = Path.Combine(overlay, "language", Path.GetFileName(source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
            if (Files.Hash(source) != inputs[source]) throw new InvalidDataException("Language file changed while converting.");
            written.Add(new { File = Path.GetFileName(source), Entries = after.Count, Previous = new { Location = before[LocationKey], Route = before[RouteKey] } });
        }
        if (written.Count == 0) throw new InvalidDataException("No installed language files.");
        return new { LocationKey, RouteKey, Location = location, Route = route, Files = written };
    }

    // Layout (big-endian int32): magic, file size; HSHS magic, size 12, buckets, seed,
    // multiplier; HSHT magic, size, (first entry, count) per bucket; SIDA magic, size, count,
    // (key offset, value offset) per entry; SIDB magic, size, keys; LNGB magic, size, values.
    // Values are found only through SIDA offsets, so old values may stay unreferenced.
    static byte[] Retitle(byte[] original, Dictionary<string, string> values, string name)
    {
        int Int(int at) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(at));
        InvalidDataException Bad(string why) => new($"Unexpected language file layout ({why}): {name}");
        if (Int(4) != original.Length) throw Bad("file size");
        int hshs = 8, hsht = hshs + 8 + Int(hshs + 4), sida = hsht + 8 + Int(hsht + 4);
        int count = Int(sida + 8), entries = sida + 12;
        if (Int(sida + 4) != count * 8) throw Bad("SIDA size");
        int sidb = entries + count * 8, keys = sidb + 8, lngb = keys + Int(sidb + 4), valueSize = Int(lngb + 4), valueData = lngb + 8;
        if (valueData + valueSize != original.Length) throw Bad("LNGB size");
        string Key(int offset) { int start = keys + offset, end = Array.IndexOf(original, (byte)0, start); return end < 0 || end >= lngb ? throw Bad("key") : System.Text.Encoding.UTF8.GetString(original, start, end - start); }
        var appended = new List<byte>(); var output = (byte[])original.Clone();
        var found = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int entry = entries + i * 8;
            if (!values.TryGetValue(Key(Int(entry)), out var value)) continue;
            if (!found.Add(Key(Int(entry)))) throw Bad("duplicate key");
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(entry + 4), valueSize + appended.Count);
            appended.AddRange(System.Text.Encoding.UTF8.GetBytes(value)); appended.Add(0);
        }
        if (found.Count != values.Count) throw Bad("missing key");
        output = [.. output, .. appended];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(4), output.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(lngb + 4), valueSize + appended.Count);
        return output;
    }

    static Dictionary<string, string> Entries(LngFile file)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var bucket in file.hsht.Table) foreach (var entry in bucket) entries[entry.Key] = entry.Value;
        return entries;
    }
}
