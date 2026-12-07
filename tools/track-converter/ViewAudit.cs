// Diagnostic: what a car on the course sees of the converted scenery, by ray casting from the
// driving line. GRID 2 draws the nearest front face (back faces are culled), so for each ray:
//   see-through: the nearest surface faces away (no front-facing twin): the view passes through it;
//   fight: another front face parallel to the visible one lies within a few depth steps behind it
//     (24-bit depth, near plane NearMetres): the two can swap from frame to frame (flicker);
//   dropped: the nearest front face after DropHiddenLayers is farther than before it, so the drop
//     took out a surface that was visible.
// Each clip scene is also audited with front layers (TrackVisuals.FrontLayer) drawn with their depth
// offset: a visible front-layer face then wins against a parallel face behind it that is not one.
// Opaque surfaces only: cutouts and blended decals are left out (the view passes through them).
using System.Collections.Concurrent;
using System.Numerics;
using SixLabors.ImageSharp;

namespace GRID2VR.Tracks;

internal static class ViewAudit
{
    const float CameraHeight = 1.1f, Spacing = 20, MaxDistance = 600, NearMetres = .02f;
    const int Columns = 120, Rows = 80;
    static readonly float[] Yaws = [0, 45, 90, 135, 180, 225, 270, 315], Pitches = [0, 25];
    const float Fov = 90, VerticalFov = 60;

    internal static void RunGoRacer(string root, string track, string output)
    {
        var definition = TrackDefinitions.ForGoRacer(track);
        var source = GoRacerSource.Read(root, definition, (_, _) => Vector3.Zero, visuals: true);
        var visuals = source.Visuals.Select(m => MultilayerMaterial.Read(m.Material) is { } layer ? layer.Apply(m, source.Origin) : m).ToList();
        var stock = visuals.Where(m => m.Material.StockGroup is not null).GroupBy(m => m.Material.StockGroup!).ToDictionary(g => g.Key, g => g.Sum(m => m.Indices.Length / 3));
        Console.WriteLine("stock groups: " + string.Join(", ", stock.Select(s => $"{s.Key}:{s.Value}")));
        var (coincident, _) = TrackVisuals.DropCoincident(visuals);
        var (hidden, hiddenReport) = TrackVisuals.DropHiddenLayers(coincident);
        var scenes = new List<(string Name, List<Mesh> Meshes, HashSet<int>? Layers)> { ("before-hidden-drop", coincident, null), ("after-hidden-drop", hidden, null) };
        var clipReports = new Dictionary<string, object>();
        // G2VR_CLIP_GAPS="0.3,0.05": also the exact cut (HiddenLayerClip) at each gap.
        foreach (var text in (Environment.GetEnvironmentVariable("G2VR_CLIP_GAPS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            float clipGap = float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (clipped, clipReport) = HiddenLayerClip.Clip(coincident, clipGap, GoRacerArt.Yields);
            Console.WriteLine($"clip {clipGap} m: {clipped.Sum(m => m.Indices.Length / 3):N0} triangles (from {coincident.Sum(m => m.Indices.Length / 3):N0}) in {watch.Elapsed.TotalSeconds:0} s");
            scenes.Add(($"clip-{text}", clipped, null)); clipReports[$"clip-{text}"] = clipReport;
            var layers = FrontLayers(clipped);
            Console.WriteLine($"clip {clipGap} m: {layers.Count:N0} front-layer triangles");
            scenes.Add(($"clip-{text}-front-layers", clipped, layers));
        }
        var report = Audit(source.Gates, [.. scenes]);
        // G2VR_AUDIT_VIEWS="ox,oy,oz,tx,ty,tz;...": also render each view of each scene (GLB coordinates).
        if (Environment.GetEnvironmentVariable("G2VR_AUDIT_VIEWS") is { Length: > 0 } views)
        {
            var sign = Winding(coincident).Sign; int v = 0;
            foreach (var view in views.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = view.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                v++;
                foreach (var (name, meshes, layers) in scenes)
                    Render(meshes, new SunShadow.Bvh(meshes, m => Drawn(m) ? 1 : 0), sign, new(f[0], f[1], f[2]), new(f[3], f[4], f[5]), layers, Path.ChangeExtension(output, null) + $"-view{v:00}-{name}.png");
            }
        }
        File.WriteAllText(output, System.Text.Json.JsonSerializer.Serialize(new { Track = track, HiddenLayers = hiddenReport, Clip = clipReports, Audit = report }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("View audit: " + output);
    }

    // Front-layer triangles of a scene, by the audit Bvh's build order (drawn meshes in order).
    static HashSet<int> FrontLayers(List<Mesh> meshes)
    {
        var surfaces = new SunShadow.Bvh(meshes, m => TrackVisuals.IsOpaque(m.Material) ? 1 : 0);
        var starts = new int[meshes.Count]; int next = 0;
        for (int m = 0; m < meshes.Count; m++) { starts[m] = next; if (Drawn(meshes[m])) next += meshes[m].Indices.Length / 3; }
        var layers = new ConcurrentBag<int>();
        Parallel.For(0, meshes.Count, () => new List<(int Mesh, int Triangle, float T, Vector3 Normal)>(), (m, _, hits) =>
        {
            var mesh = meshes[m];
            if (!Drawn(mesh) || mesh.Material.StockGroup is not null || !TrackVisuals.IsOpaque(mesh.Material) || !GoRacerArt.FrontLayer(mesh.Material)) return hits;
            for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
                if (TrackVisuals.FrontLayer(surfaces, mesh.Positions[mesh.Indices[i]], mesh.Positions[mesh.Indices[i + 1]], mesh.Positions[mesh.Indices[i + 2]], hits)) layers.Add(starts[m] + i / 3);
            return hits;
        }, _ => { });
        return [.. layers];
    }

    // The offset front layer wins against a parallel face behind it that is not a front layer.
    static bool Offset(HashSet<int>? layers, int visible, int behind) => layers is not null && layers.Contains(visible) && !layers.Contains(behind);

    static bool Drawn(Mesh m) => !m.Material.Name.Contains("Water", StringComparison.OrdinalIgnoreCase) &&
        (m.Material.StockGroup is not null || TrackVisuals.IsOpaque(m.Material));

    // Which winding faces front: the one most triangles' vertex normals agree with.
    static (float Sign, Dictionary<string, int> Inverted) Winding(IReadOnlyList<Mesh> meshes)
    {
        double agree = 0, disagree = 0; var inverted = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in meshes.Where(Drawn))
            for (int i = 0; i + 2 < m.Indices.Length; i += 3)
            {
                int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
                var n = Vector3.Cross(m.Positions[b] - m.Positions[a], m.Positions[c] - m.Positions[a]);
                float d = Vector3.Dot(n, m.Normals[a] + m.Normals[b] + m.Normals[c]);
                if (d >= 0) agree += n.Length(); else { disagree += n.Length(); inverted[m.Material.Name] = inverted.GetValueOrDefault(m.Material.Name) + 1; }
            }
        float sign = agree >= disagree ? 1 : -1;
        if (sign < 0) inverted = meshes.Where(Drawn).GroupBy(m => m.Material.Name).ToDictionary(g => g.Key, g => g.Sum(m => m.Indices.Length / 3) - inverted.GetValueOrDefault(g.Key));
        return (sign, inverted);
    }

    sealed class Tally
    {
        internal long Rays, Sky, SeeThrough, Fights, Dropped;
        internal readonly ConcurrentDictionary<string, long> SeeThroughBy = new(), FightsBy = new(), DroppedBy = new();
        internal readonly ConcurrentDictionary<(int, int, int), long> SeeThroughAt = new(), FightsAt = new(), DroppedAt = new();
        internal readonly ConcurrentDictionary<(string, int, int, int), long> SeeThroughWhere = new(), DroppedWhere = new();
        internal readonly ConcurrentDictionary<(int, int), long> FightsByDistanceGap = new();
    }

    static object Audit(Gate[] gates, (string Name, List<Mesh> Meshes, HashSet<int>? Layers)[] scenes)
    {
        var (sign, inverted) = Winding(scenes[0].Meshes);
        Console.WriteLine($"front winding sign {sign}; triangles whose winding disagrees with their normals: {inverted.Values.Sum():N0}");
        var cameras = new List<(Vector3 Origin, Vector3 Tangent)>(); float next = 0;
        foreach (var g in gates) if (g.Distance >= next) { cameras.Add((g.Position + Vector3.UnitY * CameraHeight, Vector3.Normalize(g.Tangent with { Y = 0 }))); next = g.Distance + Spacing; }
        var views = cameras.SelectMany(c => Yaws.SelectMany(y => Pitches.Select(p => (c.Origin, Forward: Rotate(c.Tangent, y, p))))).ToArray();
        var bvhs = scenes.Select(s => new SunShadow.Bvh(s.Meshes, m => Drawn(m) ? 1 : 0)).ToArray();
        var tallies = scenes.Select(_ => new Tally()).ToArray();
        static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / 2), (int)MathF.Floor(p.Y / 2), (int)MathF.Floor(p.Z / 2));
        static float Step(float t) => t * t / (NearMetres * 16777216f);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, views.Length, () => new List<(int Mesh, int Triangle, float T, Vector3 Normal, bool Front)>(), (vi, _, hits) =>
        {
            var (origin, forward) = views[vi];
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)); var up = Vector3.Cross(right, forward);
            float tx = MathF.Tan(Fov * MathF.PI / 360), ty = MathF.Tan(VerticalFov * MathF.PI / 360);
            for (int row = 0; row < Rows; row++)
                for (int column = 0; column < Columns; column++)
                {
                    var dir = Vector3.Normalize(forward + right * ((column + .5f) / Columns * 2 - 1) * tx + up * (1 - (row + .5f) / Rows * 2) * ty);
                    float firstFront = float.NaN; string firstMaterial = "";
                    for (int s = 0; s < scenes.Length; s++)
                    {
                        var meshes = scenes[s].Meshes; var tally = tallies[s];
                        bvhs[s].FrontHits(origin, dir, MaxDistance, .5f, sign, hits);
                        Interlocked.Increment(ref tally.Rays);
                        int front = hits.FindIndex(h => h.Front);
                        if (front < 0) Interlocked.Increment(ref tally.Sky);
                        // The nearest surface faces away and has no front-facing twin (two-sided copies).
                        if (hits.Count > 0 && !hits[0].Front && (front < 0 || hits[front].T - hits[0].T > .002f))
                        {
                            Interlocked.Increment(ref tally.SeeThrough);
                            tally.SeeThroughBy.AddOrUpdate(meshes[hits[0].Mesh].Material.Name, 1, (_, v) => v + 1);
                            tally.SeeThroughAt.AddOrUpdate(Cell(origin + dir * hits[0].T), 1, (_, v) => v + 1);
                            var (cx, cy, cz) = Cell(origin + dir * hits[0].T); tally.SeeThroughWhere.AddOrUpdate((meshes[hits[0].Mesh].Material.Name, cx, cy, cz), 1, (_, v) => v + 1);
                        }
                        if (front < 0) { if (s == 0) firstFront = float.PositiveInfinity; else if (float.IsFinite(firstFront)) Dropped(tally, firstMaterial, origin + dir * firstFront); continue; }
                        var visible = hits[front];
                        if (s == 0) { firstFront = visible.T; firstMaterial = meshes[visible.Mesh].Material.Name; }
                        else if (visible.T > firstFront + .02f) Dropped(tally, firstMaterial, origin + dir * firstFront);
                        float window = 2 * Step(visible.T);
                        for (int k = front + 1; k < hits.Count && hits[k].T - visible.T <= window; k++)
                            if (hits[k].Front && hits[k].Triangle != visible.Triangle && Vector3.Dot(hits[k].Normal, visible.Normal) > .9f && hits[k].T - visible.T > 1e-5f)
                            {
                                if (Offset(scenes[s].Layers, visible.Triangle, hits[k].Triangle)) break;
                                Interlocked.Increment(ref tally.Fights);
                                tally.FightsBy.AddOrUpdate($"{meshes[visible.Mesh].Material.Name} ~ {meshes[hits[k].Mesh].Material.Name}", 1, (_, v) => v + 1);
                                tally.FightsAt.AddOrUpdate(Cell(origin + dir * visible.T), 1, (_, v) => v + 1);
                                float sep = hits[k].T - visible.T;
                                tally.FightsByDistanceGap.AddOrUpdate((visible.T < 25 ? 0 : visible.T < 50 ? 1 : visible.T < 100 ? 2 : visible.T < 200 ? 3 : 4, sep < .003f ? 0 : sep < .015f ? 1 : sep < .03f ? 2 : sep < .05f ? 3 : sep < .1f ? 4 : 5), 1, (_, v) => v + 1);
                                break;
                            }
                    }
                }
            return hits;
        }, _ => { });
        void Dropped(Tally tally, string material, Vector3 at)
        {
            Interlocked.Increment(ref tally.Dropped);
            tally.DroppedAt.AddOrUpdate(Cell(at), 1, (_, v) => v + 1);
            tally.DroppedBy.AddOrUpdate(material, 1, (_, v) => v + 1);
            var (cx, cy, cz) = Cell(at); tally.DroppedWhere.AddOrUpdate((material, cx, cy, cz), 1, (_, v) => v + 1);
        }
        Console.WriteLine($"{views.Length} views x {Columns * Rows} rays x {scenes.Length} scenes in {watch.Elapsed.TotalSeconds:0} s");
        static object Top(ConcurrentDictionary<string, long> d) => d.OrderByDescending(p => p.Value).Take(40).ToDictionary(p => p.Key, p => p.Value);
        static object Where(ConcurrentDictionary<(string, int, int, int), long> d) => d.GroupBy(p => p.Key.Item1).OrderByDescending(g => g.Sum(p => p.Value)).Take(12)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Value).Take(25).Select(p => new[] { p.Key.Item2 * 2 + 1, p.Key.Item3 * 2 + 1, p.Key.Item4 * 2 + 1, (int)p.Value }).ToArray());
        static object Cells(ConcurrentDictionary<(int, int, int), long> d) => d.OrderByDescending(p => p.Value).Take(60).Select(p => new { X = p.Key.Item1 * 2 + 1, Y = p.Key.Item2 * 2 + 1, Z = p.Key.Item3 * 2 + 1, Rays = p.Value }).ToArray();
        for (int s = 0; s < scenes.Length; s++)
        {
            var t = tallies[s];
            Console.WriteLine($"{scenes[s].Name}: {t.Rays:N0} rays, sky {t.Sky:N0}, see-through {t.SeeThrough:N0}, fights {t.Fights:N0}" + (s > 0 ? $", dropped visible {t.Dropped:N0}" : ""));
            foreach (var p in t.SeeThroughBy.OrderByDescending(p => p.Value).Take(8)) Console.WriteLine($"  see-through {p.Key}: {p.Value:N0}");
            foreach (var p in t.FightsBy.OrderByDescending(p => p.Value).Take(8)) Console.WriteLine($"  fight {p.Key}: {p.Value:N0}");
            foreach (var p in t.DroppedBy.OrderByDescending(p => p.Value).Take(8)) Console.WriteLine($"  dropped visible {p.Key}: {p.Value:N0}");
        }
        return new
        {
            Cameras = cameras.Count, SpacingMetres = Spacing, CameraHeight, Views = views.Length, RaysPerView = Columns * Rows, NearMetres, FightWindow = "2 depth steps of 24-bit depth",
            FrontWindingSign = sign, WindingDisagreesWithNormals = inverted.OrderByDescending(p => p.Value).ToDictionary(p => p.Key, p => p.Value),
            Scenes = scenes.Select((s, i) => new
            {
                s.Name, tallies[i].Rays, tallies[i].Sky, tallies[i].SeeThrough, tallies[i].Fights, DroppedVisible = tallies[i].Dropped,
                SeeThroughBy = Top(tallies[i].SeeThroughBy), FightsBy = Top(tallies[i].FightsBy), DroppedBy = Top(tallies[i].DroppedBy),
                SeeThroughAt = Cells(tallies[i].SeeThroughAt), FightsAt = Cells(tallies[i].FightsAt), DroppedAt = Cells(tallies[i].DroppedAt),
                SeeThroughWhere = Where(tallies[i].SeeThroughWhere), DroppedWhere = Where(tallies[i].DroppedWhere),
                FightsByDistanceGap = tallies[i].FightsByDistanceGap.OrderBy(p => p.Key).ToDictionary(p => $"{new[] { "<25m", "25-50m", "50-100m", "100-200m", ">200m" }[p.Key.Item1]} {new[] { "<3mm", "3-15mm", "15-30mm", "3-5cm", "5-10cm", ">10cm" }[p.Key.Item2]}", p => p.Value),
            }).ToArray(),
        };
    }

    // What GRID 2 would draw, without textures: the nearest front face in a colour per material, lit by
    // its facing; see-through pixels (the nearest surface faces away) magenta over what lies behind;
    // fights (a parallel front face within two depth steps) striped yellow.
    static void Render(List<Mesh> meshes, SunShadow.Bvh bvh, float sign, Vector3 origin, Vector3 target, HashSet<int>? layers, string path)
    {
        const int Width = 960, Height = 640; const float Hfov = 75;
        var forward = Vector3.Normalize(target - origin); var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)); var up = Vector3.Cross(right, forward);
        float tx = MathF.Tan(Hfov * MathF.PI / 360), ty = tx * Height / Width;
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(Width, Height);
        var rows = new SixLabors.ImageSharp.PixelFormats.Rgba32[Height][];
        Parallel.For(0, Height, () => new List<(int Mesh, int Triangle, float T, Vector3 Normal, bool Front)>(), (y, _, hits) =>
        {
            var row = rows[y] = new SixLabors.ImageSharp.PixelFormats.Rgba32[Width];
            for (int x = 0; x < Width; x++)
            {
                var dir = Vector3.Normalize(forward + right * ((x + .5f) / Width * 2 - 1) * tx + up * (1 - (y + .5f) / Height * 2) * ty);
                bvh.FrontHits(origin, dir, MaxDistance, .5f, sign, hits);
                int front = hits.FindIndex(h => h.Front);
                Vector3 colour;
                if (front < 0) colour = new(.62f, .74f, .9f);
                else
                {
                    var h = hits[front]; uint hash = 2166136261; foreach (char c in meshes[h.Mesh].Material.Name) { hash ^= c; hash *= 16777619; }
                    var b = new Vector3((hash & 255) / 255f, .35f + (hash >> 8 & 255) / 255f * .65f, (hash >> 16 & 255) / 255f * .7f) * .6f + new Vector3(.25f);
                    colour = b * (.35f + .65f * MathF.Abs(Vector3.Dot(h.Normal, dir))) * MathF.Max(.35f, 1 - h.T / 900);
                    float window = 2 * h.T * h.T / (NearMetres * 16777216f);
                    for (int k = front + 1; k < hits.Count && hits[k].T - h.T <= window; k++)
                        if (hits[k].Front && hits[k].Triangle != h.Triangle && Vector3.Dot(hits[k].Normal, h.Normal) > .9f && hits[k].T - h.T > 1e-5f)
                        { if (!Offset(layers, h.Triangle, hits[k].Triangle) && ((x + y) / 4 & 1) == 0) colour = new(1, .9f, .1f); break; }
                }
                if (hits.Count > 0 && !hits[0].Front && (front < 0 || hits[front].T - hits[0].T > .002f)) colour = ((x / 3 + y / 3) & 1) == 0 ? new(1, 0, 1) : Vector3.Zero;
                row[x] = new((byte)(Math.Clamp(colour.X, 0, 1) * 255), (byte)(Math.Clamp(colour.Y, 0, 1) * 255), (byte)(Math.Clamp(colour.Z, 0, 1) * 255), 255);
            }
            return hits;
        }, _ => { });
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) image[x, y] = rows[y][x];
        // G2VR_AUDIT_PROBE="x,y;...": the hits along those pixels' rays (material, mesh, distance, facing, normal).
        foreach (var probe in (Environment.GetEnvironmentVariable("G2VR_AUDIT_PROBE") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var xy = probe.Split(',').Select(int.Parse).ToArray(); var hits = new List<(int Mesh, int Triangle, float T, Vector3 Normal, bool Front)>();
            var dir = Vector3.Normalize(forward + right * ((xy[0] + .5f) / Width * 2 - 1) * tx + up * (1 - (xy[1] + .5f) / Height * 2) * ty);
            bvh.FrontHits(origin, dir, MaxDistance, 2f, sign, hits);
            Console.WriteLine($"probe {Path.GetFileName(path)} ({xy[0]},{xy[1]}):");
            foreach (var h in hits.Take(12))
            {
                var (pa, pb, pc) = bvh.Corners(h.Triangle);
                Console.WriteLine($"  t {h.T:0.0000} {(h.Front ? "front" : "back ")} {meshes[h.Mesh].Material.Name} [{meshes[h.Mesh].Name}] tri {h.Triangle} n ({h.Normal.X:0.000},{h.Normal.Y:0.000},{h.Normal.Z:0.000}) corners {pa} {pb} {pc}");
            }
        }
        image.SaveAsPng(path);
        Console.WriteLine("Rendered " + path);
    }

    static Vector3 Rotate(Vector3 forward, float yaw, float pitch)
    {
        var turned = Vector3.Transform(forward, Matrix4x4.CreateRotationY(yaw * MathF.PI / 180));
        var right = Vector3.Normalize(Vector3.Cross(turned, Vector3.UnitY));
        return Vector3.Normalize(Vector3.Transform(turned, Matrix4x4.CreateFromAxisAngle(right, pitch * MathF.PI / 180)));
    }
}
