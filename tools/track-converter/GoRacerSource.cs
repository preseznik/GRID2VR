// GoRacer track reader (GoRacer is the author's own game). Waypoint and GLB conventions
// adapted from DiRT2VR's GoRacerPort Source.cs (artifacts/salto-colorado/tools/goracer-port),
// same author: GoRacer's runtime GLBs are world space, metres, Y up (an identity node), the
// EGO engines' frame; TrackData waypoints are Unreal centimetres, read as (x, z, y) / 100.
// Only GoRacer's own exports are read, never DiRT2VR build output (Codemasters files).
using System.Numerics;
using System.Text.Json;
using SharpGLTF.Schema2;
using SixLabors.ImageSharp.PixelFormats;

namespace GRID2VR.Tracks;

internal static class GoRacerSource
{
    // Gate spacing along the 1 m route samples, as AcSource keeps every 5 m of AC's line.
    const float GateSpacing = 5;
    // RoadLine_LUT (Tools/Blender/build_ljubljana_city_road.py): 4096 x 4 RGBA8, u = station / lap,
    // G = lateral / 20 + 0.5 (metres, positive left of the route).
    const float LineRange = 20;
    const int SmoothRadius = 4, EnergyStride = 10;
    // GoRacer braking zones end where the speed bottoms out; the AI's cap holds a little past it.
    const float HoldPast = 20;
    // Adjacent GoRacer zones closer than this become one (T4's lift then brake at 753-854 m).
    const float MergeGap = 10;
    // Terrain collision kept within this plan distance of GoRacer's driveable surface (road and
    // escape roads; barriers stand 0.4-3.5 m past the edges). The rest overflowed track.jpk's
    // per-leaf triangle lists (32 KiB) and no car can reach it.
    const float TerrainReach = 20;
    // Terrain within this height of the driveable surface over its whole triangle duplicates it.
    const float DuplicateGap = .3f;

    // GRID 2 surface_materials.xml codes ('*' drivable variant, '+' stock walls; AcSource.Surface).
    internal const string Barrier = "CON+";
    static readonly Dictionary<string, string> GroundSurfaces = new(StringComparer.Ordinal)
    {
        ["Road"] = AcSource.Road, ["Pavement"] = "CON*", ["Setts"] = "COB*", ["Grass"] = "GRS*", ["Woods"] = "GSL*", ["Stone"] = "CON*",
    };
    // Terrain outside every Environment ground surface: the hill and park edges.
    const string UnclassifiedTerrain = "GRS*";

    static string Track(TrackDefinition d) => d.AcTrack;
    static string Runtime(TrackDefinition d, string name) => $"Content/SourceArt/GLB/Tracks/{Track(d)}/Runtime/SM_{Track(d)}_{name}.glb";

    internal static AcSource Read(string root, TrackDefinition definition, Func<Vector3, Vector3, Vector3> placeOrigin, bool visuals = false)
    {
        var source = new AcSource();
        string Input(string relative)
        {
            string path = Files.Inside(root, relative); source.Inputs[path] = Files.Hash(path); return path;
        }

        // Centre line: route_0 stations at 1 m, road half-widths, closed loop from the start line.
        Vector3[] centre; float[] halves;
        using (var json = JsonDocument.Parse(File.ReadAllBytes(Input($"Content/TrackData/{Track(definition)}.track.json"))))
        {
            var track = json.RootElement;
            if (track.GetProperty("routeId").GetString() != definition.Layout || !track.GetProperty("closedLoop").GetBoolean() ||
                track.GetProperty("startFinishProgress").GetSingle() != 0)
                throw new InvalidDataException("Expected a closed route starting at its first waypoint.");
            centre = [.. track.GetProperty("waypoints").EnumerateArray().Select(p =>
                new Vector3(p.GetProperty("x").GetSingle() / 100, p.GetProperty("z").GetSingle() / 100, p.GetProperty("y").GetSingle() / 100))];
            halves = [.. track.GetProperty("roadHalfWidths").EnumerateArray().Select(w => w.GetSingle() / 100)];
        }
        int n = centre.Length;
        if (n is < 100 or > 100000 || halves.Length != n || centre.Any(p => !Kn5.Finite(p)) || halves.Any(h => !float.IsFinite(h) || h < 2))
            throw new InvalidDataException("Invalid GoRacer centre line.");
        var station = new float[n];
        for (int i = 1; i < n; i++) station[i] = station[i - 1] + Vector3.Distance(centre[i - 1], centre[i]);
        float length = station[^1] + Vector3.Distance(centre[^1], centre[0]);
        int Wrap(int i) => (i % n + n) % n;
        var leftC = Enumerable.Range(0, n).Select(i => LeftOf(centre[Wrap(i + 1)] - centre[Wrap(i - 1)])).ToArray();

        // Racing line from GoRacer's own minimum-curvature solve (RoadLine_LUT green channel).
        float[] lut;
        using (var image = SixLabors.ImageSharp.Image.Load<Rgba32>(Input($"Content/SourceArt/{Track(definition)}/Textures/T_{Track(definition)}_RoadLine_LUT.png")))
        {
            if (image.Width != 4096 || image.Height != 4) throw new InvalidDataException("Unexpected RoadLine_LUT size.");
            lut = new float[image.Width];
            for (int x = 0; x < image.Width; x++) lut[x] = (image[x, 0].G / 255f - .5f) * LineRange;
        }
        float Lateral(float s)
        {
            float u = s / length * lut.Length - .5f; int a = (int)MathF.Floor(u); float t = u - a;
            return lut[(a % lut.Length + lut.Length) % lut.Length] * (1 - t) + lut[((a + 1) % lut.Length + lut.Length) % lut.Length] * t;
        }
        // The LUT holds 8 bits per sample (8 cm steps over 0.7 m texels); a 9 m box filter takes the
        // steps out (GoRacer itself smoothed its solve over 5 m) and keeps the line's corner shape.
        var raw = station.Select(Lateral).ToArray();
        var lateral = Enumerable.Range(0, n).Select(i => Enumerable.Range(-SmoothRadius, 2 * SmoothRadius + 1).Average(k => raw[Wrap(i + k)])).ToArray();
        // Which way is GoRacer's "left" in this frame? The minimum-curvature line bends less than the
        // centre line; the mirrored offset bends more. Required, not assumed. Measured over 10 m.
        float Energy(Func<int, Vector3> at)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) { var d = at(Wrap(i - EnergyStride)) - 2 * at(i) + at(Wrap(i + EnergyStride)); sum += d.X * d.X + d.Z * d.Z; }
            return (float)sum;
        }
        float centreEnergy = Energy(i => centre[i]);
        float plus = Energy(i => centre[i] + leftC[i] * lateral[i]), minus = Energy(i => centre[i] - leftC[i] * lateral[i]);
        float sign = plus < minus ? 1 : -1;
        if (MathF.Min(plus, minus) > .8f * centreEnergy || MathF.Max(plus, minus) < centreEnergy)
            throw new InvalidDataException($"Racing line side is ambiguous (centre {centreEnergy:0.###}, +{plus:0.###}, -{minus:0.###}).");
        var line = Enumerable.Range(0, n).Select(i => centre[i] + leftC[i] * (sign * lateral[i])).ToArray();

        if (definition.AcTrack == "SpillwayNineSnow")
        {
            // GRID 2 projects AI gates horizontally. Keep the run-up straight, then
            // guide the car onto the offset exit. Only the rotating deck connects them.
            static float Ease(float u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
            for (int i = 2800; i <= 3090; i++)
            {
                float exit = Ease((i - 2931) / 55f) * (1 - Ease((i - 2960) / 130f));
                centre[i] -= leftC[i] * (16.5f * exit);
                float blend = Ease((i - 2800) / 60f) * (1 - Ease((i - 3000) / 90f));
                line[i] = Vector3.Lerp(line[i], centre[i], blend);
                halves[i] -= blend;
            }
        }

        var min = line.Aggregate(Vector3.Min); var max = line.Aggregate(Vector3.Max);
        source.Origin = placeOrigin(min, max);
        var gates = new List<Gate>(); float minEdge = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && station[i] - gates[^1].Distance < GateSpacing) continue;
            var tangent = Vector3.Normalize(line[Wrap(i + 1)] - line[Wrap(i - 1)]);
            if (!Kn5.Finite(tangent)) throw new InvalidDataException("Invalid racing line tangent.");
            // Road edges measured across the racing line, from GoRacer's own edges.
            var leftR = LeftOf(tangent);
            float left = Vector3.Dot(centre[i] + leftC[i] * halves[i] - line[i], leftR);
            float right = Vector3.Dot(line[i] - (centre[i] - leftC[i] * halves[i]), leftR);
            if (left < .5f || right < .5f) throw new InvalidDataException($"Racing line leaves the road at {station[i]:0} m.");
            minEdge = MathF.Min(minEdge, MathF.Min(left, right));
            gates.Add(new(line[i] - source.Origin, tangent, left, right, station[i]));
        }
        source.Gates = [.. gates];
        source.Length = length;

        // Collision: GoRacer's driveable surface, its terrain (classified by the visible ground
        // material over it) and its barrier walls (collisionThicknessMetres 2).
        void Add(Vector3 a, Vector3 b, Vector3 c, string surface)
        {
            source.Collision.Add(new(a - source.Origin, b - source.Origin, c - source.Origin, surface));
            source.Surfaces[surface] = source.Surfaces.GetValueOrDefault(surface) + 1;
        }
        var driveable = Triangles(Input(Runtime(definition, "Driveable"))).ToArray();
        foreach (var (a, b, c, _) in driveable) Add(a, b, c, AcSource.Road);
        source.CollisionMappings["Driveable"] = AcSource.Road;
        var reach = new PlanReach(driveable.SelectMany(t => new[] { t.A, t.B, t.C }), TerrainReach);
        var onDriveable = new GroundIndex(driveable.Select(t => (t.A, t.B, t.C, Key: "Driveable")), DuplicateGap);
        foreach (var (a, b, c, _) in Triangles(Input(Runtime(definition, "Barriers")))) Add(a, b, c, Barrier);
        source.CollisionMappings["Barriers"] = Barrier;
        var ground = new GroundIndex(Triangles(Input(Runtime(definition, "Environment")))
            .Select(t => (t.A, t.B, t.C, Key: GroundKey(t.Material))).Where(t => t.Key is not null).Select(t => (t.A, t.B, t.C, Key: t.Key!)));
        var classified = new Dictionary<string, int>(StringComparer.Ordinal);
        int beyondReach = 0, underDriveable = 0;
        foreach (var (a, b, c, _) in Triangles(Input(Runtime(definition, "Terrain"))))
        {
            // Barriers line the whole course: terrain the cars cannot reach is no collision.
            // Spillway's sparse, invisible catch tray must have no holes outside the circuit.
            if (!definition.IsSpillway && !reach.Near(a) && !reach.Near(b) && !reach.Near(c) && !reach.Near((a + b + c) / 3)) { beyondReach++; continue; }
            // GoRacer's terrain also runs under the road: a second road surface at the same height.
            if (new[] { a, b, c, (a + b + c) / 3 }.All(p => onDriveable.At(p) is not null)) { underDriveable++; continue; }
            string key = ground.At((a + b + c) / 3) ?? "unclassified";
            string surface = key == "unclassified" ? UnclassifiedTerrain : GroundSurfaces[key];
            classified[key] = classified.GetValueOrDefault(key) + 1;
            source.CollisionMappings["Terrain:" + key] = surface;
            Add(a, b, c, surface);
        }
        source.SourceBrakeZones = BrakeZones(Input($"Artifacts/{Track(definition)}/road/road-report.json"), definition.Layout);
        // Scenery (M2): the Environment GLB's materials as GRID 2 terrain and decals (GoRacerVisuals).
        var visualReport = !visuals ? null : definition.IsSpillway
            ? SpillwayVisuals.Read(source, Input, Track(definition), Runtime(definition, "Environment"))
            : GoRacerVisuals.Read(source, Input, Track(definition), length);
        source.Report = new
        {
            GoRacerTrack = Track(definition), Route = definition.Layout, Waypoints = n, LengthMetres = length, Gates = source.Gates.Length,
            RacingLine = new { Source = "RoadLine_LUT", LateralSign = sign, CurvatureEnergy = new { Centre = centreEnergy, Plus = plus, Minus = minus },
                LateralMin = lateral.Min() * sign, LateralMax = lateral.Max() * sign, NarrowestEdgeMetres = minEdge },
            TerrainGround = classified, TerrainBeyondReach = new { Metres = TerrainReach, Triangles = beyondReach },
            TerrainOnDriveable = new { GapMetres = DuplicateGap, Triangles = underDriveable }, BrakeZones = source.SourceBrakeZones,
            Visuals = visualReport,
        };
        if (source.Collision.Count == 0) throw new InvalidDataException("No source collision selected.");
        return source;
    }

    // GoRacer's road report zones (player point-mass speeds on the racing line) as AI brake lines.
    static BrakeZone[] BrakeZones(string path, string layout)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var zones = json.RootElement.GetProperty("zones").EnumerateArray()
            .Select(z => (Start: z.GetProperty("start").GetSingle(), End: z.GetProperty("end").GetSingle(), Exit: z.GetProperty("exitKph").GetSingle())).ToList();
        var merged = new List<(float Start, float End, float Exit)>();
        foreach (var z in zones.OrderBy(z => z.Start))
            if (merged.Count > 0 && z.Start - merged[^1].End < MergeGap) merged[^1] = (merged[^1].Start, z.End, MathF.Min(merged[^1].Exit, z.Exit));
            else merged.Add(z);
        return [.. merged.Select(z => new BrakeZone(layout, z.Start, z.End + HoldPast, z.Exit / 3.6f))];
    }

    static string? GroundKey(string material)
    {
        const string prefix = "M_";
        int at = material.LastIndexOf('_');
        if (!material.StartsWith(prefix, StringComparison.Ordinal) || at < 0) return null;
        var key = material[(at + 1)..];
        return GroundSurfaces.ContainsKey(key) ? key : null;
    }

    static Vector3 LeftOf(Vector3 tangent) => Vector3.Normalize(new Vector3(tangent.Z, 0, -tangent.X));

    // Triangles of a baked world-space GLB, with their glTF material name.
    internal static IEnumerable<(Vector3 A, Vector3 B, Vector3 C, string Material)> Triangles(string path)
    {
        Files.NoLinks(path);
        var model = ModelRoot.Load(path);
        foreach (var node in model.LogicalNodes.Where(n => n.Mesh is not null))
        {
            if (!node.WorldMatrix.IsIdentity) throw new InvalidDataException("Expected baked world-space GLB meshes: " + Path.GetFileName(path));
            foreach (var primitive in node.Mesh.Primitives)
            {
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                string material = primitive.Material?.Name ?? "";
                foreach (var (a, b, c) in primitive.GetTriangleIndices())
                {
                    if (!Kn5.Finite(positions[a]) || !Kn5.Finite(positions[b]) || !Kn5.Finite(positions[c])) throw new InvalidDataException("Nonfinite GLB position: " + Path.GetFileName(path));
                    yield return (positions[a], positions[b], positions[c], material);
                }
            }
        }
    }

    // Whether a point lies within a plan distance of any of a set of points.
    sealed class PlanReach
    {
        readonly float reach;
        readonly Dictionary<(int, int), List<Vector2>> cells = [];
        internal PlanReach(IEnumerable<Vector3> points, float reach)
        {
            this.reach = reach;
            // 0.5 m is plenty for a 20 m reach; it drops the GLB's repeated corners.
            foreach (var p in points.Select(p => new Vector2(MathF.Round(p.X * 2) / 2, MathF.Round(p.Z * 2) / 2)).Distinct())
            {
                var key = ((int)MathF.Floor(p.X / reach), (int)MathF.Floor(p.Y / reach));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
                list.Add(p);
            }
        }
        internal bool Near(Vector3 point)
        {
            var p = new Vector2(point.X, point.Z); int cx = (int)MathF.Floor(p.X / reach), cz = (int)MathF.Floor(p.Y / reach);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                    if (cells.TryGetValue((x, z), out var list) && list.Any(q => Vector2.DistanceSquared(p, q) <= reach * reach)) return true;
            return false;
        }
    }

    // Plan-view lookup of the visible ground surface over (or under) a point.
    sealed class GroundIndex
    {
        const float Cell = 8;
        readonly float reach;
        readonly Dictionary<(int, int), List<(Vector3 A, Vector3 B, Vector3 C, string Key)>> cells = [];
        internal GroundIndex(IEnumerable<(Vector3 A, Vector3 B, Vector3 C, string Key)> triangles, float reach = 1.5f)
        {
            this.reach = reach;
            foreach (var t in triangles)
            {
                var lo = Vector3.Min(t.A, Vector3.Min(t.B, t.C)); var hi = Vector3.Max(t.A, Vector3.Max(t.B, t.C));
                for (int x = (int)MathF.Floor(lo.X / Cell); x <= (int)MathF.Floor(hi.X / Cell); x++)
                    for (int z = (int)MathF.Floor(lo.Z / Cell); z <= (int)MathF.Floor(hi.Z / Cell); z++)
                    { if (!cells.TryGetValue((x, z), out var list)) cells[(x, z)] = list = []; list.Add(t); }
            }
        }
        internal string? At(Vector3 p)
        {
            if (!cells.TryGetValue(((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell)), out var list)) return null;
            string? best = null; float bestGap = reach;
            foreach (var t in list)
            {
                float d = (t.B.Z - t.C.Z) * (t.A.X - t.C.X) + (t.C.X - t.B.X) * (t.A.Z - t.C.Z);
                if (MathF.Abs(d) < 1e-9f) continue;
                float u = ((t.B.Z - t.C.Z) * (p.X - t.C.X) + (t.C.X - t.B.X) * (p.Z - t.C.Z)) / d;
                float v = ((t.C.Z - t.A.Z) * (p.X - t.C.X) + (t.A.X - t.C.X) * (p.Z - t.C.Z)) / d;
                if (u < -1e-4f || v < -1e-4f || 1 - u - v < -1e-4f) continue;
                float gap = MathF.Abs(u * t.A.Y + v * t.B.Y + (1 - u - v) * t.C.Y - p.Y);
                if (gap <= bestGap) { bestGap = gap; best = t.Key; }
            }
            return best;
        }
    }
}
