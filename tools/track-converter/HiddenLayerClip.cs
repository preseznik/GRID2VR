// Hidden back layers, cut away exactly (GoRacer tracks). TrackVisuals.DropHiddenLayers drops an opaque
// triangle when its centroid and three midpoints are covered. GoRacer's facade kit lies 2-13 mm in
// front of large block-wall triangles that it covers only in part, and its barrier tops are covered
// only here and there, so that test kept walls that flickered behind the kit under 24-bit depth and
// dropped barrier tops that were in view (iztok's VR lap and the view audit, 2026-12-05).
// Here the part of each opaque triangle that a same-facing opaque surface up to `gap` in front of it
// covers (projected along its normal) is cut away and the rest kept, re-triangulated with its vertex
// data interpolated. Each pair is decided once, from the separation over their overlap measured from
// the lower build index, so exactly one of the two can be cut: within CoincidentGap the higher build
// index. Surfaces that `yield` (GoRacer's block massing, a stand-in for the facade kit, which lies
// 1-13 mm in front of or behind it) are cut wherever another surface lies within the gap either way.
using System.Collections.Concurrent;
using System.Numerics;

namespace GRID2VR.Tracks;

internal static class HiddenLayerClip
{
    const float CoincidentGap = .002f, Facing = .95f;
    // GoRacer's gap: the facade kit lies within 2-13 mm of its walls. At 3 cm the view audit already found
    // see-through slivers where layers 2-3 cm apart are seen at an angle (quoins, window reveals);
    // at 2 cm, flicker within 50 m of the driving line fell from 69,700 rays to 910 of 22.3 million.
    internal const float GoRacerGap = .02f;
    // Pieces thinner than MinWidth (the slivers left along an edge two covers share) or smaller than
    // MinArea go. Covers are not grown: a coplanar neighbour that only shares an edge cuts nothing.
    const double MinArea = 1e-8, MinWidth = 1e-4, Epsilon = 1e-7;

    readonly record struct P(double X, double Y);

    internal static (List<Mesh> Meshes, object Report) Clip(List<Mesh> meshes, float gap, Func<Mesh, bool>? yields = null)
    {
        yields ??= _ => false;
        bool Candidate(Mesh m) => m.Material.StockGroup is null && TrackVisuals.IsOpaque(m.Material);
        var bvh = new SunShadow.Bvh(meshes, m => Candidate(m) ? 1 : 0);
        var first = new int[meshes.Count]; int next = 0;
        for (int m = 0; m < meshes.Count; m++) { first[m] = next; if (Candidate(meshes[m])) next += meshes[m].Indices.Length / 3; }
        var result = new List<Mesh>[meshes.Count];
        var dropped = new ConcurrentDictionary<string, long>(); var cut = new ConcurrentDictionary<string, long>(); var added = new ConcurrentDictionary<string, long>();
        Parallel.For(0, meshes.Count, () => new List<int>(), (mi, _, found) =>
        {
            var mesh = meshes[mi];
            if (!Candidate(mesh)) { result[mi] = [mesh]; return found; }
            var output = new Builder(mesh); long drops = 0, cuts = 0, pieces = 0;
            for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                Vector3 a = mesh.Positions[mesh.Indices[i]], b = mesh.Positions[mesh.Indices[i + 1]], c = mesh.Positions[mesh.Indices[i + 2]];
                var normal = Vector3.Cross(b - a, c - a); float length = normal.Length();
                if (length < 1e-10f) { output.Keep(i); continue; }
                var n = normal / length; int self = first[mi] + i / 3;
                var u = Vector3.Normalize(b - a); var v = Vector3.Cross(n, u);
                P Flat(Vector3 p) { var d = p - a; return new(Vector3.Dot(d, u), Vector3.Dot(d, v)); }
                P[] triangle = [new(0, 0), Flat(b), Flat(c)];
                if (Area(triangle) < MinArea) { output.Keep(i); continue; }
                var reach = new Vector3(gap + .01f);
                bvh.Overlapping(Vector3.Min(a, Vector3.Min(b, c)) - reach, Vector3.Max(a, Vector3.Max(b, c)) + reach, found);
                List<P[]>? covers = null;
                bool selfYields = yields(mesh);
                foreach (int tri in found)
                {
                    if (tri == self) continue;
                    var (p, q, r) = bvh.Corners(tri);
                    var cn = Vector3.Cross(q - p, r - p); float cl = cn.Length();
                    if (cl < 1e-10f || Vector3.Dot(cn / cl, n) < Facing) continue;
                    P[] cover = [Flat(p), Flat(q), Flat(r)];
                    if (Area(cover) < 0) Array.Reverse(cover);
                    if (Area(cover) < MinArea || !Overlap(cover, triangle)) continue;
                    // Separation of the higher build index above the lower one, over their overlap.
                    bool lower = self < tri;
                    if (Height(lower ? (a, b, c) : (p, q, r), lower ? (p, q, r) : (a, b, c)) is not var (lo, hi, mean)) continue;
                    bool otherYields = yields(meshes[bvh.MeshOf(tri)]);
                    bool cutSelf = selfYields != otherYields && lo >= -gap && hi <= gap ? selfYields
                        : lower ? mean > CoincidentGap && lo >= -CoincidentGap && hi <= gap
                        : hi <= CoincidentGap && lo >= -gap;
                    if (cutSelf) (covers ??= []).Add(cover);
                }
                if (covers is null) { output.Keep(i); continue; }
                var remaining = new List<P[]> { triangle }; bool changed = false;
                foreach (var cover in covers.OrderByDescending(Area))
                {
                    remaining = Subtract(remaining, cover, ref changed);
                    if (remaining.Count == 0) break;
                }
                if (!changed) { output.Keep(i); continue; }
                if (remaining.Count == 0) { drops++; continue; }
                cuts++;
                foreach (var piece in remaining) { output.Add(i, piece, triangle); pieces += piece.Length - 2; }
            }
            if (drops > 0) dropped.AddOrUpdate(mesh.Material.Name, drops, (_, x) => x + drops);
            if (cuts > 0) { cut.AddOrUpdate(mesh.Material.Name, cuts, (_, x) => x + cuts); added.AddOrUpdate(mesh.Material.Name, pieces, (_, x) => x + pieces); }
            result[mi] = output.Build();
            return found;
        }, _ => { });
        var meshesOut = result.SelectMany(x => x).Where(m => m.Indices.Length > 0).ToList();
        return (meshesOut, new
        {
            GapMetres = gap, Method = "covered parts cut away exactly",
            Dropped = dropped.Values.Sum(), Cut = cut.Values.Sum(), PiecesFromCut = added.Values.Sum(),
            ByMaterial = dropped.Keys.Union(cut.Keys).OrderByDescending(k => dropped.GetValueOrDefault(k) + cut.GetValueOrDefault(k))
                .ToDictionary(k => k, k => new { Dropped = dropped.GetValueOrDefault(k), Cut = cut.GetValueOrDefault(k), Pieces = added.GetValueOrDefault(k) }),
        });
    }

    // The height of h's plane above l's plane (along l's normal) over the part of l that h overlaps
    // (projected along l's normal): lowest, highest and mean at the overlap's corners; null if none.
    static (double Lo, double Hi, double Mean)? Height((Vector3 A, Vector3 B, Vector3 C) l, (Vector3 A, Vector3 B, Vector3 C) h)
    {
        var normal = Vector3.Cross(l.B - l.A, l.C - l.A); if (normal.LengthSquared() < 1e-20f) return null;
        var n = Vector3.Normalize(normal); var u = Vector3.Normalize(l.B - l.A); var v = Vector3.Cross(n, u);
        P Flat(Vector3 p) { var d = p - l.A; return new(Vector3.Dot(d, u), Vector3.Dot(d, v)); }
        P[] lf = [new(0, 0), Flat(l.B), Flat(l.C)], hf = [Flat(h.A), Flat(h.B), Flat(h.C)];
        double[] depth = [Vector3.Dot(h.A - l.A, n), Vector3.Dot(h.B - l.A, n), Vector3.Dot(h.C - l.A, n)];
        if (Area(hf) < 0) { Array.Reverse(hf); Array.Reverse(depth); }
        if (Area(hf) < MinArea || Area(lf) < MinArea) return null;
        var overlap = lf;
        for (int k = 0; k < 3 && overlap.Length >= 3; k++) overlap = Split(overlap, hf[k], hf[(k + 1) % 3]).Inside;
        if (!Solid(overlap)) return null;
        double area = Area(hf), lo = double.MaxValue, hi = double.MinValue, sum = 0;
        foreach (var o in overlap)
        {
            // Barycentric over h's projection.
            double w0 = Cross(hf[1], hf[2], o) / (2 * area), w1 = Cross(hf[2], hf[0], o) / (2 * area), w2 = 1 - w0 - w1;
            double d = w0 * depth[0] + w1 * depth[1] + w2 * depth[2];
            lo = Math.Min(lo, d); hi = Math.Max(hi, d); sum += d;
        }
        return (lo, hi, sum / overlap.Length);
    }
    static double Cross(P a, P b, P o) => (b.X - a.X) * (o.Y - a.Y) - (b.Y - a.Y) * (o.X - a.X);

    static double Area(P[] polygon)
    {
        double sum = 0;
        for (int i = 0; i < polygon.Length; i++) { var p = polygon[i]; var q = polygon[(i + 1) % polygon.Length]; sum += p.X * q.Y - q.X * p.Y; }
        return sum / 2;
    }
    // A piece with real area and width (width: twice the area over the longest edge).
    static bool Solid(P[] polygon)
    {
        if (polygon.Length < 3) return false;
        double area = Area(polygon), longest = 0;
        for (int i = 0; i < polygon.Length; i++) { var p = polygon[i]; var q = polygon[(i + 1) % polygon.Length]; longest = Math.Max(longest, Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y))); }
        return area > MinArea && 2 * area / longest > MinWidth;
    }
    static bool Overlap(P[] x, P[] y) =>
        x.Max(p => p.X) > y.Min(p => p.X) - Epsilon && x.Min(p => p.X) < y.Max(p => p.X) + Epsilon &&
        x.Max(p => p.Y) > y.Min(p => p.Y) - Epsilon && x.Min(p => p.Y) < y.Max(p => p.Y) + Epsilon;

    // Each convex piece minus a convex counter-clockwise cover: the parts outside each cover edge,
    // up to three convex pieces. A piece the cover does not really reach is kept whole.
    static List<P[]> Subtract(List<P[]> pieces, P[] cover, ref bool changed)
    {
        var result = new List<P[]>(pieces.Count + 2);
        foreach (var piece in pieces)
        {
            if (!Overlap(piece, cover)) { result.Add(piece); continue; }
            var outside = new List<P[]>(3); var current = piece;
            for (int k = 0; k < cover.Length && current.Length >= 3; k++)
            {
                var (inside, beyond) = Split(current, cover[k], cover[(k + 1) % cover.Length]);
                if (Solid(beyond)) outside.Add(beyond);
                current = inside;
            }
            if (Solid(current)) { changed = true; result.AddRange(outside); }
            else result.Add(piece);
        }
        return result;
    }

    // A convex polygon split by the line through e0, e1: the part on its left (inside a
    // counter-clockwise cover) and the part on its right.
    static (P[] Inside, P[] Outside) Split(P[] polygon, P e0, P e1)
    {
        double ex = e1.X - e0.X, ey = e1.Y - e0.Y, el = Math.Sqrt(ex * ex + ey * ey);
        double S(P p) { double s = (ex * (p.Y - e0.Y) - ey * (p.X - e0.X)) / el; return Math.Abs(s) < Epsilon ? 0 : s; }
        var inside = new List<P>(polygon.Length + 1); var outside = new List<P>(polygon.Length + 1);
        for (int i = 0; i < polygon.Length; i++)
        {
            P cur = polygon[i], nxt = polygon[(i + 1) % polygon.Length]; double sc = S(cur), sn = S(nxt);
            if (sc >= 0) inside.Add(cur);
            if (sc <= 0) outside.Add(cur);
            if (sc > 0 && sn < 0 || sc < 0 && sn > 0)
            {
                double t = sc / (sc - sn); var at = new P(cur.X + (nxt.X - cur.X) * t, cur.Y + (nxt.Y - cur.Y) * t);
                inside.Add(at); outside.Add(at);
            }
        }
        return ([.. inside], [.. outside]);
    }

    // Output triangles of one mesh: kept originals and cut pieces (fans of new vertices interpolated
    // over their source triangle), in meshes of at most 65,535 vertices.
    sealed class Builder(Mesh mesh)
    {
        // Vertex: Original >= 0, or Triangle (first index of the source triangle) with weights.
        readonly record struct Vertex(int Original, int Triangle, Vector3 Weights);
        readonly List<Vertex[]> triangles = [];
        bool changed;

        internal void Keep(int i) => triangles.Add([new(mesh.Indices[i], -1, default), new(mesh.Indices[i + 1], -1, default), new(mesh.Indices[i + 2], -1, default)]);

        internal void Add(int i, P[] piece, P[] source)
        {
            changed = true;
            // Barycentric weights over the source triangle (0,0), (bx,0), (cx,cy).
            double bx = source[1].X, cx = source[2].X, cy = source[2].Y;
            var corners = piece.Select(p => { double w2 = p.Y / cy, w1 = (p.X - w2 * cx) / bx; return new Vertex(-1, i, new((float)(1 - w1 - w2), (float)w1, (float)w2)); }).ToArray();
            for (int k = 1; k + 1 < corners.Length; k++) triangles.Add([corners[0], corners[k], corners[k + 1]]);
        }

        internal List<Mesh> Build()
        {
            if (!changed && triangles.Count * 3 == mesh.Indices.Length) return [mesh];
            var result = new List<Mesh>();
            var map = new Dictionary<int, ushort>(); var fresh = new List<Vertex>(); var indices = new List<ushort>();
            void Flush()
            {
                if (indices.Count == 0) return;
                result.Add(Make(fresh, indices, result.Count));
                map.Clear(); fresh = []; indices = [];
            }
            foreach (var triangle in triangles)
            {
                if (fresh.Count + 3 > 65535) Flush();
                foreach (var vertex in triangle)
                {
                    if (vertex.Original >= 0)
                    {
                        if (!map.TryGetValue(vertex.Original, out var index)) { index = (ushort)fresh.Count; map[vertex.Original] = index; fresh.Add(vertex); }
                        indices.Add(index);
                    }
                    else { indices.Add((ushort)fresh.Count); fresh.Add(vertex); }
                }
            }
            Flush();
            return result;
        }

        Mesh Make(List<Vertex> vertices, List<ushort> indices, int part)
        {
            T Pick<T>(T[] values, Vertex v, Func<T, T, T, Vector3, T> mix) => v.Original >= 0 ? values[v.Original]
                : mix(values[mesh.Indices[v.Triangle]], values[mesh.Indices[v.Triangle + 1]], values[mesh.Indices[v.Triangle + 2]], v.Weights);
            static Vector3 Mix3(Vector3 a, Vector3 b, Vector3 c, Vector3 w) => a * w.X + b * w.Y + c * w.Z;
            static Vector3 Unit(Vector3 a, Vector3 b, Vector3 c, Vector3 w) { var m = Mix3(a, b, c, w); return m.LengthSquared() > 1e-12f ? Vector3.Normalize(m) : a; }
            static Vector2 Mix2(Vector2 a, Vector2 b, Vector2 c, Vector3 w) => a * w.X + b * w.Y + c * w.Z;
            static Vector4 Mix4(Vector4 a, Vector4 b, Vector4 c, Vector3 w) => a * w.X + b * w.Y + c * w.Z;
            static float Mix1(float a, float b, float c, Vector3 w) => a * w.X + b * w.Y + c * w.Z;
            return mesh with
            {
                Name = part == 0 ? mesh.Name : $"{mesh.Name}#{part}",
                Positions = [.. vertices.Select(v => Pick(mesh.Positions, v, Mix3))],
                Normals = [.. vertices.Select(v => Pick(mesh.Normals, v, Unit))],
                UV = [.. vertices.Select(v => Pick(mesh.UV, v, Mix2))],
                Tangents = [.. vertices.Select(v => Pick(mesh.Tangents, v, Unit))],
                Indices = [.. indices],
                Colors = mesh.Colors is { } colours ? [.. vertices.Select(v => Pick(colours, v, Mix4))] : null,
                TexCoords = mesh.TexCoords?.Select(set => vertices.Select(v => Pick(set, v, Mix2)).ToArray()).ToArray(),
                Binormals = mesh.Binormals is { } binormals ? [.. vertices.Select(v => Pick(binormals, v, Unit))] : null,
                Ambient = mesh.Ambient is { } ambient ? [.. vertices.Select(v => Pick(ambient, v, Mix1))] : null,
                Sun = mesh.Sun is { } sun ? [.. vertices.Select(v => Pick(sun, v, Mix1))] : null,
            };
        }
    }
}
