using System.Numerics;

namespace GRID2VR.Tracks;

// Baked sky visibility for scenery that brings no ambient occlusion of its own (GoRacer). GRID 2's
// ambient is the sky colour times the vertex ambient factor (TrackVisuals.AmbientRamp), so with
// none every face takes the whole open sky: Ljubljana's shaded walls read blue-pale in game
// (visual-04, 2026-12-05) where a wall sees half the sky at most, less in a street canyon.
// Per vertex: the cosine-weighted share of the hemisphere above the face that reaches the sky
// within Reach metres. Opaque scenery blocks; alpha-tested foliage passes some light
// (SunShadow.Bvh). Rays start Near metres out: occlusion closer than that is small-scale detail
// (mouldings, window reveals), which the facade kit's cavity already shades, and which at the
// vertices of coarse faces darkened whole walls (first bake: plaster 0.16, glass 0.04 visibility).
// Light that misses the sky is not lost entirely: the factor becomes
// Floor + (1 - Floor) x visibility, a stand-in for bounce light, times any ambient the vertex
// already carries (the facade kit's cavity). Floor .45 puts a street-canyon wall (visibility
// about .22) near .57 and an open wall over flat ground (.5) near .73, about the levels AC
// tracks get from Custom Shaders Patch ambient occlusion (VertexAmbient: opacity .85,
// brightness 1.1); .3 left the canyon walls at .45.
internal static class SkyVisibility
{
    const int Rays = 16;
    const float Reach = 60, Near = .3f, Floor = .45f, Offset = .05f;

    internal static (List<Mesh> Meshes, object Report) Bake(IReadOnlyList<Mesh> meshes)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var bvh = new SunShadow.Bvh(meshes, m => TrackVisuals.IsOpaque(m.Material) ? 1 : TrackVisuals.IsAlphaTested(m.Material) ? 2 : 0);
        // Cosine-weighted directions in the face's frame (z = normal): stratified in cos^2 of the
        // polar angle, golden-angle azimuths; each vertex turns the set by its own hashed angle.
        var local = Enumerable.Range(0, Rays).Select(i =>
        {
            float u = (i + .5f) / Rays, r = MathF.Sqrt(u), phi = i * 2.3999632f;
            return (X: r * MathF.Cos(phi), Y: r * MathF.Sin(phi), Z: MathF.Sqrt(1 - u));
        }).ToArray();
        var result = new Mesh[meshes.Count]; var sums = new double[meshes.Count];
        Parallel.For(0, meshes.Count, i =>
        {
            var mesh = meshes[i]; var ambient = new float[mesh.Positions.Length];
            for (int v = 0; v < ambient.Length; v++)
            {
                var n = Vector3.Normalize(mesh.Normals[v]); var p = mesh.Positions[v];
                var t = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.Y) < .9f ? Vector3.UnitY : Vector3.UnitX)); var b = Vector3.Cross(n, t);
                float turn = Hash(p) * MathF.Tau, c = MathF.Cos(turn), s = MathF.Sin(turn);
                var origin = p + n * Offset; float seen = 0;
                foreach (var d in local)
                {
                    float x = d.X * c - d.Y * s, y = d.X * s + d.Y * c; var dir = Vector3.Normalize(t * x + b * y + n * d.Z);
                    seen += bvh.Transmission(origin + dir * Near, dir, Reach - Near);
                }
                float visibility = seen / Rays; sums[i] += visibility;
                ambient[v] = (Floor + (1 - Floor) * visibility) * (mesh.Ambient?[v] ?? 1);
            }
            result[i] = mesh with { Ambient = ambient };
        });
        // Mean visibility by material, in build order.
        var byMaterial = new Dictionary<string, (double Sum, long Vertices)>(StringComparer.Ordinal);
        for (int i = 0; i < meshes.Count; i++)
        {
            var (sum, count) = byMaterial.GetValueOrDefault(meshes[i].Material.Name);
            byMaterial[meshes[i].Material.Name] = (sum + sums[i], count + meshes[i].Positions.Length);
        }
        return (result.ToList(), new
        {
            Rays, Reach, Near, Floor, bvh.OpaqueTriangles, bvh.FoliageTriangles, Vertices = byMaterial.Values.Sum(m => m.Vertices), Seconds = Math.Round(watch.Elapsed.TotalSeconds, 1),
            MeanVisibility = byMaterial.ToDictionary(m => m.Key, m => Math.Round(m.Value.Sum / Math.Max(1, m.Value.Vertices), 3)),
        });
    }

    // Deterministic 0..1 from a position, at centimetre resolution.
    static float Hash(Vector3 p)
    {
        uint h = 2166136261;
        foreach (var f in new[] { p.X, p.Y, p.Z }) { h ^= (uint)(int)MathF.Round(f * 100); h *= 16777619; h ^= h >> 13; }
        return (h & 0xFFFFFF) / (float)0x1000000;
    }
}
