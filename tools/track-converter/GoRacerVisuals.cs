// GoRacer Environment visuals (GoRacer is the author's own game). GoRacer shades its Environment
// GLB's ten untextured materials procedurally in Unreal (Content/Python/ljubljana_city_materials.py,
// the textured branch of build() and road_textured()); GRID 2's terrain shader takes one diffuse
// texture per material, and its decal shader blends texture alpha x vertex alpha. So:
//   ground: each slot's photo set (textures.json "metres") tinted as GoRacer tints it and mapped in
//     world space as world_textured() maps it (XY on flat faces, YZ or XZ on walls);
//   road: the ribbon is split exactly, in its own route coordinates (UV0 = station, lateral; UV1 =
//     half-width, paint code; COLOR_0.r = setts weight), into asphalt and the granite setts, and the
//     edge strips into the granite kerb band and the shoulder; the paint, repairs, the race's rubber,
//     braking haze and skid marks (RoadLine_LUT) and the finish line become decal strips clipped from
//     the same ribbon, so they lie on the surface and follow it.
// Left out: the macro tone noise, lane polish, edge grime (under 5% on asphalt), wheelspin marks,
// normal and roughness maps, wet weather and the night light pools. The start lamps stay unlit.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using ModelRoot = SharpGLTF.Schema2.ModelRoot;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace GRID2VR.Tracks;

internal static class GoRacerVisuals
{
    // GRID 2 lights terrain brighter than GoRacer's Unreal exposure: GoRacer's tints left the
    // pavement, stone, kerbs and barriers near white in game (runtime 2026-12-05). Opaque textures
    // are therefore brought to the mean sRGB of the stock GRID 2 terrain they stand for (stock
    // tracksplit diffuse means: Paris par_bas_* pavements and cobbles 91-107, tarmac 68-80,
    // par_fea_* stone 102-144, decal_lines 170 where opaque; Brands Hatch grass 78-84, leafy and
    // land ground 66-75, white rumble 170, concrete_red_01 (118, 56, 44)). 0 keeps GoRacer's tint.
    // Ground slots (build(), textured): texture set, GoRacer's linear tint, stock target, GRID 2
    // terrain specular (stock Brands Hatch scale: grass 0-8, concrete 7-12, tarmac 10-35).
    static readonly (string Slot, string Set, Vector3 Tint, float Target, byte Specular)[] Ground =
    [
        ("Pavement", "Slabs", new(.7f, .69f, .67f), 100, 10),
        ("Grass", "LawnScan", new(1, 1, 1), 0, 0),
        ("Woods", "ForestFloor", new(.62f, .66f, .58f), 78, 0),
        ("Setts", "Setts", new(.92f, .91f, .9f), 96, 10),
        ("Stone", "Ashlar", new(.8f, .79f, .76f), 118, 10),
    ];
    // The road's setts and granite kerb band (asphalt keeps GoRacer's tint: mean 72, stock 68-80).
    const float SettsTarget = 96, KerbTarget = 120;
    // road_textured(): ASPHALT_TINT brings the scan's mean linear albedo to a neutral grey near
    // 0.064; the setts take lerp(.85, 1.05, macro) and the kerb granite 1.45 x lerp(.9, 1.08, macro)
    // (macro averages one half); the shoulder is asphalt x 1.25.
    static readonly Vector3 AsphaltTint = new(.72f, .80f, .88f);
    const float SettsGain = .95f, KerbGain = 1.45f * .99f, ShoulderGain = 1.25f;
    const float KerbBand = .32f;
    // road_layers(): edge lines 0.30-0.45 m inside the edge (paint code >= 1), centre dashes
    // 0.13 m wide, 3 m in every 9 m (code 2), zebra bars 0.5 m wide every metre from 0.6 m inside
    // the edges (code 10-20). Paint (0.72, 0.72, 0.69) x lerp(.9, 1, macro), held on the
    // aggregate tops: alpha lerp(.55, 1, smoothstep(.2, .55, AsphaltScan height)). In GRID 2 the
    // paint takes the stock line brightness (sRGB 172 for GoRacer's 215, same hue).
    static readonly Vector3 PaintColour = new Vector3(.72f * .95f, .72f * .95f, .69f * .95f) * MathF.Pow(172f / 215, 2.2f);
    // Race wear (RoadLine_LUT, u = station / lap: R skid, G line lateral / 20 + .5, B rubber, A
    // wheelspin): rubber darkening .42 x tracks(w), braking haze .22 x R x exp(-(w/1.6)^2), skid
    // marks Skid_BM (24 m along, 4.8 m across the line) x 2.2 R x .95, w = lateral - line lateral.
    const float RubberReach = 2.5f, HazeReach = 4, SkidAlong = 24, SkidAcross = 4.8f, LineRange = 20;
    // Repairs: Repair_BM 128 m along x 16 m across (lateral -8..+8), RGB a multiplier on the asphalt
    // at half scale (linear .5 = x1), A coverage x (1 - .7 setts).
    const float RepairAlong = 128, RepairAcross = 16;
    // FinishDecal: 12 m across x 1 m along (prepare_ljubljana_city.py DECAL_SIZES_M), texture
    // horizontal across the road, centred on the start line (station 0).
    const float FinishAcross = 12, FinishAlong = 1;
    // Barrier(): concrete blocks with red and white bands every 3 m (world x + y, Unreal cm / 600).
    // GoRacer's concrete (.62, .62, .6) and red (.55, .05, .04, 85% over the concrete) read white-blue
    // and pink in GRID 2; the bands take the stock white rumble and painted concrete red instead.
    static readonly Vector3 BarrierWhite = Linear(new Vector3(170, 170, 166)), BarrierRed = Linear(new Vector3(140, 40, 34));
    // plain(): Steel; water(): the Ljubljanica's base colour (scenery fallback for water GRID 2 does
    // not draw natively); start_lamp(): u = lamp index, 0-2 red, 3 green (unlit at rest).
    static readonly Vector3 Steel = new(.12f, .125f, .13f), River = new(.02f, .035f, .025f), LampRed = new(.08f, .005f, .003f), LampGreen = new(.01f, .05f, .02f);
    // Decals sit this far over the road along its normal, each layer a millimetre above the last
    // (blend order); TrackVisuals gives triangles on an opaque surface its depth-offset decal group.
    const float DecalLift = .005f, LayerStep = .001f;
    // Meshes are cut into cells of this size (half-precision UVs stay fine after TrackVisuals
    // recentres each one) and at the 16-bit index limit.
    const float Cell = 32;
    const float MinimumArea = 1e-5f;
    internal const string WaterMaterial = "M_LjubljanaCity_Water";

    // A road vertex in the ribbon's own coordinates; every field interpolates linearly over a
    // triangle, so clipping against any of them is exact.
    internal readonly record struct V(Vector3 P, Vector3 N, float S, float L, float Hw, float Code, float Setts, float W, float Rubber, float Skid)
    {
        internal static V Lerp(V a, V b, float t)
        {
            // Both triangles on an edge make the same cut point.
            if (Order(a, b) > 0) (a, b, t) = (b, a, 1 - t);
            float F(float x, float y) => x + (y - x) * t;
            return new(Vector3.Lerp(a.P, b.P, t), Vector3.Lerp(a.N, b.N, t), F(a.S, b.S), F(a.L, b.L), F(a.Hw, b.Hw), F(a.Code, b.Code), F(a.Setts, b.Setts), F(a.W, b.W), F(a.Rubber, b.Rubber), F(a.Skid, b.Skid));
        }
        static int Order(V a, V b) => a.P.X != b.P.X ? a.P.X.CompareTo(b.P.X) : a.P.Z != b.P.Z ? a.P.Z.CompareTo(b.P.Z) : a.P.Y.CompareTo(b.P.Y);
    }

    // Keep the part of a convex polygon where f >= c (above) or f <= c.
    static List<V> Clip(List<V> polygon, Func<V, float> f, float c, bool above)
    {
        var output = new List<V>(polygon.Count + 2);
        for (int i = 0; i < polygon.Count; i++)
        {
            V a = polygon[i], b = polygon[(i + 1) % polygon.Count];
            float fa = above ? f(a) - c : c - f(a), fb = above ? f(b) - c : c - f(b);
            if (fa >= 0) output.Add(a);
            if (fa >= 0 != fb >= 0) output.Add(V.Lerp(a, b, fa / (fa - fb)));
        }
        return output;
    }
    static List<V> Band(List<V> polygon, Func<V, float> f, float low, float high) => polygon.Count < 3 ? polygon : Clip(Clip(polygon, f, low, true), f, high, false);

    // One output material: triangles (three corners each), cut into meshes at the end.
    // Corner ambient is baked ambient occlusion (Mesh.Ambient, 1 = open sky).
    internal sealed class Surface(Material material)
    {
        internal readonly Material Material = material;
        internal readonly List<(Vector3 P, Vector3 N, Vector2 UV, Vector4 Colour, float Ambient)> Corners = [];
        internal void Add(Vector3 p, Vector3 n, Vector2 uv, Vector4 colour, float ambient) => Corners.Add((p, n, uv, colour, ambient));
        internal void Polygon(List<V> polygon, Func<V, Vector2> uv, Func<V, Vector4>? colour = null, float lift = 0)
        {
            for (int i = 1; i + 1 < polygon.Count; i++)
            {
                V a = polygon[0], b = polygon[i], c = polygon[i + 1];
                if (Vector3.Cross(b.P - a.P, c.P - a.P).Length() / 2 < MinimumArea) continue;
                foreach (var v in new[] { a, b, c })
                {
                    var n = Vector3.Normalize(v.N);
                    Corners.Add((v.P + n * lift, n, uv(v), colour?.Invoke(v) ?? Vector4.Zero, 1));
                }
            }
        }
        internal int Triangles => Corners.Count / 3;
    }

    internal static object Read(AcSource source, Func<string, string> input, string track, float routeLength)
    {
        string Texture(string name) => input($"Content/SourceArt/{track}/Textures/{name}");
        Dictionary<string, float> metres;
        using (var json = JsonDocument.Parse(File.ReadAllBytes(Texture("textures.json"))))
            metres = json.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetProperty("metres").GetSingle(), StringComparer.Ordinal);
        float lap;
        using (var json = JsonDocument.Parse(File.ReadAllBytes(Texture("road.json"))))
        {
            var road = json.RootElement; lap = road.GetProperty("lapMetres").GetSingle();
            if (road.GetProperty("lineRangeMetres").GetSingle() != LineRange || road.GetProperty("skidTileMetres")[0].GetSingle() != SkidAlong || road.GetProperty("skidTileMetres")[1].GetSingle() != SkidAcross ||
                road.GetProperty("repairTileMetres")[0].GetSingle() != RepairAlong || road.GetProperty("repairTileMetres")[1].GetSingle() != RepairAcross)
                throw new InvalidDataException("GoRacer road.json encodings changed.");
            if (MathF.Abs(lap - routeLength) > 1) throw new InvalidDataException($"GoRacer road lap {lap} m differs from the route's {routeLength} m.");
        }
        var report = new Dictionary<string, object>(StringComparer.Ordinal);
        // G2VR_GORACER_PLAN (diagnostic): plan-view previews of the composed road (PlanPreview).
        string? planFolder = Environment.GetEnvironmentVariable("G2VR_GORACER_PLAN");
        var texels = new Dictionary<string, (int Width, int Height, Rgba32[] Pixels)>(StringComparer.Ordinal);

        // Textures, encoded with full mip chains (TrackVisuals trims top levels to the quality's cap).
        var textures = new List<object>();
        void Store(string name, Image<Rgba32> image, bool alpha)
        {
            var pixels = new Rgba32[image.Width * image.Height]; image.CopyPixelDataTo(pixels);
            if (planFolder is not null) texels[name] = (image.Width, image.Height, pixels);
            var encoder = new BcEncoder(alpha ? CompressionFormat.Bc3 : CompressionFormat.Bc1);
            encoder.OutputOptions.GenerateMipMaps = true; encoder.OutputOptions.Quality = CompressionQuality.Balanced; encoder.OutputOptions.FileFormat = OutputFileFormat.Dds;
            var dds = encoder.EncodeToDds(MemoryMarshal.AsBytes(pixels.AsSpan()), image.Width, image.Height, PixelFormat.Rgba32);
            using var memory = new MemoryStream(); dds.Write(memory);
            var bytes = memory.ToArray();
            source.Textures[name] = new(bytes, Convert.ToHexString(SHA256.HashData(bytes)));
            double r = 0, g = 0, b = 0, a = 0;
            foreach (var p in pixels) { r += p.R; g += p.G; b += p.B; a += p.A; }
            int count = pixels.Length;
            textures.Add(new { Name = name, image.Width, image.Height, Format = alpha ? "dxt5" : "dxt1", MeanSrgb = new[] { Math.Round(r / count), Math.Round(g / count), Math.Round(b / count) }, MeanAlpha = Math.Round(a / count), Bytes = bytes.Length });
        }
        Image<Rgba32> Png(string set) => Image.Load<Rgba32>(Texture($"T_{track}_{set}.png"));
        // A linear tint applied to sRGB texels (gamma 2.2, as GoRacerPort calibrates); with a target,
        // then scaled to that mean sRGB (channel average), keeping the tint's hue.
        Image<Rgba32> Tinted(string set, Vector3 tint, float target = 0)
        {
            var image = Png(set); var f = Gamma(tint);
            if (target > 0)
            {
                double sum = 0; long count = 0;
                image.ProcessPixelRows(rows =>
                {
                    for (int y = 0; y < rows.Height; y++)
                        foreach (ref var p in rows.GetRowSpan(y)) { sum += Byte(p.R * f.X) + Byte(p.G * f.Y) + Byte(p.B * f.Z); count += 3; }
                });
                f *= target / (float)(sum / count);
            }
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                    foreach (ref var p in rows.GetRowSpan(y)) { p.R = Byte(p.R * f.X); p.G = Byte(p.G * f.Y); p.B = Byte(p.B * f.Z); p.A = 255; }
            });
            return image;
        }
        Image<Rgba32> Generated(int width, int height, Func<float, float, Vector4> colour)
        {
            var image = new Image<Rgba32>(width, height);
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < height; y++) { var row = rows.GetRowSpan(y); for (int x = 0; x < width; x++) { var c = colour((x + .5f) / width, (y + .5f) / height); row[x] = new(Byte(c.X * 255), Byte(c.Y * 255), Byte(c.Z * 255), Byte(c.W * 255)); } }
            });
            return image;
        }

        // Opaque textures.
        Vector3 asphaltMean;
        using (var asphalt = Tinted("AsphaltScan_BH", AsphaltTint))
        {
            asphaltMean = LinearMean(asphalt); Store("asphalt", asphalt, false);
        }
        using (var image = Tinted("Setts_BH", new(SettsGain), SettsTarget)) Store("road_setts", image, false);
        using (var image = Tinted("Granite_BH", new(KerbGain), KerbTarget)) Store("kerb", image, false);
        foreach (var (slot, set, tint, target, _) in Ground) using (var image = Tinted(set + "_BH", tint, target)) Store("ground_" + slot.ToLowerInvariant(), image, false);
        // Barrier: u covers one 6 m period (3 m red, 3 m white), v one metre; a gentle tone noise.
        using (var image = Generated(256, 64, (u, v) =>
        {
            var c = (u < .5f ? BarrierRed : BarrierWhite) * (.92f + .1f * Noise(u * 8, v * 1.5f, 8, 2));
            return new(Gamma(c), 1);
        })) Store("barrier", image, false);
        using (var image = Generated(16, 16, (_, _) => new(Gamma(Steel), 1))) Store("steel", image, false);
        using (var image = Generated(16, 16, (_, _) => new(Gamma(River), 1))) Store("river", image, false);
        using (var image = Generated(64, 16, (u, _) => new(Gamma(u < .75f ? LampRed : LampGreen), 1))) Store("start_lamp", image, false);

        // Decal textures.
        using (var height = Png("AsphaltScan_BH"))
        {
            var paint = Gamma(PaintColour);
            height.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                    foreach (ref var p in rows.GetRowSpan(y)) { float grain = SmoothStep(.2f, .55f, p.A / 255f); p = new(Byte(paint.X * 255), Byte(paint.Y * 255), Byte(paint.Z * 255), Byte((.55f + .45f * grain) * 255)); }
            });
            Store("paint", height, true);
        }
        static float Tracks(float w) => MathF.Exp(-MathF.Pow((MathF.Abs(w) - .76f) / .32f, 2)) + .3f * MathF.Exp(-MathF.Pow(w / 1.3f, 2));
        using (var image = Generated(256, 16, (u, _) => new(.02f, .02f, .02f, .42f * MathF.Min(1, Tracks(u * 2 * RubberReach - RubberReach))))) Store("rubber", image, true);
        using (var image = Generated(256, 16, (u, _) => new(.02f, .02f, .02f, .22f * MathF.Exp(-MathF.Pow((u * 2 * HazeReach - HazeReach) / 1.6f, 2))))) Store("haze", image, true);
        using (var image = Png("Skid_BM")) Store("skid", image, true);
        bool[,] repairCover;
        using (var image = Png("Repair_BM"))
        {
            // 1 m cells holding any repair, so the decal covers only where there is one.
            repairCover = new bool[(int)RepairAlong, (int)RepairAcross];
            var cover = repairCover; int w = image.Width, h = image.Height;
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                {
                    var row = rows.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        ref var p = ref row[x];
                        if (p.A > 2) cover[x * (int)RepairAlong / w, y * (int)RepairAcross / h] = true;
                        var c = Gamma(asphaltMean * 2 * new Vector3(Linear(p.R), Linear(p.G), Linear(p.B)));
                        p.R = Byte(c.X * 255); p.G = Byte(c.Y * 255); p.B = Byte(c.Z * 255);
                    }
                }
            });
            Store("repair", image, true);
        }
        using (var image = Png("FinishDecal")) Store("finish", image, true);

        // Materials.
        Material Opaque(string name, string texture, byte specular, float gain = 1) => new(name, name, "ksPerPixel", 0, false, new(StringComparer.Ordinal) { ["txDiffuse"] = texture })
        {
            // ColourMapScale carries the brightness (TrackVisuals.Brightness, 0.3 neutral) on the sRGB texel.
            Properties = { [TrackVisuals.SpecularProperty] = [specular], ["ksAmbient"] = [.3f * MathF.Pow(gain, 1 / 2.2f)], ["ksDiffuse"] = [.3f * MathF.Pow(gain, 1 / 2.2f)] },
        };
        Material Decal(string name, string texture) => new(name, name, "ksPerPixelAlpha", 1, false, new(StringComparer.Ordinal) { ["txDiffuse"] = texture });
        var asphaltSurface = new Surface(Opaque("LjubljanaCity_Asphalt", "asphalt", 24));
        var shoulder = new Surface(Opaque("LjubljanaCity_Shoulder", "asphalt", 12, ShoulderGain));
        var roadSetts = new Surface(Opaque("LjubljanaCity_RoadSetts", "road_setts", 10));
        var kerb = new Surface(Opaque("LjubljanaCity_Kerb", "kerb", 10));
        var ground = Ground.ToDictionary(g => g.Slot, g => new Surface(Opaque("LjubljanaCity_" + g.Slot, "ground_" + g.Slot.ToLowerInvariant(), g.Specular)), StringComparer.Ordinal);
        var barrier = new Surface(Opaque("LjubljanaCity_Barrier", "barrier", 10));
        var steel = new Surface(Opaque("LjubljanaCity_Steel", "steel", 10));
        var river = new Surface(Opaque(WaterMaterial, "river", 0));
        var lamp = new Surface(Opaque("LjubljanaCity_StartLamp", "start_lamp", 0));
        var repair = new Surface(Decal("LjubljanaCity_Repair", "repair"));
        var paintSurface = new Surface(Decal("LjubljanaCity_Paint", "paint"));
        var rubber = new Surface(Decal("LjubljanaCity_Rubber", "rubber"));
        var haze = new Surface(Decal("LjubljanaCity_BrakeHaze", "haze"));
        var skid = new Surface(Decal("LjubljanaCity_Skid", "skid"));
        var finish = new Surface(Decal("LjubljanaCity_Finish", "finish"));

        // Race wear from the lookup, sampled as the shader samples it (bilinear, wrapping).
        Vector4[] lut;
        using (var image = Png("RoadLine_LUT"))
        {
            if (image.Width != 4096 || image.Height != 4) throw new InvalidDataException("Unexpected RoadLine_LUT size.");
            lut = new Vector4[image.Width];
            for (int x = 0; x < image.Width; x++) { var p = image[x, 0]; lut[x] = new(p.R, p.G, p.B, p.A); }
        }
        Vector4 Wear(float s)
        {
            float u = s / lap * lut.Length - .5f; int a = (int)MathF.Floor(u); float t = u - a;
            int Wrap(int i) => (i % lut.Length + lut.Length) % lut.Length;
            return Vector4.Lerp(lut[Wrap(a)], lut[Wrap(a + 1)], t) / 255;
        }

        static Vector2 World(Vector3 p, Vector3 face, float metres)
        {
            var a = Vector3.Abs(face);
            return (a.Y > .7f ? new Vector2(p.X, p.Z) : a.X > a.Z ? new Vector2(p.Z, -p.Y) : new Vector2(p.X, -p.Y)) / metres;
        }
        Vector4 Alpha(float a) => TrackVisuals.ShaderColor(1, 1, 1, Math.Clamp(a, 0, 1));
        float asphaltMetres = metres["AsphaltScan"], settsMetres = metres["Setts"], kerbMetres = metres["Granite"];
        int roadTriangles = 0, pads = 0, strips = 0, ribbon = 0;
        // Centre-line points by whole metre of station, and where the previews look.
        var centre = new Dictionary<int, (Vector3 P, float Code, float Setts, float Skid)>();

        var glb = input($"Content/SourceArt/GLB/Tracks/{track}/Runtime/SM_{track}_Environment.glb");
        Files.NoLinks(glb);
        var model = ModelRoot.Load(glb);
        foreach (var node in model.LogicalNodes.Where(n => n.Mesh is not null))
        {
            if (!node.WorldMatrix.IsIdentity) throw new InvalidDataException("Expected a baked world-space Environment GLB.");
            foreach (var primitive in node.Mesh.Primitives)
            {
                string material = primitive.Material?.Name ?? "";
                const string Prefix = "M_LjubljanaCity_";
                if (!material.StartsWith(Prefix, StringComparison.Ordinal)) throw new InvalidDataException("Unexpected Environment material: " + material);
                string slot = material[Prefix.Length..];
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
                var uv0 = primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
                var uv1 = primitive.GetVertexAccessor("TEXCOORD_1").AsVector2Array();
                var colours = primitive.GetVertexAccessor("COLOR_0").AsVector4Array();
                // Blender's UVs reach the GLB as (u, 1 - v) (the glTF exporter's flip): decode both sets.
                V Vertex(int i)
                {
                    var p = positions[i];
                    if (!Kn5.Finite(p) || !Kn5.Finite(normals[i])) throw new InvalidDataException("Nonfinite Environment vertex.");
                    float s = uv0[i].X, l = 1 - uv0[i].Y, hw = uv1[i].X, code = 1 - uv1[i].Y;
                    var wear = slot == "Road" ? Wear(s) : Vector4.Zero;
                    return new(p, normals[i], s, l, hw, code, colours[i].X, l - (wear.Y - .5f) * LineRange, wear.Z, wear.X);
                }
                foreach (var (ia, ib, ic) in primitive.GetTriangleIndices())
                {
                    var corners = new List<V> { Vertex(ia), Vertex(ib), Vertex(ic) };
                    var face = Vector3.Cross(corners[1].P - corners[0].P, corners[2].P - corners[0].P);
                    if (face.LengthSquared() < 1e-12f) continue;
                    face = Vector3.Normalize(face);
                    Func<V, Vector2> world(float m) => v => World(v.P, face, m);
                    switch (slot)
                    {
                        case "Road":
                            roadTriangles++;
                            if (corners.Any(c => c.Hw > 90)) { pads++; asphaltSurface.Polygon(corners, world(asphaltMetres)); break; }
                            float side = corners.Average(c => c.L) >= 0 ? 1 : -1;
                            float Inside(V v) => v.Hw - side * v.L;
                            if (corners.Max(c => -Inside(c)) > .01f)
                            {
                                // Edge strip out to the barrier: granite kerb band, then the shoulder.
                                strips++;
                                kerb.Polygon(Clip(corners, v => -Inside(v), KerbBand, false), v => new Vector2(v.S, v.L) / kerbMetres);
                                shoulder.Polygon(Clip(corners, v => -Inside(v), KerbBand, true), world(asphaltMetres));
                                break;
                            }
                            ribbon++;
                            foreach (var c in corners) if (MathF.Abs(c.L) < .01f) centre.TryAdd((int)MathF.Round(c.S), (c.P, c.Code, c.Setts, c.Skid));
                            asphaltSurface.Polygon(Clip(corners, v => v.Setts, .5f, false), world(asphaltMetres));
                            roadSetts.Polygon(Clip(corners, v => v.Setts, .5f, true), v => new Vector2(v.L, v.S) / settsMetres);
                            RoadDecals(corners, Inside, world(asphaltMetres));
                            break;
                        case "Barrier":
                            barrier.Polygon(corners, v => new((v.P.X + v.P.Z) / 6, -v.P.Y)); break;
                        case "Water": river.Polygon(corners, world(4)); break;
                        case "Steel": steel.Polygon(corners, world(1)); break;
                        case "StartLamp": lamp.Polygon(corners, v => new(v.S, .5f)); break;
                        default:
                            if (!ground.TryGetValue(slot, out var surface)) throw new InvalidDataException("Unmapped Environment material: " + material);
                            surface.Polygon(corners, world(metres[Ground.Single(g => g.Slot == slot).Set])); break;
                    }
                }
            }
        }

        void RoadDecals(List<V> corners, Func<V, float> inside, Func<V, Vector2> paintUV)
        {
            // Repairs where Repair_BM has any (1 m cells over the triangle's route bounds).
            float s0 = corners.Min(c => c.S), s1 = corners.Max(c => c.S), l0 = corners.Min(c => c.L), l1 = corners.Max(c => c.L);
            bool covered = false;
            for (int s = (int)MathF.Floor(s0); s <= (int)MathF.Floor(s1) && !covered; s++)
                for (int l = (int)MathF.Floor(MathF.Max(l0, -RepairAcross / 2)); l <= (int)MathF.Floor(MathF.Min(l1, RepairAcross / 2 - .001f)) && !covered; l++)
                    covered = repairCover[((s % (int)RepairAlong) + (int)RepairAlong) % (int)RepairAlong, l + (int)RepairAcross / 2];
            if (covered) repair.Polygon(Band(corners, v => v.L, -RepairAcross / 2, RepairAcross / 2), v => new(v.S / RepairAlong, (v.L + RepairAcross / 2) / RepairAcross), v => Alpha(1 - .7f * v.Setts), DecalLift);

            // Paint: per-triangle mode from its corners (a crossing's rows all carry +10).
            int mode = corners.Min(c => (int)MathF.Floor(c.Code + .25f) % 10);
            bool zebra = corners.All(c => c.Code + .25f >= 10 && c.Code <= 20.25f);
            float lift = DecalLift + LayerStep;
            if (mode >= 1) paintSurface.Polygon(Band(corners, inside, .30f, .45f), paintUV, v => Alpha(1), lift);
            if (mode == 2 && !zebra)
            {
                var centre = Band(corners, v => v.L, -.065f, .065f);
                for (int k = (int)MathF.Floor(s0 / 9); k <= (int)MathF.Floor(s1 / 9) && centre.Count >= 3; k++)
                    paintSurface.Polygon(Band(centre, v => v.S, 9 * k, 9 * k + 3), paintUV, v => Alpha(1), lift);
            }
            if (zebra)
            {
                var crossing = Clip(corners, inside, .6f, true);
                for (int k = (int)MathF.Floor(l0); k <= (int)MathF.Floor(l1) && crossing.Count >= 3; k++)
                    paintSurface.Polygon(Band(crossing, v => v.L, k, k + .5f), paintUV, v => Alpha(1), lift);
            }

            // The race's rubber, braking haze and skid marks along the racing line.
            if (corners.Max(c => c.Rubber) > .004f)
                rubber.Polygon(Band(corners, v => v.W, -RubberReach, RubberReach), v => new((v.W + RubberReach) / (2 * RubberReach), v.S / 8), v => Alpha(v.Rubber), DecalLift + 2 * LayerStep);
            if (corners.Max(c => c.Skid) > .004f)
            {
                haze.Polygon(Band(corners, v => v.W, -HazeReach, HazeReach), v => new((v.W + HazeReach) / (2 * HazeReach), v.S / 8), v => Alpha(v.Skid), DecalLift + 3 * LayerStep);
                skid.Polygon(Band(corners, v => v.W, -SkidAcross / 2, SkidAcross / 2), v => new(v.S / SkidAlong, v.W / SkidAcross + .5f), v => Alpha(2.2f * v.Skid * .95f), DecalLift + 4 * LayerStep);
            }

            // Finish line across the start (stations past half a lap count back from it).
            if (s0 < FinishAlong || s1 > lap - FinishAlong)
            {
                float Start(V v) => v.S > lap / 2 ? v.S - lap : v.S;
                var line = Band(Band(corners, Start, -FinishAlong / 2, FinishAlong / 2), v => v.L, -FinishAcross / 2, FinishAcross / 2);
                finish.Polygon(line, v => new((v.L + FinishAcross / 2) / FinishAcross, (Start(v) + FinishAlong / 2) / FinishAlong), v => Alpha(1), DecalLift + 5 * LayerStep);
            }
        }

        // Opaque first; decals in blend order; then the city art (GoRacerArt).
        var surfaces = new List<Surface> { asphaltSurface, shoulder, roadSetts, kerb };
        surfaces.AddRange(ground.Values); surfaces.AddRange([barrier, steel, river, lamp, repair, paintSurface, rubber, haze, skid, finish]);
        foreach (var surface in surfaces) report[surface.Material.Name] = surface.Triangles;
        if (paintSurface.Triangles == 0 || finish.Triangles == 0 || asphaltSurface.Triangles == 0) throw new InvalidDataException("GoRacer road visuals came out empty.");
        var (artSurfaces, artReport) = GoRacerArt.Read(new(input, track, metres, Png, Store));
        surfaces.AddRange(artSurfaces);
        if (planFolder is not null)
        {
            var stations = centre.OrderBy(c => c.Key).ToArray();
            var views = new List<View> { Plan("start", stations.First(c => c.Key == 0).Value.P) };
            if (stations.FirstOrDefault(c => c.Value.Code >= 9.75f) is { Value.P: var crossing } && crossing != default) views.Add(Plan("crossing", crossing));
            if (stations.FirstOrDefault(c => c.Value.Setts >= .99f) is { Value.P: var setts } && setts != default) views.Add(Plan("setts", setts));
            views.Add(Plan("braking", stations.MaxBy(c => c.Value.Skid).Value.P));
            // The art: the whole city from above, and both sides of the road at four stations.
            var points = stations.Select(c => c.Value.P).ToArray();
            views.Add(Plan("city", points.Aggregate(Vector3.Zero, (a, p) => a + p) / points.Length, 1.6f));
            for (int k = 0; k < 4; k++)
            {
                int at = k * points.Length / 4 + points.Length / 8;
                var road = points[at]; var along = points[(at + 5) % points.Length] - points[(at + points.Length - 5) % points.Length];
                var side = Vector3.Normalize(new Vector3(-along.Z, 0, along.X));
                views.Add(Elevation($"side{k}a", road, side)); views.Add(Elevation($"side{k}b", road, -side));
            }
            PlanPreview(planFolder, surfaces, texels, views);
        }
        // GoRacer brings no ambient occlusion: bake sky visibility over the whole scenery (SkyVisibility).
        Console.WriteLine("Baking sky visibility...");
        var (meshes, skyReport) = SkyVisibility.Bake(surfaces.SelectMany(surface => Meshes(surface, source.Origin)).ToList());
        source.Visuals.AddRange(meshes);
        return new
        {
            Source = "Environment GLB (GoRacer textured materials, ljubljana_city_materials.py)",
            Road = new { Triangles = roadTriangles, Ribbon = ribbon, EdgeStrips = strips, EscapeRoadPads = pads },
            TrianglesByMaterial = report, Art = artReport, SkyVisibility = skyReport, Textures = textures,
            LeftOut = new[] { "macro tone noise", "lane polish", "edge grime", "wheelspin marks", "normal and roughness maps", "wet weather", "night light pools", "start lamp light" },
        };
    }

    // A diagnostic orthographic view: geometry in front of the camera plane (along Forward),
    // projected on Right and Up about Centre, Pixel metres per pixel.
    readonly record struct View(string Name, Vector3 Centre, Vector3 Camera, Vector3 Forward, Vector3 Right, Vector3 Up, float Pixel);
    static View Plan(string name, Vector3 centre, float pixel = .04f) => new(name, centre, centre + Vector3.UnitY * 1000, -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, pixel);
    // From the road centre looking out along side, centred 9 m up.
    static View Elevation(string name, Vector3 road, Vector3 side) => new(name, road + Vector3.UnitY * 9, road, side, Vector3.Cross(side, Vector3.UnitY), Vector3.UnitY, .04f);

    // Diagnostic views, 1000 pixels square, from the source texels before compression: opaque and
    // alpha-tested surfaces by depth (the nearest wins; cutouts where alpha >= 0.5), then decals
    // blended in order with texture alpha x vertex alpha; unlit, with each material's brightness and
    // baked ambient. Plan views keep north (+Z) up.
    static void PlanPreview(string folder, IReadOnlyList<Surface> surfaces, Dictionary<string, (int Width, int Height, Rgba32[] Pixels)> texels, IEnumerable<View> views)
    {
        const int Size = 1000;
        Directory.CreateDirectory(folder);
        foreach (var view in views)
        {
            string name = view.Name; float Pixel = view.Pixel;
            var colour = new Vector3[Size * Size]; var height = new float[Size * Size]; Array.Fill(height, float.NegativeInfinity);
            foreach (var surface in surfaces)
            {
                var (w, h, pixels) = texels[surface.Material.Textures["txDiffuse"]];
                bool cutout = TrackVisuals.IsAlphaTested(surface.Material), decal = !cutout && !TrackVisuals.IsOpaque(surface.Material);
                float gain = TrackVisuals.Brightness(surface.Material);
                for (int t = 0; t + 2 < surface.Corners.Count; t += 3)
                {
                    var a = surface.Corners[t]; var b = surface.Corners[t + 1]; var c = surface.Corners[t + 2];
                    // Height here is nearness: minus the distance in front of the camera plane.
                    float Near(Vector3 p) => -Vector3.Dot(p - view.Camera, view.Forward);
                    if (Near(a.P) > 0 || Near(b.P) > 0 || Near(c.P) > 0) continue;
                    Vector2 Px(Vector3 p) => new(Vector3.Dot(p - view.Centre, view.Right) / Pixel + Size / 2f, Vector3.Dot(p - view.Centre, view.Up) / Pixel + Size / 2f);
                    Vector2 pa = Px(a.P), pb = Px(b.P), pc = Px(c.P);
                    float area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y);
                    if (MathF.Abs(area) < 1e-6f) continue;
                    int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.X, MathF.Min(pb.X, pc.X)))), x1 = Math.Min(Size - 1, (int)MathF.Ceiling(MathF.Max(pa.X, MathF.Max(pb.X, pc.X))));
                    int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y)))), y1 = Math.Min(Size - 1, (int)MathF.Ceiling(MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y))));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            var q = new Vector2(x + .5f, y + .5f);
                            float u = ((pb.X - q.X) * (pc.Y - q.Y) - (pc.X - q.X) * (pb.Y - q.Y)) / area, v = ((pc.X - q.X) * (pa.Y - q.Y) - (pa.X - q.X) * (pc.Y - q.Y)) / area, k = 1 - u - v;
                            if (u < 0 || v < 0 || k < 0) continue;
                            float y3 = u * Near(a.P) + v * Near(b.P) + k * Near(c.P); int at = y * Size + x;
                            var uv = u * a.UV + v * b.UV + k * c.UV;
                            int tx = (int)((uv.X - MathF.Floor(uv.X)) * w) % w, ty = (int)((uv.Y - MathF.Floor(uv.Y)) * h) % h;
                            var texel = pixels[ty * w + tx]; var rgb = new Vector3(texel.R, texel.G, texel.B) / 255;
                            if (cutout)
                            {
                                // Shader-side vertex colour (g, r, a, b): RGB scales, alpha multiplies.
                                var vc = u * a.Colour + v * b.Colour + k * c.Colour;
                                if (y3 < height[at] || texel.A / 255f * vc.Z < .5f) continue;
                                height[at] = y3; colour[at] = Vector3.Min(Vector3.One, rgb * new Vector3(vc.Y, vc.X, vc.W));
                            }
                            else if (!decal)
                            {
                                if (y3 < height[at]) continue;
                                height[at] = y3; colour[at] = Vector3.Min(Vector3.One, rgb * gain * (u * a.Ambient + v * b.Ambient + k * c.Ambient));
                            }
                            else
                            {
                                if (y3 < height[at] - .05f) continue;
                                // Vertex colour is shader-side (g, r, a, b) as written: alpha is Z.
                                float alpha = texel.A / 255f * (u * a.Colour.Z + v * b.Colour.Z + k * c.Colour.Z);
                                colour[at] = Vector3.Lerp(colour[at], rgb, Math.Clamp(alpha, 0, 1));
                            }
                        }
                }
            }
            using var image = new Image<Rgba32>(Size, Size);
            image.ProcessPixelRows(rows =>
            {
                // North (+Z) up.
                for (int y = 0; y < Size; y++) { var row = rows.GetRowSpan(Size - 1 - y); for (int x = 0; x < Size; x++) { var c = colour[y * Size + x] * 255; row[x] = new(Byte(c.X), Byte(c.Y), Byte(c.Z), 255); } }
            });
            image.SaveAsPng(Path.Combine(folder, $"plan-{name}.png"));
        }
    }

    // Triangles cut into cell-sized meshes under the 16-bit vertex limit, welded, with tangents.
    internal static IEnumerable<Mesh> Meshes(Surface surface, Vector3 origin)
    {
        var cells = new SortedDictionary<(int X, int Z), List<int>>();
        for (int t = 0; t < surface.Corners.Count / 3; t++)
        {
            var centre = (surface.Corners[3 * t].P + surface.Corners[3 * t + 1].P + surface.Corners[3 * t + 2].P) / 3;
            var key = ((int)MathF.Floor(centre.X / Cell), (int)MathF.Floor(centre.Z / Cell));
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
            list.Add(t);
        }
        bool coloured = !TrackVisuals.IsOpaque(surface.Material);
        int part = 0;
        foreach (var triangles in cells.Values)
        {
            var map = new Dictionary<(Vector3, Vector3, Vector2, Vector4, float), ushort>();
            var positions = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var colours = new List<Vector4>(); var ambient = new List<float>(); var indices = new List<ushort>();
            Mesh Flush()
            {
                var p = positions.Select(x => x - origin).ToArray(); var n = normals.ToArray(); var uv = uvs.ToArray(); var ix = indices.ToArray();
                var mesh = new Mesh($"{surface.Material.Name}_{part++}", surface.Material, false, p, n, uv, Tangents(p, n, uv, ix), ix)
                    { Colors = coloured ? colours.ToArray() : null, Ambient = ambient.Any(a => a < 1) ? ambient.ToArray() : null };
                map.Clear(); positions.Clear(); normals.Clear(); uvs.Clear(); colours.Clear(); ambient.Clear(); indices.Clear();
                return mesh;
            }
            foreach (int t in triangles)
            {
                if (positions.Count + 3 > ushort.MaxValue) yield return Flush();
                for (int k = 0; k < 3; k++)
                {
                    var c = surface.Corners[3 * t + k];
                    if (!map.TryGetValue(c, out var index))
                    {
                        map[c] = index = (ushort)positions.Count;
                        positions.Add(c.P); normals.Add(c.N); uvs.Add(c.UV); colours.Add(c.Colour); ambient.Add(c.Ambient);
                    }
                    indices.Add(index);
                }
            }
            if (indices.Count > 0) yield return Flush();
        }
    }

    // Per-vertex tangents along +U, orthogonal to the normal.
    static Vector3[] Tangents(Vector3[] p, Vector3[] n, Vector2[] uv, ushort[] indices)
    {
        var sum = new Vector3[p.Length];
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vector3 e1 = p[b] - p[a], e2 = p[c] - p[a]; Vector2 d1 = uv[b] - uv[a], d2 = uv[c] - uv[a];
            float r = d1.X * d2.Y - d2.X * d1.Y;
            if (MathF.Abs(r) < 1e-12f) continue;
            var t = (e1 * d2.Y - e2 * d1.Y) / r;
            sum[a] += t; sum[b] += t; sum[c] += t;
        }
        var tangents = new Vector3[p.Length];
        for (int i = 0; i < p.Length; i++)
        {
            var t = sum[i] - n[i] * Vector3.Dot(n[i], sum[i]);
            if (t.LengthSquared() < 1e-12f) t = Vector3.Cross(n[i], MathF.Abs(n[i].Y) < .9f ? Vector3.UnitY : Vector3.UnitX);
            tangents[i] = Vector3.Normalize(t);
        }
        return tangents;
    }

    static float SmoothStep(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
    static Vector3 Gamma(Vector3 linear) => new(MathF.Pow(Math.Max(0, linear.X), 1 / 2.2f), MathF.Pow(Math.Max(0, linear.Y), 1 / 2.2f), MathF.Pow(Math.Max(0, linear.Z), 1 / 2.2f));
    static float Linear(byte srgb) => MathF.Pow(srgb / 255f, 2.2f);
    static Vector3 Linear(Vector3 srgb) => new(MathF.Pow(srgb.X / 255f, 2.2f), MathF.Pow(srgb.Y / 255f, 2.2f), MathF.Pow(srgb.Z / 255f, 2.2f));
    static Vector3 LinearMean(Image<Rgba32> image)
    {
        var sum = Vector3.Zero; long count = 0;
        image.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < rows.Height; y++) foreach (var p in rows.GetRowSpan(y)) { sum += new Vector3(Linear(p.R), Linear(p.G), Linear(p.B)); count++; }
        });
        return sum / count;
    }
    // Tiling value noise in [0, 1): periods px, py lattice cells over the unit square.
    static float Noise(float x, float y, int px, int py)
    {
        static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return (h ^ (h >> 16)) / 4294967296f; }
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y); float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float H(int i, int j) => Hash(((x0 + i) % px + px) % px, ((y0 + j) % py + py) % py);
        return float.Lerp(float.Lerp(H(0, 0), H(1, 0), fx), float.Lerp(H(0, 1), H(1, 1), fx), fy);
    }
}
