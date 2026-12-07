// GoRacer city art (GoRacer is the author's own game): the art.json instances of the Art GLBs
// (building blocks, the facade kit, landmarks, bridges, trees, street furniture and race dressing),
// baked into the scenery. GoRacer shades them procedurally in Unreal (Content/Python/
// ljubljana_city_materials.py, art()); GRID 2's terrain and cutout shaders take one texture per
// material, so each slot's texture is prepared here the way GoRacer's shader colours it:
//   metric surfaces: the slot's photo set at UV0 metres / textures.json metres, times its colour;
//   per-building tints (the kit's instance tint, the massing's vertex tint) quantised to a small
//     palette, one texture per palette colour; the kit's cavity (COLOR_0.r) becomes baked ambient;
//   atlases (glass, shopfronts, signs, plates, road signs, race boards): UV0 0..1 moved into the
//     cell the instance variant picks, as the shader does;
//   flags: their vertex colour, through a palette texture.
// Placement: Unreal cm (x, y, z, yaw, scale) read as GLB (x, z, y) / 100 with yaw about +Y negated
// (GoRacerPort's convention; kit modules then sit on their block walls within 2-13 mm), Unreal
// scale (x, y, z) on GLB (x, z, y). Detail: tier 0 (blocks, landmarks) always at LOD0; the rest
// by distance from the driving line (LOD0 within NearMetres, LOD1 within MidMetres, LOD2 beyond)
// and none past GoRacer's own cull distance.
// Left out: the Tripo props (their textures are not in the snapshot), the crowd, pigeons, the
// funicular cabin and fountain water (animated), night emission, normal and roughness maps, wind.
using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using ModelRoot = SharpGLTF.Schema2.ModelRoot;

namespace GRID2VR.Tracks;

internal static class GoRacerArt
{
    const float NearMetres = 40, MidMetres = 120;
    // GRID 2 lights GoRacer's albedo brighter than its Unreal exposure: the ground's stock calibration
    // (GoRacerVisuals) took pavement, stone, setts, kerb and woods to 0.70-0.82 of their sRGB means
    // (mean 0.75); art albedo takes the same factor.
    const float ArtGain = .75f;
    // In game (visual-03 desktop lap, 2026-12-05) the plaster and limestone walls still read pale at
    // that gain (texture means 142-151 sRGB). The wall slots take a stock target instead, like the
    // ground's stone (118): the slot's mean building is scaled to it and every palette colour with it,
    // so buildings keep their differences.
    const float WallTarget = 118, TrimTarget = 124;
    // Per-building tints: every palette colour is a material, and so a draw in every tile it reaches.
    // 24/16 colours made 1,787 draws and left the VR race CPU-bound at 14.3 ms; 8 made 1,267 and
    // 12.9 ms (visual-03/04, 2026-12-05; Misty Loch 11.8 ms), the tinted walls 778 of them. Slots that
    // draw with the same texture share one palette (Group), and palettes are as small as their spread
    // of tints allows (Colours). The texture size of each tinted copy:
    const int TintedSize = 512;
    // Landmark textures TrinityDot made for this conversion (ProJict, 2026-12-05: iztok found the
    // landmarks flat in VR), pinned in the source snapshot next to GoRacer's own (AddedTextures):
    // RGB albedo without height, tile size in metres.
    static readonly Dictionary<string, float> AddedSets = new(StringComparer.Ordinal) { ["LmPlaster"] = 4, ["LmAshlar"] = 2, ["LmCopper"] = 2, ["LmLeaded"] = 1 };
    // Plain colours and flags share one material: a palette texture, one cell per colour.
    static readonly Slot PlainSlot = new(Look.Plain, Specular: 20);
    static readonly Vector3 DefaultTint = new(.8f, .78f, .72f);
    // Families not baked, by prefix.
    static readonly string[] Skipped = ["Crowd", "Pigeon", "FunicularCabin", "FountainWater"];

    enum Look { Metric, Direct, Plain, Palette, Fence }
    enum Tint { None, Instance, Vertex, Facade, Wood, Spandrel, Leaves }
    delegate Vector2 Cell(Vector2 uv, float variant);
    sealed record Slot(Look Look, string Set = "", Tint Tint = Tint.None, float Mix = 1, Vector3? Colour = null, float Cavity = 0,
        bool Cutout = false, bool TwoSided = false, byte Specular = 0, Cell? Atlas = null, Func<Vector3, float, Vector3>? Texel = null, float Target = 0,
        string? Group = null, int Colours = 0);

    // Block massing (Mass* slots) stands in for the facade kit and lies 1-13 mm in front of or behind it:
    // HiddenLayerClip cuts it wherever another surface lies within the gap either way.
    internal static bool Yields(Mesh mesh) => mesh.Material.Name.StartsWith("LjubljanaCity_Art_Mass", StringComparison.Ordinal);
    // Art panels close in front of another art or barrier face draw with a depth offset (TrackVisuals.FrontLayer).
    internal static bool FrontLayer(Material material) => material.Name.StartsWith("LjubljanaCity_Art_", StringComparison.Ordinal);

    static float Sat(float x) => Math.Clamp(x, 0, 1);
    // kit_atlas(): Interior and Shopfront 4 x 2 cells; Signs one column of 16 boards.
    static readonly Cell Interior = (u, v) => { float c = MathF.Min(MathF.Floor(Sat(v) * 8), 7); return new((c % 4 + Sat(u.X)) / 4, (MathF.Floor(c / 4) + Sat(u.Y)) / 2); };
    static readonly Cell Signs = (u, v) => { float c = MathF.Floor(Sat(v) * 8), alt = MathF.Floor(Sat(v) * 16) % 2; return new(Sat(u.X), (MathF.Min(c + 8 * alt, 15) + Sat(u.Y)) / 16); };
    static readonly Cell Plates = (u, v) => { float c = MathF.Min(MathF.Floor(Sat(v) * 32), 31); return new((c % 2 + Sat(u.X)) / 2, (MathF.Floor(c / 2) + Sat(u.Y)) / 16); };
    static readonly Cell RoadSigns = (u, v) => { float c = MathF.Min(MathF.Floor(Sat(v) * 16), 15); return new((c % 4 + Sat(u.X)) / 4, (MathF.Floor(c / 4) + Sat(u.Y)) / 4); };
    static readonly Cell Markers = (u, v) => new((MathF.Min(MathF.Floor(Sat(v) * 4), 3) + Sat(u.X)) / 4, .25f + Sat(u.Y) * .25f);
    static readonly Cell Chevrons = (u, v) => new((MathF.Min(MathF.Floor(Sat(v) * 2), 1) + Sat(u.X)) / 2, .5f + Sat(u.Y) * .25f);

    // Roofs are single-sided in GoRacer too, so from the street an overhanging eave showed its culled
    // underside as a band of sky between wall and roof (iztok's VR lap, 2026-12-05); here they are
    // drawn from both sides (about 10,000 triangles more), as is the start gantry's banner.
    // art(), furniture(), event_kit(): GLB slot (minus M_LjubljanaCity_) -> how it is drawn. Specular
    // is the GRID 2 terrain mask (stock: concrete 7-12, tarmac 10-35). Kit slots come before the
    // massing so that, where a facade module lies on its block wall, the wall is the copy dropped
    // (TrackVisuals.DropHiddenLayers keeps the lower build index).
    static readonly (string Name, Slot Slot)[] Slots =
    [
        ("KitPlaster", new(Look.Metric, "Plaster", Tint.Instance, Cavity: .55f, Specular: 8, Target: WallTarget, Group: "Plaster", Colours: 8)),
        ("KitRustic", new(Look.Metric, "Rustic", Tint.Instance, Cavity: .55f, Specular: 8, Target: WallTarget, Colours: 4)),
        ("KitTrim", new(Look.Metric, "Limestone", Tint.Instance, .3f, Cavity: .55f, Specular: 10, Target: TrimTarget, Group: "Limestone", Colours: 6)),
        ("KitGranite", new(Look.Metric, "Granite", Cavity: .55f, Specular: 10)),
        ("KitRoofTiles", new(Look.Metric, "RoofTiles", Cavity: .55f, Specular: 6, TwoSided: true)),
        ("KitWood", new(Look.Metric, "Wood", Tint.Wood, Cavity: .6f, Specular: 10)),
        ("KitSpandrel", new(Look.Metric, "Plaster", Tint.Spandrel, Cavity: .55f, Specular: 8)),
        ("KitSteel", new(Look.Plain, Colour: new(.05f, .052f, .055f), Specular: 30)),
        // Glass and shop windows: B x .42, shops with their daylight glow (B x A x .35) as albedo.
        ("KitGlass", new(Look.Direct, "Interior_BA", Colour: new(.42f), Specular: 40, Atlas: Interior)),
        ("KitShop", new(Look.Direct, "Shopfront_BA", Specular: 40, Atlas: Interior, Texel: (b, a) => b * (.42f + .35f * a))),
        ("KitSign", new(Look.Direct, "Signs_BA", Specular: 10, Atlas: Signs)),
        ("KitPlate", new(Look.Direct, "Plates_BA", Specular: 10, Atlas: Plates)),
        ("KitIron", new(Look.Direct, "Iron_BA", Cutout: true, TwoSided: true)),
        ("KitNeon", new(Look.Direct, "Neon_BA", Colour: new(.4f), Cutout: true)),
        ("MassWall", new(Look.Direct, "FarFacade_BA", Tint.Facade, Specular: 8, Colours: 4)),
        ("MassGable", new(Look.Metric, "Plaster", Tint.Vertex, Specular: 8, Target: WallTarget, Group: "Plaster")),
        ("MassTiles", new(Look.Metric, "RoofTiles", Specular: 6, TwoSided: true)),
        ("MassZinc", new(Look.Metric, "Zinc", Specular: 20, TwoSided: true)),
        ("MassFlat", new(Look.Metric, "Asphalt", Colour: new(1.9f, 1.85f, 1.8f), Specular: 10, TwoSided: true)),
        // Landmark plaster walls (MassGable in the SM_LjubljanaCity_Lm* GLBs), stone, copper and church
        // windows (LmGlass arched windows) take TrinityDot's textures (AddedSets).
        ("LmGable", new(Look.Metric, "LmPlaster", Tint.Vertex, Specular: 8, Target: WallTarget, Colours: 6)),
        // The modelled churches (LandmarkModels): walls in their own colour (Franciscan pink, cathedral
        // ochre), white pilasters and mouldings, granite plinths and steps.
        ("LmRender", new(Look.Metric, "LmPlaster", Tint.Vertex, Colour: new(1.25f), Specular: 8, Colours: 2)),
        ("LmTrim", new(Look.Metric, "LmPlaster", Colour: new(1.15f, 1.13f, 1.08f), Specular: 10)),
        ("LmSteps", new(Look.Metric, "Granite", Colour: new(.8f), Specular: 10)),
        ("LmStone", new(Look.Metric, "LmAshlar", Tint.Vertex, .85f, Specular: 10, Target: TrimTarget, Colours: 4)),
        ("LmCopper", new(Look.Metric, "LmCopper", Specular: 20, TwoSided: true)),
        ("LmGlass", new(Look.Plain, Colour: new(.035f, .045f, .055f), Specular: 40)),
        ("LmLeaded", new(Look.Metric, "LmLeaded", Specular: 40)),
        ("LmDark", new(Look.Metric, "Granite", Colour: new(.32f, .31f, .3f), Specular: 10)),
        ("LmFlag", new(Look.Palette, TwoSided: true)),
        ("LmAshlar", new(Look.Metric, "Ashlar", Tint.Vertex, .55f, Specular: 10, Colours: 3)),
        ("LmAsphalt", new(Look.Metric, "AsphaltScan", Colour: new(.92f), Specular: 20)),
        ("LmGlobe", new(Look.Plain, Colour: new(.86f, .85f, .82f), Specular: 20)),
        ("LmInscription", new(Look.Direct, "Inscription_BA", Cutout: true)),
        ("PlantBark", new(Look.Metric, "Bark", Colour: new(.62f, .58f, .52f))),
        ("PlantBirch", new(Look.Metric, "Bark", Colour: new(1.55f, 1.52f, 1.45f))),
        ("PlantLeaves", new(Look.Direct, "Foliage_BA", Tint.Leaves, Cutout: true)),
        ("HillCanopy", new(Look.Direct, "Canopy_BH", Colour: new(1.05f))),
        ("FurnGalv", new(Look.Plain, Colour: new(.46f, .47f, .48f), Specular: 30)),
        ("FurnTyre", new(Look.Plain, Colour: new(.018f, .018f, .02f), Specular: 4)),
        ("FurnLens", new(Look.Plain, Colour: new(.03f), Specular: 40)),
        ("FurnRoadSign", new(Look.Direct, "RoadSigns_BA", Cutout: true, Atlas: RoadSigns)),
        ("FurnRoadSignBack", new(Look.Direct, "RoadSigns_BA", Cutout: true, Atlas: RoadSigns, Texel: (_, _) => new(.32f, .33f, .34f))),
        ("FurnMarker", new(Look.Direct, "RaceBoards_BA", Specular: 10, Atlas: Markers)),
        ("FurnChevron", new(Look.Direct, "RaceBoards_BA", Specular: 10, Atlas: Chevrons)),
        ("FurnBanner", new(Look.Direct, "RaceBoards_BA", Specular: 10, TwoSided: true)),
        ("FurnFence", new(Look.Fence, Cutout: true, TwoSided: true)),
        ("EvPrint", new(Look.Direct, "EventKit_BA", Specular: 10)),
        ("EvFlag", new(Look.Direct, "EventKit_BA", TwoSided: true)),
        ("EvScreen", new(Look.Plain, Colour: new(.015f, .015f, .018f), Specular: 40)),
    ];
    // kit_wood(): one paint per building from the variant; kit_spandrel(): one of six muted colours
    // from a hash of the building's tint.
    static readonly Vector3[] WoodPaint = [new(.05f, .13f, .07f), new(.2f, .035f, .03f), new(.035f, .05f, .12f), new(.62f, .56f, .42f), new(.16f, .085f, .045f), new(.32f, .33f, .33f)];
    static readonly Vector3[] SpandrelPaint = [new(.42f, .13f, .07f), new(.5f, .33f, .1f), new(.06f, .24f, .26f), new(.11f, .16f, .28f), new(.24f, .27f, .12f), new(.34f, .07f, .05f)];
    static int WoodIndex(float variant) => Math.Clamp((int)MathF.Floor(Frac(variant * 5.37f) * 6), 0, 5);
    static int SpandrelIndex(Vector3 tint) => Math.Clamp((int)MathF.Floor(Frac(Vector3.Dot(tint, new(12.9898f, 78.233f, 37.719f)) * 43.758f) * 6), 0, 5);
    static float Frac(float x) => x - MathF.Floor(x);

    sealed record Primitive(string Slot, Vector3[] P, Vector3[] N, Vector2[]? UV, Vector4[]? C, int[] Indices);
    sealed record Placement(string Family, string Mesh, int Tier, Matrix4x4 World, Matrix4x4 Turn, Vector3 Scale, Vector3 Tint, float Variant, float Random);

    internal sealed record Context(Func<string, string> Input, string Track, Dictionary<string, float> Metres,
        Func<string, Image<Rgba32>> Png, Action<string, Image<Rgba32>, bool> Store);

    // The art's surfaces in draw order (kit before massing) and the report.
    internal static (List<GoRacerVisuals.Surface> Surfaces, object Report) Read(Context context)
    {
        var (input, track, metres, png, store) = context;
        metres = new(metres, StringComparer.Ordinal);
        foreach (var (set, size) in AddedSets) metres.Add(set, size);
        using var art = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(input($"Content/TrackData/{track}.art.json")));
        // The driving line (centre waypoints) in the GLB plane, hashed in 20 m cells.
        using var trackJson = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(input($"Content/TrackData/{track}.track.json")));
        var line = trackJson.RootElement.GetProperty("waypoints").EnumerateArray().Select(p => new Vector2(p.GetProperty("x").GetSingle() / 100, p.GetProperty("y").GetSingle() / 100)).ToArray();
        var lineCells = line.GroupBy(p => ((int)MathF.Floor(p.X / 20), (int)MathF.Floor(p.Y / 20))).ToDictionary(g => g.Key, g => g.ToArray());
        float Distance(Vector2 p)
        {
            int cx = (int)MathF.Floor(p.X / 20), cz = (int)MathF.Floor(p.Y / 20); float best = float.MaxValue;
            for (int r = 0; r < 200; r++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                    for (int z = cz - r; z <= cz + r; z++)
                        if (Math.Max(Math.Abs(x - cx), Math.Abs(z - cz)) == r && lineCells.TryGetValue((x, z), out var points))
                            foreach (var q in points) best = MathF.Min(best, Vector2.Distance(p, q));
                if (best <= r * 20) break;
            }
            return best;
        }

        // GLB meshes, read once each.
        int archedWindows = 0;
        var landmarks = new SortedDictionary<string, object>(StringComparer.Ordinal);
        var meshes = new Dictionary<string, Primitive[]?>(StringComparer.Ordinal);
        Primitive[]? Load(string name)
        {
            if (meshes.TryGetValue(name, out var cached)) return cached;
            string relative = $"Content/SourceArt/GLB/Tracks/{track}/Art/{name}.glb";
            string path;
            try { path = input(relative); } catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return meshes[name] = null; }
            Files.NoLinks(path);
            var list = new List<Primitive>();
            foreach (var node in ModelRoot.Load(path).LogicalNodes.Where(n => n.Mesh is not null))
            {
                if (!node.WorldMatrix.IsIdentity) throw new InvalidDataException("Expected an identity node in art GLB " + name + ".");
                foreach (var primitive in node.Mesh.Primitives)
                {
                    const string Prefix = "M_LjubljanaCity_";
                    string material = primitive.Material?.Name ?? "";
                    if (!material.StartsWith(Prefix, StringComparison.Ordinal)) throw new InvalidDataException($"Unexpected art material {material} in {name}.");
                    var positions = primitive.GetVertexAccessor("POSITION")?.AsVector3Array().ToArray() ?? throw new InvalidDataException("Art GLB " + name + " has no positions.");
                    var normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array().ToArray() ?? throw new InvalidDataException("Art GLB " + name + " has no normals.");
                    var uv = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array().ToArray();
                    var colourAccessor = primitive.GetVertexAccessor("COLOR_0");
                    var colours = colourAccessor is null ? null : colourAccessor.Dimensions == SharpGLTF.Schema2.DimensionType.VEC3
                        ? colourAccessor.AsVector3Array().Select(c => new Vector4(c, 1)).ToArray() : colourAccessor.AsVector4Array().ToArray();
                    list.Add(new(material[Prefix.Length..], positions, normals, uv, colours, primitive.GetTriangleIndices().SelectMany(t => new[] { t.A, t.B, t.C }).ToArray()));
                }
            }
            // The two churches: the stand-in's triangles inside the site give way to the model.
            foreach (var site in LandmarkModels.Sites.Where(s => s.Tile == name))
            {
                int removed = 0;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var p = list[i]; var keep = new List<int>();
                    for (int t = 0; t < p.Indices.Length / 3; t++)
                    {
                        var centre = (p.P[p.Indices[3 * t]] + p.P[p.Indices[3 * t + 1]] + p.P[p.Indices[3 * t + 2]]) / 3;
                        if (LandmarkModels.Clears(site, centre)) removed++; else keep.Add(t);
                    }
                    if (keep.Count == p.Indices.Length / 3) continue;
                    list.RemoveAt(i);
                    if (keep.Count > 0) list.Insert(i, Subset(p, keep));
                }
                var parts = LandmarkModels.Build(site);
                foreach (var part in parts) list.Add(new(part.Slot, part.P, part.N, part.UV, part.C, part.Indices));
                landmarks[site.Name] = new { Tile = name, StandInTriangles = removed, Triangles = parts.Sum(p => p.Indices.Length / 3) };
            }
            // Landmarks: their plaster walls take the landmark plaster, not the block massing's.
            if (name.StartsWith("SM_LjubljanaCity_Lm", StringComparison.Ordinal))
                for (int i = 0; i < list.Count; i++) if (list[i].Slot == "MassGable") list[i] = list[i] with { Slot = "LmGable" };
            // Church windows take leaded glass; other LmGlass (hotel and tower glazing, bridge and race
            // glass) stays plain.
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].Slot == "LmGlass" && ArchedWindows(list[i]) is { Count: > 0 } arched)
                {
                    var glass = list[i]; var rest = Enumerable.Range(0, glass.Indices.Length / 3).Where(t => !arched.Contains(t)).ToList();
                    list.RemoveAt(i);
                    if (rest.Count > 0) list.Insert(i, Subset(glass, rest));
                    list.Add(Subset(glass, [.. arched.Order()]) with { Slot = "LmLeaded" });
                    archedWindows += arched.Count / 10;
                }
            return meshes[name] = [.. list];
        }

        // Placements, by GoRacer's tier, cull distance and the detail policy.
        var placements = new List<Placement>();
        var families = new SortedDictionary<string, int[]>(StringComparer.Ordinal); // kept LOD0, LOD1, LOD2, culled
        var skipped = new SortedDictionary<string, (int Instances, string Reason)>(StringComparer.Ordinal);
        foreach (var group in art.RootElement.GetProperty("groups").EnumerateArray())
        {
            string path = group.GetProperty("mesh").GetString()!; string mesh = path[(path.LastIndexOf('.') + 1)..];
            const string MeshPrefix = "SM_LjubljanaCity_";
            string family = mesh.StartsWith(MeshPrefix, StringComparison.Ordinal) ? mesh[MeshPrefix.Length..] : throw new InvalidDataException("Unexpected art mesh " + mesh + ".");
            int tier = group.GetProperty("tier").GetInt32(); float cull = group.GetProperty("cullMetres").GetSingle();
            var instances = group.GetProperty("instances").EnumerateArray().Select(i => i.EnumerateArray().Select(x => x.GetSingle()).ToArray()).ToArray();
            var lod0 = Load(mesh) ?? throw new InvalidDataException("Missing art GLB " + mesh + ".");
            string? reason = Skipped.FirstOrDefault(s => family.StartsWith(s, StringComparison.Ordinal)) is { } s ? "animated or crowd (" + s + ")" :
                lod0.Any(p => p.Slot.StartsWith("Prop_", StringComparison.Ordinal)) ? "Tripo prop: textures not in the snapshot" : null;
            if (reason is not null) { skipped[family] = ((skipped.TryGetValue(family, out var had) ? had.Instances : 0) + instances.Length, reason); continue; }
            if (!families.TryGetValue(family, out var counts)) families[family] = counts = new int[4];
            foreach (var v in instances)
            {
                if (v.Length is not (7 or 11) || v.Any(x => !float.IsFinite(x))) throw new InvalidDataException("Bad art instance in " + family + ".");
                var position = new Vector3(v[0], v[2], v[1]) / 100;
                int lod = 0;
                if (tier > 0)
                {
                    float d = Distance(new(position.X, position.Z));
                    if (cull > 0 && d > cull) { counts[3]++; continue; }
                    lod = d < NearMetres ? 0 : d < MidMetres ? 1 : 2;
                }
                string name = lod == 0 ? mesh : $"{mesh}_LOD{lod}";
                while (lod > 0 && Load(name) is null) name = --lod == 0 ? mesh : $"{mesh}_LOD{lod}";
                counts[lod]++;
                var scale = new Vector3(v[4], v[6], v[5]);
                if (scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0) throw new InvalidDataException("Non-positive art scale in " + family + ".");
                var turn = Matrix4x4.CreateRotationY(-v[3] * MathF.PI / 180);
                var world = Matrix4x4.CreateScale(scale) * turn * Matrix4x4.CreateTranslation(position);
                var tint = v.Length == 11 ? new Vector3(v[7], v[8], v[9]) : DefaultTint;
                placements.Add(new(family, name, tier, world, turn, scale, tint, v.Length == 11 ? v[10] : 0, Hash(position)));
            }
        }

        var slots = Slots.ToDictionary(s => s.Name, s => s.Slot, StringComparer.Ordinal);
        // A tinted slot's palette owner: the first slot of its group, whose texture the group shares.
        string Owner(string slotName) => slots[slotName].Group is { } group ? Slots.First(s => s.Slot.Group == group).Name : slotName;
        foreach (var (name, slot) in Slots)
        {
            var owner = slots[Owner(name)];
            if (slot.Tint is Tint.Instance or Tint.Vertex or Tint.Facade && owner.Colours <= 0) throw new InvalidDataException("No palette size for art slot " + name + ".");
            if (owner != slot && (owner.Look, owner.Set, owner.Colour, owner.Specular, owner.Target, owner.Cutout) != (slot.Look, slot.Set, slot.Colour, slot.Specular, slot.Target, slot.Cutout))
                throw new InvalidDataException($"Art slot {name} cannot share {Owner(name)}'s texture.");
        }
        foreach (var placement in placements)
            foreach (var primitive in Load(placement.Mesh)!)
                if (!slots.ContainsKey(primitive.Slot)) throw new InvalidDataException($"Unmapped art material M_LjubljanaCity_{primitive.Slot} in {placement.Mesh}.");

        // Per-building tints: the effective linear factor of every triangle, then a palette each.
        Vector3 Effective(Slot slot, Vector3 tint) => Vector3.Lerp(Vector3.One, tint, slot.Mix);
        var samples = new Dictionary<string, Dictionary<Vector3, double>>(StringComparer.Ordinal);
        void Sample(string slot, Vector3 tint, double weight)
        {
            if (!samples.TryGetValue(slot, out var bag)) samples[slot] = bag = [];
            var key = Quantise(tint); bag[key] = bag.GetValueOrDefault(key) + weight;
        }
        foreach (var placement in placements)
            foreach (var primitive in Load(placement.Mesh)!)
            {
                var slot = slots[primitive.Slot];
                if (slot.Tint == Tint.Instance) Sample(Owner(primitive.Slot), Effective(slot, placement.Tint), primitive.Indices.Length / 3);
                else if (slot.Tint is Tint.Vertex or Tint.Facade)
                    for (int t = 0; t < primitive.Indices.Length; t += 3) Sample(Owner(primitive.Slot), Effective(slot, VertexTint(primitive, t)), 1);
            }
        var palettes = samples.ToDictionary(p => p.Key, p => KMeans(p.Value, slots[p.Key].Colours), StringComparer.Ordinal);

        // Textures and materials, one surface per (slot, variant).
        var surfaces = new Dictionary<(string Slot, int Variant), GoRacerVisuals.Surface>();
        float artLinear = MathF.Pow(ArtGain, 2.2f);
        Material MaterialFor(string name, string texture, Slot slot) => slot.Cutout
            ? new(name, name, "ksPerPixelAT", 0, true, new(StringComparer.Ordinal) { ["txDiffuse"] = texture })
            : new(name, name, "ksPerPixel", 0, false, new(StringComparer.Ordinal) { ["txDiffuse"] = texture }) { Properties = { [TrackVisuals.SpecularProperty] = [slot.Specular] } };
        var plainColours = new List<Vector3>();
        GoRacerVisuals.Surface SurfaceFor(string slotName, int variant)
        {
            var slot = slots[slotName];
            if (slot.Look is Look.Plain or Look.Palette) (slotName, variant) = ("Plain", -1);
            if (surfaces.TryGetValue((slotName, variant), out var surface)) return surface;
            if (slotName == "Plain") return surfaces[(slotName, variant)] = new(MaterialFor("LjubljanaCity_Art_Plain", "art_plain", PlainSlot));
            string key = variant < 0 ? slotName : $"{slot.Group ?? slotName}_{variant:00}";
            string texture = "art_" + key.ToLowerInvariant();
            using (var image = Texture(slotName, variant)) store(texture, image, slot.Cutout);
            return surfaces[(slotName, variant)] = new(MaterialFor("LjubljanaCity_Art_" + key, texture, slot));
        }
        var baseImages = new Dictionary<(string, int), Image<Rgba32>>();
        Image<Rgba32> Base(string set, int size)
        {
            if (baseImages.TryGetValue((set, size), out var image)) return image;
            image = png(set);
            // Alpha is height or coverage here, not opacity: resample the channels independently.
            float f = size > 0 ? (float)size / Math.Max(image.Width, image.Height) : 1;
            if (f < 1) image.Mutate(x => x.Resize(new ResizeOptions { Size = new(Math.Max(1, (int)(image.Width * f)), Math.Max(1, (int)(image.Height * f))), PremultiplyAlpha = false, Sampler = KnownResamplers.Box }));
            return baseImages[(set, size)] = image;
        }
        // A target slot's linear scale: its mean palette colour on the slot texture, brought to the target.
        var targetScale = new SortedDictionary<string, float>(StringComparer.Ordinal);
        float TargetScale(string slotName, Slot slot, Image<Rgba32> source, Vector3 colour)
        {
            if (slot.Target <= 0) return 1;
            if (targetScale.TryGetValue(slotName, out var known)) return known;
            var palette = palettes[slotName]; var mean = Linearise(palette.Aggregate(Vector3.Zero, (a, g) => a + g) / palette.Length);
            double sum = 0; long count = 0;
            source.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                    foreach (var p in rows.GetRowSpan(y))
                    {
                        var c = new Vector3(ToLinear[p.R], ToLinear[p.G], ToLinear[p.B]) * colour * mean;
                        sum += ToSrgb(c.X) + ToSrgb(c.Y) + ToSrgb(c.Z); count += 3;
                    }
            });
            return targetScale[slotName] = MathF.Pow(slot.Target / (float)(sum / count), 2.2f);
        }
        Image<Rgba32> Texture(string slotName, int variant)
        {
            var slot = slots[slotName];
            Vector3 colour = (slot.Colour ?? Vector3.One) * artLinear;
            Vector3 tint = slot.Tint is Tint.Instance or Tint.Vertex ? Linearise(palettes[slotName][variant]) : Vector3.One;
            if (slot.Tint == Tint.Wood) colour *= WoodPaint[variant] * 1.25f;
            if (slot.Tint == Tint.Spandrel) { var c = SpandrelPaint[variant]; colour *= Vector3.Lerp(c, new Vector3(Vector3.Dot(c, new(.3f, .59f, .11f))), .35f) * 1.9f; }
            if (slot.Tint == Tint.Leaves) colour *= 1.2f;
            if (slot.Look == Look.Fence) return ChainLink(new Vector3(.5f, .51f, .52f) * artLinear);
            var facade = slot.Tint == Tint.Facade ? Linearise(palettes[slotName][variant]) * 1.08f : (Vector3?)null;
            var source = Base(slot.Set.EndsWith("_BA", StringComparison.Ordinal) || slot.Set.EndsWith("_BH", StringComparison.Ordinal) || AddedSets.ContainsKey(slot.Set) ? slot.Set : slot.Set + "_BH",
                variant >= 0 && slot.Tint is not (Tint.Wood or Tint.Spandrel or Tint.Leaves) ? TintedSize : 0);
            colour *= TargetScale(slotName, slot, source, colour);
            var image = source.Clone();
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                    foreach (ref var p in rows.GetRowSpan(y))
                    {
                        var b = new Vector3(ToLinear[p.R], ToLinear[p.G], ToLinear[p.B]); float a = p.A / 255f;
                        if (slot.Texel is { } texel) b = texel(b, a);
                        // mass_wall(): plaster pixels (luminance mask) take the tint, glass and frames do not.
                        if (facade is { } f) b = Vector3.Lerp(b, b * f, Sat((Vector3.Dot(b, new(.3f, .59f, .11f)) - .45f) * 5));
                        var c = b * colour * tint;
                        p = new(ToSrgb(c.X), ToSrgb(c.Y), ToSrgb(c.Z), slot.Cutout ? p.A : (byte)255);
                    }
            });
            return image;
        }

        // Geometry.
        var triangles = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var tintError = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var placement in placements)
        {
            var normalMatrix = placement.Turn;
            foreach (var primitive in Load(placement.Mesh)!)
            {
                var slot = slots[primitive.Slot];
                int Variant(int t) => slot.Tint switch
                {
                    Tint.Instance => Nearest(Owner(primitive.Slot), Effective(slot, placement.Tint)),
                    Tint.Vertex or Tint.Facade => Nearest(Owner(primitive.Slot), Effective(slot, VertexTint(primitive, t))),
                    Tint.Wood => WoodIndex(placement.Variant),
                    Tint.Spandrel => SpandrelIndex(placement.Tint),
                    _ => -1,
                };
                int Nearest(string slotName, Vector3 tint)
                {
                    var palette = palettes[slotName]; var g = Gamma(tint); int best = 0; float bestDistance = float.MaxValue;
                    for (int k = 0; k < palette.Length; k++) { float d = Vector3.DistanceSquared(palette[k], g); if (d < bestDistance) { bestDistance = d; best = k; } }
                    tintError[slotName] = MathF.Max(tintError.GetValueOrDefault(slotName), MathF.Sqrt(bestDistance) * 255);
                    return best;
                }
                var leaf = slot.Tint == Tint.Leaves ? LeafColour(placement.Random) : Vector3.One;
                Vector4 colour = TrackVisuals.ShaderColor(leaf.X, leaf.Y, leaf.Z, 1);
                bool perTriangle = slot.Tint is Tint.Vertex or Tint.Facade;
                string surfaceSlot = slot.Tint is Tint.Instance or Tint.Vertex or Tint.Facade ? Owner(primitive.Slot) : primitive.Slot;
                var shared = perTriangle ? null : SurfaceFor(surfaceSlot, Variant(0));
                if (slot.Look is Look.Metric or Look.Direct or Look.Fence && primitive.UV is null) throw new InvalidDataException($"Art GLB {placement.Mesh} has no UVs for {primitive.Slot}.");
                for (int t = 0; t + 2 < primitive.Indices.Length; t += 3)
                {
                    var surface = shared ?? SurfaceFor(surfaceSlot, Variant(t));
                    var corners = new (Vector3 P, Vector3 N, Vector2 UV, float Ambient)[3];
                    for (int k = 0; k < 3; k++)
                    {
                        int i = primitive.Indices[t + k];
                        var p = Vector3.Transform(primitive.P[i], placement.World);
                        var n = Vector3.TransformNormal(primitive.N[i] / placement.Scale, normalMatrix);
                        if (!Kn5.Finite(p) || !Kn5.Finite(n) || n.LengthSquared() < 1e-12f) throw new InvalidDataException("Nonfinite art vertex in " + placement.Mesh + ".");
                        // GoRacer's materials sample UV0 as the GLB stores it (glTF and GRID 2 both put
                        // the texture origin top left); the build scripts' 1 - v is already applied.
                        var uv = primitive.UV is { } uvs ? uvs[i] : default;
                        uv = slot.Look switch
                        {
                            Look.Metric => uv / metres[slot.Set],
                            Look.Fence => uv * 12.5f,
                            Look.Direct => slot.Atlas is { } cell ? cell(uv, placement.Variant) : uv,
                            Look.Palette => PaletteUV(plainColours, VertexTint(primitive, t)),
                            _ => PaletteUV(plainColours, slot.Colour ?? Vector3.One),
                        };
                        float ambient = slot.Cavity > 0 && primitive.C is { } c ? slot.Cavity + (1 - slot.Cavity) * Sat(c[i].X) : 1;
                        corners[k] = (p, Vector3.Normalize(n), uv, ambient);
                    }
                    if (Vector3.Cross(corners[1].P - corners[0].P, corners[2].P - corners[0].P).LengthSquared() < 1e-14f) continue;
                    foreach (var c in corners) surface.Add(c.P, c.N, c.UV, colour, c.Ambient);
                    if (slot.TwoSided) for (int k = 2; k >= 0; k--) surface.Add(corners[k].P, -corners[k].N, corners[k].UV, colour, corners[k].Ambient);
                }
            }
        }
        if (plainColours.Count > 0) using (var image = Palette(plainColours, artLinear)) store("art_plain", image, false);

        int Rank(string slot) => Array.FindIndex(Slots, x => x.Name == slot) is var i && i >= 0 ? i : Slots.Length;
        var ordered = surfaces.OrderBy(s => Rank(s.Key.Slot)).ThenBy(s => s.Key.Variant).Select(s => s.Value).ToList();
        foreach (var surface in ordered) triangles[surface.Material.Name] = surface.Triangles;
        foreach (var image in baseImages.Values) image.Dispose();
        return (ordered, new
        {
            Source = "art.json instances of the Art GLBs (GoRacer art(), furniture(), event_kit() materials)",
            Detail = new { NearMetres, MidMetres, Rule = "tier 0 at LOD0; others LOD0/LOD1/LOD2 by distance from the driving line, none past cullMetres" },
            ArtGain, Targets = new { Wall = WallTarget, Trim = TrimTarget, SrgbScale = targetScale.ToDictionary(t => t.Key, t => Math.Round(MathF.Pow(t.Value, 1 / 2.2f), 3)) },
            Instances = placements.Count, Triangles = triangles.Values.Sum(),
            Families = families.ToDictionary(f => f.Key, f => new { Lod0 = f.Value[0], Lod1 = f.Value[1], Lod2 = f.Value[2], Culled = f.Value[3] }),
            Skipped = skipped.ToDictionary(s => s.Key, s => new { s.Value.Instances, s.Value.Reason }),
            TintPalettes = palettes.ToDictionary(p => p.Key, p => new { Colours = p.Value.Length, MaxErrorSrgb = Math.Round(tintError.GetValueOrDefault(p.Key), 1) }),
            Landmarks = landmarks,
            AddedTextures = new { Sets = AddedSets, ArchedWindows = archedWindows, Rule = "LmGlass pieces of 10 triangles, 8 of them about one point (Frame.arched_windows: a quad and the arch fan)" },
            TrianglesByMaterial = triangles,
        });
    }

    // Frame.arched_windows: each window is a quad and an 8-triangle fan about its spring point, so a
    // connected piece of 10 triangles with a corner shared by 8 of them. The piece's triangles.
    static HashSet<int> ArchedWindows(Primitive glass)
    {
        int count = glass.Indices.Length / 3;
        var key = glass.P.Select(p => (MathF.Round(p.X * 1000), MathF.Round(p.Y * 1000), MathF.Round(p.Z * 1000))).ToArray();
        var parent = Enumerable.Range(0, count).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        var owner = new Dictionary<(float, float, float), int>();
        for (int t = 0; t < count; t++)
            for (int k = 0; k < 3; k++)
                if (owner.TryGetValue(key[glass.Indices[3 * t + k]], out var other)) parent[Find(t)] = Find(other); else owner[key[glass.Indices[3 * t + k]]] = t;
        var arched = new HashSet<int>();
        foreach (var piece in Enumerable.Range(0, count).GroupBy(Find).Where(g => g.Count() == 10))
            if (piece.SelectMany(t => Enumerable.Range(0, 3).Select(k => key[glass.Indices[3 * t + k]]).Distinct()).GroupBy(v => v).Max(g => g.Count()) >= 8)
                arched.UnionWith(piece);
        return arched;
    }

    // The given triangles of a primitive with only the vertices they use.
    static Primitive Subset(Primitive p, List<int> triangles)
    {
        var map = new Dictionary<int, int>(); var indices = new int[triangles.Count * 3];
        for (int i = 0; i < triangles.Count; i++)
            for (int k = 0; k < 3; k++) { int v = p.Indices[3 * triangles[i] + k]; if (!map.TryGetValue(v, out var n)) map[v] = n = map.Count; indices[3 * i + k] = n; }
        var used = map.OrderBy(m => m.Value).Select(m => m.Key).ToArray();
        return p with { P = [.. used.Select(v => p.P[v])], N = [.. used.Select(v => p.N[v])], UV = p.UV is { } uv ? [.. used.Select(v => uv[v])] : null, C = p.C is { } c ? [.. used.Select(v => c[v])] : null, Indices = indices };
    }

    // A vertex-coloured triangle's colour: the mean of its corners.
    static Vector3 VertexTint(Primitive primitive, int t)
    {
        if (primitive.C is not { } c) return DefaultTint;
        var sum = Vector3.Zero;
        for (int k = 0; k < 3; k++) { var v = c[primitive.Indices[t + k]]; sum += new Vector3(v.X, v.Y, v.Z); }
        return sum / 3;
    }
    static Vector3 Quantise(Vector3 v) => new(MathF.Round(v.X * 1000) / 1000, MathF.Round(v.Y * 1000) / 1000, MathF.Round(v.Z * 1000) / 1000);
    // plant_leaves(): lerp(.84, 1.12, random), the ripest third yellowed; over the texture's 1.2.
    static Vector3 LeafColour(float r)
    {
        var c = new Vector3(.84f + .28f * r);
        return Vector3.Lerp(c, c * new Vector3(1.06f, 1.04f, .82f), Sat((r - .7f) * 3)) / 1.2f;
    }
    // Deterministic 0..1 from a position (PerInstanceRandom stand-in).
    static float Hash(Vector3 p)
    {
        uint h = 2166136261;
        foreach (var f in new[] { p.X, p.Y, p.Z }) { h ^= (uint)BitConverter.SingleToInt32Bits(MathF.Round(f * 100) / 100 + 0f); h *= 16777619; h ^= h >> 15; }
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    // K-means in display (gamma) space over weighted colours, seeded by luma quantiles; deterministic.
    static Vector3[] KMeans(Dictionary<Vector3, double> weighted, int k)
    {
        var points = weighted.OrderBy(p => p.Key.X).ThenBy(p => p.Key.Y).ThenBy(p => p.Key.Z).Select(p => (G: Gamma(p.Key), W: p.Value)).ToArray();
        if (points.Length <= k) return points.Select(p => p.G).ToArray();
        var byLuma = points.OrderBy(p => Vector3.Dot(p.G, new(.3f, .59f, .11f))).ThenBy(p => p.G.X).ThenBy(p => p.G.Y).ThenBy(p => p.G.Z).ToArray();
        var centres = Enumerable.Range(0, k).Select(i => byLuma[(int)((i + .5) * byLuma.Length / k)].G).ToArray();
        var assign = new int[points.Length];
        for (int iteration = 0; iteration < 30; iteration++)
        {
            for (int i = 0; i < points.Length; i++)
            {
                int best = 0; float bestDistance = float.MaxValue;
                for (int c = 0; c < k; c++) { float d = Vector3.DistanceSquared(points[i].G, centres[c]); if (d < bestDistance) { bestDistance = d; best = c; } }
                assign[i] = best;
            }
            var sum = new Vector3[k]; var weight = new double[k];
            for (int i = 0; i < points.Length; i++) { sum[assign[i]] += points[i].G * (float)points[i].W; weight[assign[i]] += points[i].W; }
            for (int c = 0; c < k; c++) if (weight[c] > 0) centres[c] = sum[c] / (float)weight[c];
        }
        return centres;
    }

    static readonly float[] ToLinear = Enumerable.Range(0, 256).Select(i => MathF.Pow(i / 255f, 2.2f)).ToArray();
    static byte ToSrgb(float linear) => (byte)Math.Clamp((int)MathF.Round(MathF.Pow(Math.Max(0, linear), 1 / 2.2f) * 255), 0, 255);
    static Vector3 Gamma(Vector3 v) => new(MathF.Pow(Math.Max(0, v.X), 1 / 2.2f), MathF.Pow(Math.Max(0, v.Y), 1 / 2.2f), MathF.Pow(Math.Max(0, v.Z), 1 / 2.2f));
    static Vector3 Linearise(Vector3 g) => new(MathF.Pow(g.X, 2.2f), MathF.Pow(g.Y, 2.2f), MathF.Pow(g.Z, 2.2f));

    // fence(): 8 cm diamonds of 1 cm wire (one tile = 1 / 12.5 m), alpha the wire.
    static Image<Rgba32> ChainLink(Vector3 linear)
    {
        const int Size = 64;
        var image = new Image<Rgba32>(Size, Size);
        var rgb = (R: ToSrgb(linear.X), G: ToSrgb(linear.Y), B: ToSrgb(linear.Z));
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float px = (x + .5f) / Size, py = (y + .5f) / Size;
                float qx = Frac(px + py) - .5f, qy = Frac(px - py) - .5f, w = .5f - MathF.Max(MathF.Abs(qx), MathF.Abs(qy));
                image[x, y] = new(rgb.R, rgb.G, rgb.B, w < .08f ? (byte)255 : (byte)0);
            }
        return image;
    }
    // Plain and flag colours (linear): one 8 x 8 texel cell per distinct colour (64 sRGB levels),
    // 16 cells a row, so mip 3 still holds one texel per cell.
    static Vector2 PaletteUV(List<Vector3> colours, Vector3 colour)
    {
        var key = Linearise(new Vector3(MathF.Round(Gamma(colour).X * 64), MathF.Round(Gamma(colour).Y * 64), MathF.Round(Gamma(colour).Z * 64)) / 64);
        int index = colours.IndexOf(key);
        if (index < 0) { if (colours.Count == 256) throw new InvalidDataException("More than 256 plain art colours."); colours.Add(key); index = colours.Count - 1; }
        return new((index % 16 + .5f) / 16, (index / 16 + .5f) / 16);
    }
    static Image<Rgba32> Palette(List<Vector3> colours, float gain)
    {
        var image = new Image<Rgba32>(128, 128, new Rgba32(0, 0, 0, 255));
        for (int i = 0; i < colours.Count; i++)
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    var c = colours[i] * gain;
                    image[i % 16 * 8 + x, i / 16 * 8 + y] = new(ToSrgb(c.X), ToSrgb(c.Y), ToSrgb(c.Z), 255);
                }
        return image;
    }
}
