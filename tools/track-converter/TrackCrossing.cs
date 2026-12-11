using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using EgoEngineLibrary.Archive.Jpk;
using EgoEngineLibrary.Formats.TrackQuadTree;
using EgoEngineLibrary.Formats.TrackQuadTree.Static;
using EgoEngineLibrary.Xml;

namespace GRID2VR.Tracks;

internal static class TrackCrossing
{
    static Vector2 Plan(Vector3 p) => new(p.X, p.Z);
    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    // Inversion reverses horizontal progress. Keep reset walls outside the
    // swept 16 m deck, including both sides where the entry and exit overlap.
    internal static float LoopExtension(float distance) =>
        19 * Math.Clamp(Math.Min((distance - 2880) / 30, (3015 - distance) / 30), 0, 1);

    // Stock Okutama uses upward-facing RESE floors and vertical reset faces.
    // Follow each deck separately. A floor based on the lowest nearby road lets
    // a falling car land on the other deck before it ever crosses a reset face.
    internal static void WriteRecovery(Gate[] gates, string route, bool snowLoop)
    {
        var format = CQuadTreeTypeInfo.Get(CQuadTreeType.Dirt);
        var reset = new QuadTreeMeshDataBuilder(format);
        var boundary = new QuadTreeMeshDataBuilder(format);
        var camera = new QuadTreeMeshDataBuilder(format);
        Vector3 At(Gate g, float offset, float height)
        {
            if (snowLoop) offset += MathF.CopySign(LoopExtension(g.Distance), offset);
            var left = Vector3.Normalize(new Vector3(g.Tangent.Z, 0, -g.Tangent.X));
            return g.Position + left * ((g.Left - g.Right) / 2 + offset) + Vector3.UnitY * height;
        }
        static void Quad(QuadTreeMeshDataBuilder mesh, string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            mesh.Add(new(a, b, c, mat));
            mesh.Add(new(a, c, d, mat));
        }
        for (int i = 0; i < gates.Length; i++)
        {
            var g = gates[i]; var next = gates[(i + 1) % gates.Length];
            Quad(reset, "RESE", At(g, -17, -6), At(next, -17, -6), At(next, 17, -6), At(g, 17, -6));
            foreach (int side in new[] { -1, 1 })
            {
                var a = At(g, side * 11, -6); var b = At(next, side * 11, -6);
                var c = At(next, side * 11, 8); var d = At(g, side * 11, 8);
                foreach (var (mesh, material) in new[] { (reset, "RESE"), (boundary, "FBND") })
                {
                    Quad(mesh, material, a, b, c, d);
                    Quad(mesh, material, d, c, b, a);
                }
            }
        }
        // A second continuous plane covers even a sideways flight beyond both
        // strips, above the physical tray. Keep cameras below the lower deck.
        var lo = gates.Select(g => g.Position).Aggregate(Vector3.Min);
        var hi = gates.Select(g => g.Position).Aggregate(Vector3.Max);
        float y = lo.Y - 7.7f;
        for (float x = lo.X - 100; x < hi.X + 100; x += 32)
            for (float z = lo.Z - 100; z < hi.Z + 100; z += 32)
                foreach (var (mesh, mat) in new[] { (reset, "RESE"), (camera, "RESD") })
                    Quad(mesh, mat, new(x,y,z), new(x,y,z+32), new(x+32,y,z+32), new(x+32,y,z));
        void Save(string name, QuadTreeMeshDataBuilder builder)
        {
            string file = Path.Combine(route, name);
            Files.NoLinks(file);
            File.WriteAllBytes(file, CQuadTreeFile.Create(builder.Build()).Bytes);
        }
        Save("resetlines.cqtc", reset);
        Save("boundarylines.cqtc", boundary);
        Save("cameralines.cqtc", camera);
    }

    // Intersect the actual exported progress segments. At that XZ point, sample the
    // installed game's collision and recovery formats independently in world space.
    internal static object Audit(string route)
    {
        using var progress = File.OpenRead(Path.Combine(route, "progress_track.xml"));
        var doc = XDocument.Parse(new XmlFile(progress).Document.OuterXml);
        var gates = doc.Descendants("gate").Select(g =>
        {
            var xyz = g.Element("crossing")!.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            return new Vector3(xyz[0], xyz[1], xyz[2]);
        }).ToArray();
        using var stream = File.OpenRead(Path.Combine(route, "track.jpk"));
        var jpk = new JpkFile();
        jpk.Read(stream);
        var road = TrackGround.Load(jpk, TrackGround.Identify(jpk)).TraverseGrid()
            .SelectMany(c => c.QuadTree.GetTriangles()).Where(t => t.Material == AcSource.Road).ToArray();
        var reset = new CQuadTreeFile(File.ReadAllBytes(Path.Combine(route, "resetlines.cqtc"))).GetTriangles();
        var camera = new CQuadTreeFile(File.ReadAllBytes(Path.Combine(route, "cameralines.cqtc"))).GetTriangles();
        var floorsOnly = reset.Where(t => Vector3.Cross(t.Position1 - t.Position0, t.Position2 - t.Position0).Y > .01f).ToArray();
        int samples = 0;
        for (int i = 0; i < gates.Length; i++)
        {
            var a = gates[i]; var b = gates[(i + 1) % gates.Length];
            var left = Vector3.Normalize(new Vector3(b.Z - a.Z, 0, a.X - b.X));
            foreach (float offset in new[] { -10f, 0, 10f })
            {
                var p = (a + b) / 2 + left * offset;
                var hits = Heights(floorsOnly, Plan(p));
                if (!hits.Any(y => Math.Abs(p.Y - 6 - y) < .9f) || hits.Any(y => y > p.Y - 4 && y < p.Y + 8))
                    throw new InvalidDataException($"Unsafe reset clearance at gate {i}, offset {offset}: deck {p.Y}, floors {string.Join(", ", hits)}.");
                samples++;
            }
        }
        var crossings = new List<object>();
        for (int i = 0; i < gates.Length; i++)
        {
            var a = gates[i];
            var b = gates[(i + 1) % gates.Length];
            var u = Plan(b - a);
            for (int j = i + 2; j < gates.Length; j++)
            {
                if (i == 0 && j == gates.Length - 1) continue;
                var c = gates[j];
                var d = gates[(j + 1) % gates.Length];
                var v = Plan(d - c);
                float det = Cross(u, v);
                if (Math.Abs(det) < .00001f) continue;
                var w = Plan(c - a);
                float s = Cross(w, v) / det, t = Cross(w, u) / det;
                if (s < 0 || s >= 1 || t < 0 || t >= 1) continue;
                var p = Vector3.Lerp(a, b, s);
                float otherY = Vector3.Lerp(c, d, t).Y;
                float lower = Math.Min(p.Y, otherY), upper = Math.Max(p.Y, otherY);
                var contact = Heights(road, Plan(p));
                var floors = Heights(reset, Plan(p));
                var cameras = Heights(camera, Plan(p));
                if (upper - lower < 6 || !contact.Any(y => Math.Abs(y - lower) < .2f) || !contact.Any(y => Math.Abs(y - upper) < .2f)
                    || !floors.Any(y => Math.Abs(y - lower + 6) < .3f) || !floors.Any(y => Math.Abs(y - upper + 6) < .3f)
                    || cameras.Length == 0 || cameras.Max() > lower - 5)
                    throw new InvalidDataException($"Road, progress or recovery disagree at gates {i} and {j}.");
                crossings.Add(new { Gates = new[] { i, j }, WorldXZ = new[] { p.X, p.Z }, Lower = lower, Upper = upper,
                    RoadHeights = contact, ResetFloorHeights = floors, CameraFloorHeights = cameras, ResetSamples = samples });
            }
        }
        if (crossings.Count != 1) throw new InvalidDataException($"Expected one grade-separated crossing, found {crossings.Count}.");
        return crossings[0];
    }

    static float[] Heights(IEnumerable<QuadTreeDataTriangle> triangles, Vector2 point)
    {
        var result = new List<float>();
        foreach (var face in triangles)
        {
            var a = face.Position0;
            var b = face.Position1;
            var c = face.Position2;
            var u = Plan(b - a);
            var v = Plan(c - a);
            var w = point - Plan(a);
            float det = Cross(u, v);
            if (Math.Abs(det) < .00001f) continue;
            float s = Cross(w, v) / det, t = Cross(u, w) / det;
            if (s >= -.00001f && t >= -.00001f && s + t <= 1.00001f)
                result.Add(a.Y + s * (b.Y - a.Y) + t * (c.Y - a.Y));
        }
        return result.Distinct().Order().ToArray();
    }
}
