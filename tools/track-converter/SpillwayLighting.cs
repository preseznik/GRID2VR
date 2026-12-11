using System.Numerics;
using Corner = (System.Numerics.Vector3 P, System.Numerics.Vector3 N, System.Numerics.Vector2 UV);

namespace GRID2VR.Tracks;

// Bake light from the actual fixtures, including their orientation and occlusion.
// The existing terrain vertex shader path carries RGB irradiance and a separate sun mask.
internal static class SpillwayLighting
{
    internal const string Receiver = "g2vrCityReceiver";
    const float Reach = 16;
    readonly record struct Lamp(Vector3 Position, Vector3 Normal, Vector3 Colour, float Area);

    internal static void Subdivide(GoRacerVisuals.Surface surface, Corner a, Corner b, Corner c, int depth = 0)
    {
        float ab = Vector3.DistanceSquared(a.P, b.P), bc = Vector3.DistanceSquared(b.P, c.P), ca = Vector3.DistanceSquared(c.P, a.P);
        if (depth == 6 || Math.Max(ab, Math.Max(bc, ca)) <= 25)
        {
            surface.Add(a.P, a.N, a.UV, Vector4.Zero, 1);
            surface.Add(b.P, b.N, b.UV, Vector4.Zero, 1);
            surface.Add(c.P, c.N, c.UV, Vector4.Zero, 1);
            return;
        }
        if (bc > ab && bc >= ca) (a, b, c) = (b, c, a);
        else if (ca > ab) (a, b, c) = (c, a, b);
        Corner mid = ((a.P + b.P) * .5f, Vector3.Normalize(a.N + b.N), (a.UV + b.UV) * .5f);
        Subdivide(surface, a, mid, c, depth + 1);
        Subdivide(surface, mid, b, c, depth + 1);
    }

    // Keep one representative face per two-metre cell and hue. A finely tessellated
    // bulb or a long run of LEDs shouldn't outshine a whole block of street lamps.
    static IEnumerable<Lamp> Fixtures(IEnumerable<Mesh> meshes)
    {
        var lamps = new Dictionary<(int, int, int, string), Lamp>();
        foreach (var mesh in meshes.Where(m => m.Material.Properties.ContainsKey(TrackVisuals.Lightbox)))
        {
            var colour = mesh.Material.Name switch
            {
                "spillway_tube" => new Vector3(1, .84f, .55f),
                "spillway_cyan" => new Vector3(.06f, .72f, 1),
                "spillway_rose" => new Vector3(1, .06f, .32f),
                "spillway_amber" => new Vector3(1, .4f, .055f),
                _ => Vector3.Zero
            };
            if (colour == Vector3.Zero) continue;
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                var j = mesh.Indices[i];
                var a = mesh.Positions[j]; var b = mesh.Positions[mesh.Indices[i + 1]]; var c = mesh.Positions[mesh.Indices[i + 2]];
                var n = mesh.Normals[j];
                float area = .5f * Vector3.Cross(b - a, c - a).Length();
                if (n.Y > .4f || area < .025f) continue;
                var p = (a + b + c) / 3 + n * .09f;
                var key = ((int)MathF.Floor(p.X / 2), (int)MathF.Floor(p.Y / 2), (int)MathF.Floor(p.Z / 2), mesh.Material.Name);
                // Prefer the downward diffuser of a horizontal fitting.
                float score = area * (1 - n.Y);
                if (!lamps.TryGetValue(key, out var old) || score > old.Area)
                    lamps[key] = new(p, n, colour, score);
            }
        }
        return lamps.Values;
    }

    internal static object Bake(List<Mesh> meshes, float elevation)
    {
        static int Cell(float p) => (int)MathF.Floor(p / Reach);
        var lamps = Fixtures(meshes).ToLookup(l => (Cell(l.Position.X), Cell(l.Position.Y), Cell(l.Position.Z)));
        var bvh = new SunShadow.Bvh(meshes, m => TrackVisuals.IsOpaque(m.Material) ? 1 : 0);
        float gain = elevation < 0 ? 1.35f : elevation <= 12 ? .81f : .54f;
        long lit = 0, blocked = 0, receivers = 0;
        var output = new Mesh[meshes.Count];
        Parallel.For(0, meshes.Count, i =>
        {
            var mesh = meshes[i];
            output[i] = mesh;
            if (!mesh.Material.Properties.ContainsKey(Receiver)) return;
            // A little light behind the glass keeps occupied towers distinct from
            // unlit concrete. Banners and road signs receive only incident lighting.
            var interior = elevation >= 0 ? Vector3.Zero : mesh.Material.Name switch
            {
                "spillway_facades" or "spillway_glass" => new Vector3(.19f, .21f, .26f),
                "spillway_tenement" or "spillway_gallery" => new Vector3(.24f, .18f, .13f),
                "spillway_stalls" => new Vector3(.21f, .13f, .08f),
                _ => Vector3.Zero
            };
            var colours = new Vector4[mesh.Positions.Length];
            long count = 0, shadow = 0;
            for (int v = 0; v < colours.Length; v++)
            {
                var n = mesh.Normals[v]; var p = mesh.Positions[v] + n * .06f;
                var rgb = Vector3.Zero;
                int x = Cell(p.X), y = Cell(p.Y), z = Cell(p.Z);
                for (int u = x - 1; u <= x + 1; u++)
                for (int w = y - 1; w <= y + 1; w++)
                for (int t = z - 1; t <= z + 1; t++)
                foreach (var lamp in lamps[(u, w, t)])
                {
                    var d = lamp.Position - p;
                    float r2 = d.LengthSquared();
                    if (r2 is < .01f or >= Reach * Reach) continue;
                    float r = MathF.Sqrt(r2);
                    var dir = d / r;
                    float facing = Vector3.Dot(n, dir), cone = -Vector3.Dot(lamp.Normal, dir);
                    if (facing <= 0 || cone <= 0) continue;
                    float falloff = 1 - r2 / (Reach * Reach);
                    float power = Math.Min(1, lamp.Area * 5) * facing * cone * falloff * falloff / (1 + r2 / 52);
                    if (power < .008f) continue;
                    if (bvh.Transmission(p, dir, r - .04f) == 0) { shadow++; continue; }
                    rgb += lamp.Colour * power;
                }
                if (rgb != Vector3.Zero) count++;
                float sky = MathF.Pow(mesh.Ambient?[v] ?? 1, 1.45f) * (elevation < 0 ? .65f : .94f);
                var ambient = TrackVisuals.VertexLight(sky, elevation < 0 ? 0 : mesh.Sun?[v] ?? 1);
                rgb = rgb * gain + interior;
                colours[v] = Vector4.Min(Vector4.One, ambient + TrackVisuals.ShaderColor(rgb.X, rgb.Y, rgb.Z, 0));
            }
            output[i] = mesh with { Colors = colours };
            Interlocked.Add(ref lit, count);
            Interlocked.Add(ref blocked, shadow);
            Interlocked.Add(ref receivers, colours.Length);
        });
        for (int i = 0; i < meshes.Count; i++) meshes[i] = output[i];
        int fixtures = lamps.Sum(group => group.Count());
        Console.WriteLine($"Local lighting: {fixtures} fixtures, {lit}/{receivers} vertices lit, {blocked} blocked rays.");
        return new { Elevation = elevation, Fixtures = fixtures, Reach, Gain = gain, LitVertices = lit, ReceivingVertices = receivers, BlockedRays = blocked };
    }
}
