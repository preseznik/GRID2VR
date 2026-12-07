// Ljubljana City hero landmarks modelled after the real buildings, in place of GoRacer's block
// stand-ins (ProJict #grid2vr, 2026-12-05: iztok compared the stand-ins with Google Earth: "this still
// looks placeholder quality"). GoRacer's Tools/Blender/ljubljana_city_landmarks.py gives each church
// a few boxes; here each has its real composition, from photographs and the buildings' published
// form: the Franciscan Church of the Annunciation (salmon-pink early-Baroque front of 1703-06 in two
// orders of white pilasters, scrolls and a pediment with the Virgin, twin bell towers with copper
// helmets) and St Nicholas Cathedral (pale-ochre twin west towers with clocks, belfries and lantern
// helmets, a bell-shaped gable, chapels under copper, the transept and the green ribbed dome on its
// octagonal drum). Proportions are scaled to the footprints GoRacer's layout gives them
// (art-direction.json), and each stands in GoRacer's own frame, so the square and the streets fit.
// The stand-in's triangles inside the site are dropped from its city tile; nothing else lies within
// 6 m of either site (checked against source-02, 2026-12-05).
//
// Shapes carry the relief (pilasters 0.3-0.6 m proud, framed openings recessed 0.3-1.0 m, cornices
// up to 1.2 m), so frames and walls never lie within a depth step of each other. Flat surface detail
// (statues' faces, clock numerals, window tracery) is for TrinityDot's facade textures.
using System.Numerics;

namespace GRID2VR.Tracks;

internal static class LandmarkModels
{
    internal sealed record Part(string Slot, Vector3[] P, Vector3[] N, Vector2[] UV, Vector4[] C, int[] Indices);

    // A site: the city tile holding the stand-in; the frame GoRacer built it in, in the GLB ground plane
    // (GLB x, z; source east and north are GLB x and -z): origin, unit axis and base height; the model's
    // front on the axis (Front), and the box (axis and side metres about the origin) cleared of the
    // stand-in. Side = (Along.Y, -Along.X), GoRacer's Frame.n.
    internal sealed record Site(string Name, string Tile, Vector2 Origin, Vector2 Along, float Base, float Front,
        float U0, float U1, float V0, float V1, Action<Model> Build);

    // franciscan(): placed at source (-12.5, 64), facing 160 degrees; its frame axis runs away from the
    // square (-toward = (-sin 160, -cos 160)), front at -24, base 0.5 m below the lowest corner.
    // cathedral(): placed by station; frame recovered from its stand-in (the two tower tips at GLB
    // (82.89, 90.42) and (84.58, 109.85), 19.5 m apart at x = -L + 3.25; the dome at the origin).
    internal static readonly Site[] Sites =
    [
        new("Franciscan church", "SM_LjubljanaCity_LmCity_09_10", new(-12.5f, -64f), new(-.34202f, -.93969f), -.4f, -24f,
            -31.5f, 25.5f, -15.5f, 15.5f, Franciscan),
        new("St Nicholas Cathedral", "SM_LjubljanaCity_LmCity_10_09", new(108.392f, 97.99f), new(.99624f, -.08665f), -.4f, -28f,
            -29.5f, 29.5f, -15.5f, 15.5f, Cathedral),
    ];

    internal static bool Clears(Site site, Vector3 p)
    {
        var rel = new Vector2(p.X, p.Z) - site.Origin; var side = new Vector2(site.Along.Y, -site.Along.X);
        float u = Vector2.Dot(rel, site.Along), v = Vector2.Dot(rel, side);
        return u >= site.U0 && u <= site.U1 && v >= site.V0 && v <= site.V1 && p.Y > site.Base - 2;
    }

    internal static List<Part> Build(Site site)
    {
        var model = new Model(site);
        site.Build(model);
        return model.Parts();
    }

    // Each model as OBJ in its own frame (x back from the front, y to the side, z up; metres), a group
    // per slot and colour, the colour after each vertex: what the facade elevations are drawn from.
    internal static void WriteObj(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) throw new IOException("Output folder is not empty: " + directory);
        Directory.CreateDirectory(directory);
        var f = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var site in Sites)
        {
            var model = new Model(site) { Local = true };
            site.Build(model);
            using var obj = new StreamWriter(Path.Combine(directory, site.Name.Replace(' ', '-').ToLowerInvariant() + ".obj"));
            obj.WriteLine($"# {site.Name}, GRID2VR LandmarkModels: local frame, metres");
            int base1 = 1;
            foreach (var part in model.Parts())
            {
                var c = part.C[0];
                obj.WriteLine(string.Format(f, "g {0}_{1:0.###}_{2:0.###}_{3:0.###}", part.Slot, c.X, c.Y, c.Z));
                foreach (var p in part.P) obj.WriteLine(string.Format(f, "v {0:0.####} {1:0.####} {2:0.####} {3:0.###} {4:0.###} {5:0.###}", p.X, p.Y, p.Z, c.X, c.Y, c.Z));
                foreach (var n in part.N) obj.WriteLine(string.Format(f, "vn {0:0.####} {1:0.####} {2:0.####}", n.X, n.Y, n.Z));
                for (int i = 0; i < part.Indices.Length; i += 3)
                    obj.WriteLine($"f {base1 + part.Indices[i]}//{base1 + part.Indices[i]} {base1 + part.Indices[i + 1]}//{base1 + part.Indices[i + 1]} {base1 + part.Indices[i + 2]}//{base1 + part.Indices[i + 2]}");
                base1 += part.P.Length;
            }
        }
    }

    // Slots (GoRacerArt.Slots): walls take the landmark plaster in their colour (LmRender, a palette of
    // exactly these two), trim the plaster in white (LmTrim), plinths and steps light granite.
    static readonly Vector3 Pink = Srgb(236, 150, 140), Ochre = Srgb(236, 214, 160), White = Vector3.One;
    const string Render = "LmRender", Trim = "LmTrim", Steps = "LmSteps", Copper = "LmCopper", Glass = "LmLeaded",
        Dark = "LmDark", Tiles = "MassTiles", Dial = "LmGlobe";

    static Vector3 Srgb(int r, int g, int b)
    {
        static float L(int c) { float s = c / 255f; return s <= .04045f ? s / 12.92f : MathF.Pow((s + .055f) / 1.055f, 2.4f); }
        return new(L(r), L(g), L(b));
    }

    static Wall At(float x, float y, float dx, float dy) => Model.WallAt(new(x, y), new(dx, dy));

    // ---------------------------------------------------------------------------------------------
    // Franciscan Church of the Annunciation. Local x from the front (x = 0) back along the axis, y the
    // side, z up from the base. Front 24 m wide, 1.6 m deep and 28.3 m to the pediment's apex (31 with
    // the Virgin); nave 22 m wide to 38.5 m; choir between the towers; towers 6.5 m square to 44 m.
    static void Franciscan(Model m)
    {
        var P = Pink;
        // Steps across the front, five of 0.22 m from the square (about z 0.5) to the floor (1.6).
        m.Flight(-2.5f, 0, -10, 10, .5f, 5, .22f);

        var front = At(0, 0, 0, -1);                                    // faces -x, s = -y
        var right = At(0, -12, 1, 0); var left = At(1.6f, 12, -1, 0);   // the front's side returns (s 0..1.6)
        // Lower order.
        var lower = new List<Opening>
        {
            Opening.Rect(0, 1.6f, 3.2f, 5.4f, frame: .45f, proud: .15f, depth: .55f, back: Dark),                 // portal
            Opening.Arch(0, 8.0f, 1.8f, 9.7f, frame: .25f, proud: .1f, depth: .6f, back: Render, statue: 2.2f),  // the Virgin's niche
            Opening.Rect(-2.6f, 8.6f, .8f, 1.2f, frame: .18f, depth: .3f), Opening.Rect(2.6f, 8.6f, .8f, 1.2f, frame: .18f, depth: .3f),
        };
        foreach (var s in new[] { -7.85f, 7.85f })
        {
            lower.Add(Opening.Arch(s, 2.4f, 1.3f, 4.75f, frame: .22f, proud: .1f, depth: .5f, back: Render, statue: 2.3f));
            lower.Add(Opening.Rect(s, 6.3f, 1.9f, 3.0f, frame: .35f, proud: .12f, depth: .35f));
            lower.Add(Opening.Rect(s, 10.3f, 1.6f, .55f, frame: .15f, proud: .08f, depth: .06f, back: Render));
        }
        m.Panel(front, Render, P, -12, 12, 0, 13.45f, lower);
        m.Panel(right, Render, P, 0, 1.6f, 0, 13.45f, []); m.Panel(left, Render, P, 0, 1.6f, 0, 13.45f, []);
        m.Panel(At(1.6f, -12, 0, 1), Render, P, 0, 1, 0, 13.45f, []); m.Panel(At(1.6f, 11, 0, 1), Render, P, 0, 1, 0, 13.45f, []);
        m.Run(front, -12, -2.05f, 0, PlinthProfile, Steps, White, cap: (false, true), mitre: (1, 0));
        m.Run(front, 2.05f, 12, 0, PlinthProfile, Steps, White, cap: (true, false), mitre: (0, 1));
        m.Run(right, 0, 1.6f, 0, PlinthProfile, Steps, White, cap: (false, true), mitre: (1, 0));
        m.Run(left, 0, 1.6f, 0, PlinthProfile, Steps, White, cap: (true, false), mitre: (0, 1));
        m.Run(front, -2.3f, 2.3f, 7.45f, SmallCornice, Trim, White, cap: (true, true));
        foreach (var s in new[] { -7.85f, 7.85f }) m.Run(front, s - 1.35f, s + 1.35f, 9.65f, SmallCornice, Trim, White, cap: (true, true));
        foreach (var c in new[] { -11.45f, -10.35f, -5.35f, -4.25f, 4.25f, 5.35f, 10.35f, 11.45f })
            m.Pilaster(front, c, .9f, 1.62f, 11.3f, .45f);
        m.Run(front, -12, 12, 11.3f, Entablature, Trim, White, copperFrom: 10, mitre: (1, 1));
        m.Run(right, 0, 1.6f, 11.3f, Entablature, Trim, White, copperFrom: 10, cap: (false, true), mitre: (1, 0));
        m.Run(left, 0, 1.6f, 11.3f, Entablature, Trim, White, copperFrom: 10, cap: (true, false), mitre: (0, 1));
        // The front's top behind the lower cornice, outside the upper order.
        foreach (var (s0, s1) in new[] { (-12f, -6.6f), (6.6f, 12f) })
            m.Quad(Copper, White, front.At(s0, 13.45f), front.At(s1, 13.45f), front.At(s1, 13.45f, -1.6f), front.At(s0, 13.45f, -1.6f), up: true);
        // Obelisks on the outer corners of the lower cornice.
        foreach (var s in new[] { -11.1f, 11.1f }) m.Obelisk(front.At(s, 13.3f, .5f), 1.0f, .9f, 2.8f);

        // Upper order: pedestals, pilaster pairs, the great window, keystone and clock.
        m.Panel(front, Render, P, -6.6f, 6.6f, 13.45f, 22.0f, [Opening.Arch(0, 14.8f, 3.0f, 18.4f, frame: .4f, proud: .15f, depth: .45f)]);
        m.Panel(At(0, -6.6f, 1, 0), Render, P, 0, 1.6f, 13.45f, 23.9f, []); m.Panel(At(1.6f, 6.6f, -1, 0), Render, P, 0, 1.6f, 13.45f, 23.9f, []);
        m.WBox(front, Trim, White, -.3f, .3f, 20.0f, 20.45f, 0, .25f);
        m.Clock(front, 0, 21.25f, .55f);
        foreach (var c in new[] { -6.05f, -5.05f, 5.05f, 6.05f })
        {
            m.WBox(front, Trim, White, c - .5f, c + .5f, 13.45f, 14.4f, 0, .5f);
            m.Pilaster(front, c, .8f, 14.4f, 22.0f, .4f, corinthian: true);
        }
        m.Run(front, -6.8f, 6.8f, 22.0f, Scale(Entablature, .9f), Trim, White, copperFrom: 10, cap: (true, true));
        // Pediment: tympanum (front and back), medallion, raking cornices, the Virgin and pinnacles.
        const float baseZ = 23.9f, apex = 28.3f;
        List<Vector2> tympanum = [new(-6.9f, baseZ), new(6.9f, baseZ), new(0, apex)];   // to the raking cornices' line
        m.Polygon(front, Render, P, tympanum, 0);
        m.Polygon(At(1.6f, 0, 0, 1), Render, P, tympanum, 0);
        m.Disc(front, Trim, White, 0, 25.4f, .7f, .12f);
        m.Sweep(front, [new(-6.9f, baseZ), new(0, apex)], Raking, Trim, White, copperFrom: 4, cap: (true, false));
        m.Sweep(front, [new(0, apex), new(6.9f, baseZ)], Raking, Trim, White, copperFrom: 4, cap: (false, true));
        m.WBox(front, Trim, White, -.55f, .55f, apex - .2f, apex + .45f, -.6f, .45f);
        m.Figure(Copper, White, front.At(0, apex + .45f, -.1f), 2.6f);
        foreach (var s in new[] { -6.5f, 6.5f }) m.Obelisk(front.At(s, baseZ, -.4f), .7f, .6f, 1.6f);
        // Scrolls from the upper order down over the side bays: a curved wing (front and back), its
        // moulded edge with copper coping, its outer end and the volute at its foot.
        foreach (var sign in new[] { -1f, 1f })
        {
            var curve = new List<Vector2>();   // from the upper order out and down
            for (int i = 0; i <= 12; i++) { float t = i / 12f; curve.Add(new(sign * (6.6f + 4.3f * t), 14.6f + 7.0f * MathF.Pow(1 - t, 2.2f))); }
            var wing = new List<Vector2> { new(sign * 6.6f, 13.45f), new(sign * 10.9f, 13.45f) };
            wing.AddRange(Enumerable.Reverse(curve));
            m.Polygon(front, Render, P, wing, 0);
            m.Polygon(At(1.6f, 0, 0, 1), Render, P, [.. wing.Select(p => new Vector2(-p.X, p.Y))], 0);
            // The edge's path runs so that its left (the profile's across) points out of the wing.
            m.Sweep(front, sign > 0 ? curve : [.. Enumerable.Reverse(curve)], Coping, Trim, White, copperFrom: 3, cap: (true, true));
            var endWall = sign > 0 ? At(0, -10.9f, 1, 0) : At(1.6f, 10.9f, -1, 0);
            m.Panel(endWall, Render, P, 0, 1.6f, 13.45f, 14.6f, []);
            m.Volute(front, sign * 10.25f, 15.2f, .85f, .6f);
        }
        // Nave front gable behind the front, closing the roof.
        m.Polygon(At(1.6f, 0, 0, -1), Render, P, [new(-11.6f, 17.95f), new(11.6f, 17.95f), new(0, 29.55f)], 0);
        m.Panel(At(1.6f, 0, 0, -1), Render, P, -11, 11, 13.45f, 17.95f, []);   // seen over the scrolls

        // Nave: walls, pilaster strips, tall windows, eaves, roof.
        foreach (var wall in new[] { At(1.6f, -11, 1, 0), At(38.5f, 11, -1, 0) })
        {
            var bays = new List<Opening>();
            for (int b = 0; b < 6; b++) bays.Add(Opening.Arch(4.4f + 6 * b, 7.5f, 2.2f, 13.7f, frame: .3f, proud: .1f, depth: .5f));
            m.Panel(wall, Render, P, 0, 36.9f, 0, 18, bays);
            m.Run(wall, 0, 36.9f, 0, PlinthProfile, Steps, White, cap: (true, true));
            for (int b = 0; b <= 6; b++) m.Pilaster(wall, Math.Min(1.35f + 6 * b, 36.45f), .9f, 1.62f, 17.0f, .3f, plain: true);
            m.Run(wall, 0, 36.9f, 17.0f, Eaves, Trim, White, cap: (true, true));
        }
        m.Gable(new(1.4f, 0), new(38.7f, 0), 11.6f, 17.95f, 29.55f, Tiles);

        // Choir between the towers and the presbytery behind them.
        m.Polygon(At(38.5f, 0, 0, 1), Render, P, [new(-11.6f, 17.95f), new(11.6f, 17.95f), new(0, 29.55f)], 0);
        var east = At(47.5f, 0, 0, 1);
        m.Panel(east, Render, P, -7.5f, 7.5f, 0, 16, [Opening.Arch(0, 6.5f, 2.2f, 12.4f, frame: .3f, proud: .1f, depth: .5f)]);
        m.Polygon(east, Render, P, [new(-7.6f, 15.95f), new(7.6f, 15.95f), new(0, 23.55f)], 0);
        m.Run(east, -7.5f, 7.5f, 0, PlinthProfile, Steps, White, cap: (true, true));
        m.Run(east, -7.5f, 7.5f, 15.05f, Eaves, Trim, White, cap: (true, true));
        foreach (var wall in new[] { At(45, -7.5f, 1, 0), At(47.5f, 7.5f, -1, 0) })
        {
            m.Panel(wall, Render, P, 0, 2.5f, 0, 16, []);
            m.Run(wall, 0, 2.5f, 15.05f, Eaves, Trim, White, cap: (true, true));
        }
        m.Gable(new(38.5f, 0), new(47.7f, 0), 7.6f, 15.95f, 23.55f, Tiles);

        // Bell towers flanking the choir.
        foreach (var sign in new[] { -1f, 1f })
            m.Tower(new(41.75f, sign * 10.75f), 6.5f, Render, P, new TowerSpec(
                Shaft: 19.0f, ClockTop: 25.5f, BelfryTop: 32.0f, Crown: 33.0f, ClockRadius: 1.0f,
                Belfry: (2.0f, 27.0f, 30.0f), Helmet: FranciscanHelmet, Lantern: (4.8f, 6.2f, .9f), Upper: FranciscanOnion));
    }

    // ---------------------------------------------------------------------------------------------
    // St Nicholas Cathedral. Local x from the west front (towers' faces at x = 0) east to the apse
    // (56.4), y the side. Towers 7.6 m square to 48 m; central front between them with the portal, the
    // great window, the quatrefoil and the bell-shaped gable; nave 12.8 m wide with chapels to 27.2 m,
    // transept 30-42, octagonal drum and ribbed dome over the crossing to 46 m, presbytery and apse.
    static void Cathedral(Model m)
    {
        var O = Ochre;
        foreach (var sign in new[] { -1f, 1f })
            m.Tower(new(3.8f, sign * 10.2f), 7.6f, Render, O, new TowerSpec(
                Shaft: 15.2f, ClockTop: 26.6f, BelfryTop: 34.4f, Crown: 35.5f, ClockRadius: 1.25f,
                Belfry: (2.4f, 28.6f, 32.2f), Helmet: CathedralHelmet, Lantern: (4.6f, 6.3f, 1.25f), Upper: CathedralOnion,
                ShaftWindows: true, Balustrade: true));

        // Central front between the towers (plane x = 0.8, s = -y).
        var front = At(.8f, 0, 0, -1);
        m.Flight(-.6f, .8f, -2.6f, 2.6f, .5f, 2, .25f);
        m.Panel(front, Render, O, -6.4f, 6.4f, 0, 16.4f,
        [
            Opening.Rect(0, 1.0f, 3.4f, 5.6f, frame: .5f, proud: .18f, depth: .6f, back: Dark),
            Opening.Arch(0, 8.4f, 3.4f, 11.9f, frame: .45f, proud: .15f, depth: .5f),
        ]);
        m.Run(front, -6.4f, -2.2f, 0, PlinthProfile, Steps, White, cap: (false, true));
        m.Run(front, 2.2f, 6.4f, 0, PlinthProfile, Steps, White, cap: (true, false));
        m.Run(front, -2.6f, 2.6f, 7.1f, SmallCornice, Trim, White, cap: (true, true));
        foreach (var c in new[] { -5.8f, -3.25f, 3.25f, 5.8f }) m.Pilaster(front, c, .9f, 1.4f, 14.2f, .4f);
        m.Run(front, -6.4f, 6.4f, 14.2f, Scale(Entablature, .95f), Trim, White, copperFrom: 10, cap: (true, true));
        m.Panel(front, Render, O, -6.4f, 6.4f, 16.4f, 23.0f, [Opening.Shape(Quatrefoil(0, 19.7f, 1.35f), frame: .3f, proud: .12f, depth: .45f)]);
        foreach (var c in new[] { -5.8f, 5.8f }) m.Pilaster(front, c, .8f, 16.6f, 22.2f, .35f, corinthian: true);
        m.Run(front, -6.4f, 6.4f, 22.2f, Scale(SmallCornice, 1.3f), Trim, White, copperFrom: 4, cap: (true, true));
        // Bell-shaped gable (front and back) with copper coping, a medallion and the cross.
        var bell = new List<Vector2>();
        float[] bs = [6.2f, 5.6f, 4.9f, 4.1f, 3.3f, 2.4f, 1.5f, .7f, 0f], bh = [23.0f, 23.35f, 23.95f, 24.75f, 25.45f, 25.95f, 26.35f, 26.65f, 26.75f];
        for (int i = 0; i < bs.Length; i++) bell.Add(new(-bs[i], bh[i]));
        for (int i = bs.Length - 2; i >= 0; i--) bell.Add(new(bs[i], bh[i]));
        m.Polygon(front, Render, O, bell, 0);
        m.Polygon(At(1.8f, 0, 0, 1), Render, O, bell, 0);
        m.Sweep(front, bell, Coping, Trim, White, copperFrom: 3, cap: (true, true));
        m.Disc(front, Trim, White, 0, 24.7f, .55f, .1f);
        m.WBox(front, Copper, White, -.09f, .09f, 27.0f, 29.0f, -.5f, -.32f);
        m.WBox(front, Copper, White, -.55f, .55f, 28.1f, 28.28f, -.5f, -.32f);

        // Nave from the front gable to the crossing, over the crossing to the presbytery.
        m.Polygon(At(1.8f, 0, 0, -1), Render, O, [new(-6.8f, 19.9f), new(6.8f, 19.9f), new(0, 26.0f)], 0);
        m.Gable(new(1.8f, 0), new(42.2f, 0), 6.8f, 19.9f, 26.0f, Tiles);
        m.Polygon(At(42, 0, 0, 1), Render, O, [new(-6.8f, 17.9f), new(6.8f, 17.9f), new(6.8f, 19.9f), new(0, 26.0f), new(-6.8f, 19.9f)], 0);
        foreach (var wall in new[] { At(7.6f, -6.4f, 1, 0), At(30f, 6.4f, -1, 0) })
        {
            var clerestory = new List<Opening>();
            for (int b = 0; b < 4; b++) clerestory.Add(Opening.Arch(2.8f + 5.6f * b, 15.6f, 2.0f, 17.9f, frame: .25f, proud: .08f, depth: .4f));
            m.Panel(wall, Render, O, 0, 22.4f, 12.5f, 20, clerestory);
            for (int b = 1; b < 4; b++) m.Pilaster(wall, 5.6f * b, .8f, 14.9f, 19.2f, .25f, plain: true);
            m.Run(wall, 0, 22.4f, 19.2f, Eaves, Trim, White, cap: (true, true));
        }
        // Chapels along the nave under copper lean-to roofs.
        foreach (var sign in new[] { -1f, 1f })
        {
            var wall = sign < 0 ? At(7.6f, -13.6f, 1, 0) : At(30f, 13.6f, -1, 0);
            var bays = new List<Opening>();
            for (int b = 0; b < 4; b++) bays.Add(Opening.Arch(2.8f + 5.6f * b, 4.5f, 1.8f, 8.6f, frame: .3f, proud: .1f, depth: .45f));
            m.Panel(wall, Render, O, 0, 22.4f, 0, 12.5f, bays);
            m.Run(wall, 0, 22.4f, 0, PlinthProfile, Steps, White, cap: (true, true));
            for (int b = 1; b < 4; b++) m.Pilaster(wall, 5.6f * b, .9f, 1.62f, 11.7f, .3f, plain: true);
            m.Run(wall, 0, 22.4f, 11.7f, Eaves, Trim, White, cap: (true, true));
            m.Panel(sign < 0 ? At(30, -13.6f, 0, -1) : At(30, 14, 0, -1), Render, O, 0, .4f, 0, 12.5f, []);
            m.Quad(Copper, White, new(7.4f, sign * 13.95f, 12.35f), new(30.2f, sign * 13.95f, 12.35f), new(30.2f, sign * 6.3f, 15.1f), new(7.4f, sign * 6.3f, 15.1f), up: true);
        }

        // Transept arms: gable ends north and south, faces east and west beyond nave and chapels.
        foreach (var sign in new[] { -1f, 1f })
        {
            var end = sign < 0 ? At(30, -14, 1, 0) : At(42, 14, -1, 0);
            m.Panel(end, Render, O, 0, 12, 0, 20, [Opening.Arch(6, 8.8f, 3.0f, 15.0f, frame: .4f, proud: .12f, depth: .5f)]);
            m.Polygon(end, Render, O, [new(-.4f, 19.9f), new(12.4f, 19.9f), new(6, 26.0f)], 0);
            m.Disc(end, Trim, White, 6, 22.6f, .6f, .1f);
            m.Run(end, 0, 12, 0, PlinthProfile, Steps, White, cap: (true, true));
            m.Pilaster(end, .45f, .9f, 1.62f, 19.2f, .3f, plain: true); m.Pilaster(end, 11.55f, .9f, 1.62f, 19.2f, .3f, plain: true);
            m.Run(end, 0, 12, 19.2f, Eaves, Trim, White, cap: (true, true));

            var westFace = sign < 0 ? At(30, -6.4f, 0, -1) : At(30, 14, 0, -1);
            m.Panel(westFace, Render, O, 0, 7.6f, 12.5f, 20, []);
            m.Run(westFace, 0, 7.6f, 19.2f, Eaves, Trim, White, cap: (sign > 0, sign < 0));
            var eastFace = sign < 0 ? At(42, -14, 0, 1) : At(42, 6.4f, 0, 1);
            m.Panel(eastFace, Render, O, 0, 7.6f, 0, 20, [Opening.Arch(3.8f, 6.5f, 2.0f, 12.0f, frame: .3f, proud: .1f, depth: .45f)]);
            m.Run(eastFace, 0, 7.6f, 0, PlinthProfile, Steps, White, cap: (true, true));
            m.Run(eastFace, 0, 7.6f, 19.2f, Eaves, Trim, White, cap: (sign < 0, sign > 0));
        }
        m.Gable(new(36, -14.4f), new(36, 14.4f), 6.4f, 19.9f, 26.0f, Tiles);

        // Drum, dome, ribs and lantern over the crossing.
        var crossing = new Vector3(36, 0, 0);
        m.Drum(crossing, 5.6f, 22.5f, 31.2f, Render, O);
        (float R, float Z)[] dome = [(5.95f, 31.2f), (5.95f, 31.6f), (5.8f, 33.0f), (5.3f, 34.6f), (4.4f, 36.2f), (3.2f, 37.6f), (1.8f, 38.6f), (1.15f, 39.0f)];
        m.Revolve(Copper, White, crossing, dome, 24);
        for (int k = 0; k < 8; k++) m.Rib(crossing, dome, k * MathF.PI / 4 + MathF.PI / 8, .32f, .22f);
        m.Lantern(crossing, 39.0f, 41.6f, 1.1f, [(1.35f, 41.6f), (1.3f, 42.0f), (.9f, 42.6f), (.5f, 43.3f), (.3f, 43.8f), (.34f, 44.0f), (.3f, 44.25f), (0, 44.4f)], 46.0f);

        // Presbytery and apse: walls south, round the half octagon and back north, mouldings mitred at
        // each corner (tan of half the turn), the apse roof's eaves on the mitred outline so that its
        // hips close and its ends meet the presbytery roof's.
        Vector2[] apse = [new(50, -6.4f), new(54.5f, -4.5f), new(56.4f, 0), new(54.5f, 4.5f), new(50, 6.4f)];
        var dirs = new Vector2[apse.Length + 1];
        dirs[0] = Vector2.UnitX; dirs[^1] = -Vector2.UnitX;
        for (int i = 0; i + 1 < apse.Length; i++) dirs[i + 1] = Vector2.Normalize(apse[i + 1] - apse[i]);
        float Mitre(int corner) => MathF.Tan(MathF.Acos(Math.Clamp(Vector2.Dot(dirs[corner], dirs[corner + 1]), -1, 1)) / 2);
        foreach (var (wall, start) in new[] { (At(42, -6.4f, 1, 0), true), (At(50, 6.4f, -1, 0), false) })
        {
            m.Panel(wall, Render, O, 0, 8, 0, 18, [Opening.Arch(2.2f, 7, 1.8f, 12.6f, frame: .3f, proud: .1f, depth: .45f), Opening.Arch(5.8f, 7, 1.8f, 12.6f, frame: .3f, proud: .1f, depth: .45f)]);
            var (cap, mitre) = start ? ((true, false), (0f, Mitre(0))) : ((false, true), (Mitre(apse.Length - 1), 0f));
            m.Run(wall, 0, 8, 0, PlinthProfile, Steps, White, cap: cap, mitre: mitre);
            m.Run(wall, 0, 8, 17.05f, Eaves, Trim, White, cap: cap, mitre: mitre);
        }
        m.Gable(new(42, 0), new(50, 0), 6.8f, 17.9f, 24.0f, Tiles);
        var eaves = new Vector2[apse.Length];
        eaves[0] = new(50, -6.8f); eaves[^1] = new(50, 6.8f);
        for (int i = 1; i + 1 < apse.Length; i++)
        {
            Vector2 n1 = Model.Outward(dirs[i]), n2 = Model.Outward(dirs[i + 1]);
            eaves[i] = apse[i] + (n1 + n2) / (1 + Vector2.Dot(n1, n2)) * .4f;
        }
        for (int i = 0; i + 1 < apse.Length; i++)
        {
            float len = Vector2.Distance(apse[i], apse[i + 1]);
            var wall = Model.WallAt(apse[i], dirs[i + 1]);
            m.Panel(wall, Render, O, 0, len, 0, 18, i is 1 or 2 ? [Opening.Arch(len / 2, 7, 1.6f, 12.6f, frame: .28f, proud: .1f, depth: .45f)] : []);
            m.Run(wall, 0, len, 0, PlinthProfile, Steps, White, mitre: (Mitre(i), Mitre(i + 1)));
            m.Run(wall, 0, len, 17.05f, Eaves, Trim, White, mitre: (Mitre(i), Mitre(i + 1)));
            m.Tri(Tiles, White, new(eaves[i].X, eaves[i].Y, 17.9f), new(eaves[i + 1].X, eaves[i + 1].Y, 17.9f), new(50, 0, 24.0f), up: true);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Profiles: (out from the wall, up), starting on the wall; the back segment is left open.
    static readonly (float O, float H)[] PlinthProfile = [(0, 0), (.28f, 0), (.28f, 1.35f), (.2f, 1.5f), (.12f, 1.62f), (0, 1.62f)];
    static readonly (float O, float H)[] SmallCornice = [(0, 0), (.12f, 0), (.12f, .1f), (.25f, .2f), (.4f, .3f), (.4f, .42f), (0, .52f)];
    static readonly (float O, float H)[] Eaves = [(0, 0), (.15f, 0), (.15f, .25f), (.35f, .4f), (.6f, .6f), (.65f, .8f), (.65f, .95f), (0, .95f)];
    // Architrave, frieze and cornice (2.15 m), the cornice's weathering in copper (segments 10 on).
    static readonly (float O, float H)[] Entablature = [(0, 0), (.65f, 0), (.65f, .25f), (.7f, .3f), (.7f, .6f), (.55f, .62f), (.55f, 1.25f),
        (.65f, 1.3f), (.8f, 1.45f), (1.05f, 1.6f), (1.15f, 1.8f), (1.15f, 1.95f), (0, 2.15f)];
    // Across a swept path (out, across to the path's left): the raking cornice, its weathering in copper
    // back over the pediment's 1.6 m (segments 4 on); the scroll and gable edge, its coping likewise.
    static readonly (float O, float H)[] Raking = [(0, 0), (.5f, 0), (.6f, .15f), (.85f, .35f), (.85f, .55f), (-1.6f, .75f)];
    static readonly (float O, float H)[] Coping = [(0, 0), (.18f, 0), (.25f, .12f), (.25f, .3f), (-1.6f, .38f)];

    static (float O, float H)[] Scale((float O, float H)[] profile, float f) => [.. profile.Select(p => (p.O * f, p.H * f))];

    static readonly (float R, float Z)[] FranciscanHelmet = [(3.5f, 0), (3.5f, .4f), (3.0f, .6f), (2.6f, 1.2f), (2.95f, 2.2f), (2.6f, 3.2f), (1.6f, 4.2f), (.9f, 4.8f)];
    static readonly (float R, float Z)[] FranciscanOnion = [(1.05f, 6.2f), (1.3f, 6.6f), (1.1f, 7.2f), (.55f, 7.6f), (.25f, 8.0f), (.28f, 8.2f), (.22f, 8.4f), (0, 8.5f)];
    static readonly (float R, float Z)[] CathedralHelmet = [(4.0f, 0), (4.0f, .35f), (3.5f, .6f), (3.0f, 1.2f), (3.35f, 2.3f), (3.1f, 3.2f), (2.2f, 4.1f), (1.25f, 4.6f)];
    static readonly (float R, float Z)[] CathedralOnion = [(1.4f, 6.3f), (1.75f, 6.9f), (1.7f, 7.7f), (1.1f, 8.4f), (.45f, 8.9f), (.3f, 9.3f), (.34f, 9.5f), (.3f, 9.7f), (0, 9.75f)];

    static List<Vector2> Quatrefoil(float s, float h, float r)
    {
        var points = new List<Vector2>();
        for (int i = 0; i < 32; i++)
        {
            // Lobes shallow enough (radius of curvature over 0.5 m) for the frame's offset.
            float a = i * MathF.PI * 2 / 32, rr = r * (1 + .15f * MathF.Cos(4 * a)) / 1.15f;
            points.Add(new(s + rr * MathF.Cos(a), h + rr * MathF.Sin(a)));
        }
        return points;
    }

    internal sealed record TowerSpec(float Shaft, float ClockTop, float BelfryTop, float Crown, float ClockRadius,
        (float Width, float Sill, float Spring) Belfry, (float R, float Z)[] Helmet, (float Bottom, float Top, float Radius) Lantern,
        (float R, float Z)[] Upper, bool ShaftWindows = false, bool Balustrade = false);

    // An opening in a wall panel: its outline (wall s, h), a white frame of that width standing proud of
    // the wall, a reveal back to the given depth and the back (glass, a door, or the wall for a niche),
    // with a statue of that height standing in it.
    internal sealed record Opening(List<Vector2> Outline, float Frame, float Proud, float Depth, string Back, float Statue)
    {
        internal static Opening Rect(float s, float sill, float w, float h, float frame = 0, float proud = .1f, float depth = .3f, string back = Glass, float statue = 0) =>
            new([new(s - w / 2, sill), new(s + w / 2, sill), new(s + w / 2, sill + h), new(s - w / 2, sill + h)], frame, proud, depth, back, statue);
        internal static Opening Arch(float s, float sill, float w, float spring, float frame = 0, float proud = .1f, float depth = .3f, string back = Glass, float statue = 0)
        {
            var outline = new List<Vector2> { new(s - w / 2, sill), new(s + w / 2, sill) };
            for (int i = 0; i <= 12; i++) { float a = i * MathF.PI / 12; outline.Add(new(s + w / 2 * MathF.Cos(a), spring + w / 2 * MathF.Sin(a))); }
            return new(outline, frame, proud, depth, back, statue);
        }
        internal static Opening Shape(List<Vector2> outline, float frame = 0, float proud = .1f, float depth = .3f, string back = Glass) => new(outline, frame, proud, depth, back, 0);
    }

    [Flags] internal enum Faces { XNeg = 1, XPos = 2, YNeg = 4, YPos = 8, Bottom = 16, Top = 32, All = 63 }

    // A vertical wall plane: origin in plan, the direction s runs (to the right seen from outside) and the
    // outward normal; points at (s, h, out).
    internal readonly record struct Wall(Vector3 O, Vector3 S, Vector3 N)
    {
        internal Vector3 At(float s, float h, float o = 0) => O + S * s + Vector3.UnitZ * h + N * o;
        internal Vector3 At(Vector2 sh, float o = 0) => At(sh.X, sh.Y, o);
        internal Vector3 InPlane(Vector2 d) => S * d.X + Vector3.UnitZ * d.Y;
    }

    // ---------------------------------------------------------------------------------------------
    internal sealed class Model(Site site)
    {
        readonly Vector2 side = new(site.Along.Y, -site.Along.X);
        readonly Dictionary<(string Slot, Vector3 Colour), (List<Vector3> P, List<Vector3> N, List<Vector2> UV, List<int> I)> parts = [];

        // Outside is to the right of the direction s runs (seen from above).
        internal static Vector2 Outward(Vector2 dir) => new(dir.Y, -dir.X);
        internal static Wall WallAt(Vector2 origin, Vector2 dir)
        {
            dir = Vector2.Normalize(dir);
            return new(new(origin, 0), new(dir, 0), new(Outward(dir), 0));
        }

        // Local: keep the model's own frame (z up), for WriteObj.
        internal bool Local { get; init; }

        Vector3 G(Vector3 l)
        {
            if (Local) return l;
            float u = l.X + site.Front;
            return new(site.Origin.X + site.Along.X * u + side.X * l.Y, site.Base + l.Z, site.Origin.Y + site.Along.Y * u + side.Y * l.Y);
        }
        Vector3 GN(Vector3 n) => Local ? Vector3.Normalize(n) : Vector3.Normalize(new(site.Along.X * n.X + side.X * n.Y, n.Z, site.Along.Y * n.X + side.Y * n.Y));

        (List<Vector3> P, List<Vector3> N, List<Vector2> UV, List<int> I) Bag(string slot, Vector3 colour)
        {
            if (!parts.TryGetValue((slot, colour), out var bag)) parts[(slot, colour)] = bag = ([], [], [], []);
            return bag;
        }

        internal List<Part> Parts() => [.. parts.Where(p => p.Value.I.Count > 0).Select(p =>
        {
            var (P, N, UV, I) = Subdivide(p.Value, MaxEdge(p.Key.Slot));
            return new Part(p.Key.Slot, [.. P], [.. N], [.. UV], [.. Enumerable.Repeat(new Vector4(p.Key.Colour, 1), P.Count)], [.. I]);
        })];

        // Faces are split until no edge is longer than the slot's limit. GRID 2's baked sun and sky
        // visibility (SunShadow, SkyVisibility) are per vertex. A coarse wall's only vertices sat
        // against its plinth, cornice and window frames, and the triangles between them carried that
        // occlusion across the wall: in the visual-11 VR lap (s036) the cathedral's walls showed
        // slate-dark and ochre fans from the window corners. Walls get vertices every 2 m. Mouldings
        // and step treads, narrow and long, are only broken along their length. Longest-edge
        // bisection at midpoints splits a shared edge the same way in both faces, so no T-junctions.
        static float MaxEdge(string slot) => slot switch { Render => 2, Trim or Steps => 5, _ => 3 };
        static (List<Vector3> P, List<Vector3> N, List<Vector2> UV, List<int> I) Subdivide((List<Vector3> P, List<Vector3> N, List<Vector2> UV, List<int> I) bag, float maxEdge)
        {
            var (P, N, UV) = (new List<Vector3>(bag.P), new List<Vector3>(bag.N), new List<Vector2>(bag.UV));
            var indices = new List<int>(bag.I.Count); var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!mids.TryGetValue(key, out var m))
                {
                    mids[key] = m = P.Count;
                    P.Add((P[a] + P[b]) / 2); N.Add(Vector3.Normalize(N[a] + N[b])); UV.Add((UV[a] + UV[b]) / 2);
                }
                return m;
            }
            var stack = new Stack<(int A, int B, int C)>();
            for (int i = bag.I.Count - 3; i >= 0; i -= 3) stack.Push((bag.I[i], bag.I[i + 1], bag.I[i + 2]));
            while (stack.Count > 0)
            {
                var (a, b, c) = stack.Pop();
                float ab = Vector3.DistanceSquared(P[a], P[b]), bc = Vector3.DistanceSquared(P[b], P[c]), ca = Vector3.DistanceSquared(P[c], P[a]);
                float longest = MathF.Max(ab, MathF.Max(bc, ca));
                if (longest <= maxEdge * maxEdge) { indices.AddRange([a, b, c]); continue; }
                if (longest == ab) { int m = Mid(a, b); stack.Push((m, b, c)); stack.Push((a, m, c)); }
                else if (longest == bc) { int m = Mid(b, c); stack.Push((a, m, c)); stack.Push((a, b, m)); }
                else { int m = Mid(c, a); stack.Push((m, b, c)); stack.Push((a, b, m)); }
            }
            return (P, N, UV, indices);
        }

        // World-anchored planar UVs in metres: u along the face's horizontal, v down its slope.
        static Vector2 Planar(Vector3 p, Vector3 n)
        {
            var t = MathF.Abs(n.Y) < .9f ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n)) : Vector3.UnitX;
            var b = Vector3.Cross(n, t);
            return new(Vector3.Dot(p, t), -Vector3.Dot(p, b));
        }

        // A flat triangle with the given local normal; the winding follows the normal.
        void FlatTri(string slot, Vector3 colour, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            Vector3 ga = G(a), gb = G(b), gc = G(c), n = GN(normal);
            var cross = Vector3.Cross(gb - ga, gc - ga);
            if (cross.LengthSquared() < 1e-12f) return;
            if (Vector3.Dot(cross, n) < 0) (gb, gc) = (gc, gb);
            var bag = Bag(slot, colour); int i0 = bag.P.Count;
            foreach (var p in new[] { ga, gb, gc }) { bag.P.Add(p); bag.N.Add(n); bag.UV.Add(Planar(p, n)); }
            bag.I.AddRange([i0, i0 + 1, i0 + 2]);
        }
        internal void Tri(string slot, Vector3 colour, Vector3 a, Vector3 b, Vector3 c, bool up = false)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            if (up && n.Z < 0) n = -n;
            FlatTri(slot, colour, a, b, c, n);
        }
        internal void Quad(string slot, Vector3 colour, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool up = false)
        {
            var n = Vector3.Normalize(Vector3.Cross(c - a, d - b));
            if (up && n.Z < 0) n = -n;
            FlatTri(slot, colour, a, b, c, n); FlatTri(slot, colour, a, c, d, n);
        }
        void QuadN(string slot, Vector3 colour, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            FlatTri(slot, colour, a, b, c, n); FlatTri(slot, colour, a, c, d, n);
        }

        // A flight of steps rising toward +x from x0 to the wall at x1: slabs from riser to riser, each
        // from the ground (z 0) to its tread, the first tread at base + rise.
        internal void Flight(float x0, float x1, float y0, float y1, float baseZ, int count, float rise)
        {
            float run = (x1 - x0) / count;
            for (int k = 0; k < count; k++)
                Box(Steps, White, x0 + run * k, k == count - 1 ? x1 : x0 + run * (k + 1), y0, y1, 0, baseZ + rise * (k + 1), Faces.All & ~(Faces.XPos | Faces.Bottom));
        }

        internal void Box(string slot, Vector3 colour, float x0, float x1, float y0, float y1, float z0, float z1, Faces faces = Faces.All)
        {
            static Vector3 V(float x, float y, float z) => new(x, y, z);
            if (faces.HasFlag(Faces.XNeg)) QuadN(slot, colour, V(x0, y0, z0), V(x0, y1, z0), V(x0, y1, z1), V(x0, y0, z1), -Vector3.UnitX);
            if (faces.HasFlag(Faces.XPos)) QuadN(slot, colour, V(x1, y0, z0), V(x1, y1, z0), V(x1, y1, z1), V(x1, y0, z1), Vector3.UnitX);
            if (faces.HasFlag(Faces.YNeg)) QuadN(slot, colour, V(x0, y0, z0), V(x1, y0, z0), V(x1, y0, z1), V(x0, y0, z1), -Vector3.UnitY);
            if (faces.HasFlag(Faces.YPos)) QuadN(slot, colour, V(x0, y1, z0), V(x1, y1, z0), V(x1, y1, z1), V(x0, y1, z1), Vector3.UnitY);
            if (faces.HasFlag(Faces.Bottom)) QuadN(slot, colour, V(x0, y0, z0), V(x1, y0, z0), V(x1, y1, z0), V(x0, y1, z0), -Vector3.UnitZ);
            if (faces.HasFlag(Faces.Top)) QuadN(slot, colour, V(x0, y0, z1), V(x1, y0, z1), V(x1, y1, z1), V(x0, y1, z1), Vector3.UnitZ);
        }

        // A box on a wall: s, h and out ranges; no back.
        internal void WBox(Wall w, string slot, Vector3 colour, float s0, float s1, float h0, float h1, float o0, float o1, bool top = true, bool bottom = true)
        {
            QuadN(slot, colour, w.At(s0, h0, o1), w.At(s1, h0, o1), w.At(s1, h1, o1), w.At(s0, h1, o1), w.N);
            QuadN(slot, colour, w.At(s0, h0, o0), w.At(s0, h0, o1), w.At(s0, h1, o1), w.At(s0, h1, o0), -w.S);
            QuadN(slot, colour, w.At(s1, h0, o0), w.At(s1, h0, o1), w.At(s1, h1, o1), w.At(s1, h1, o0), w.S);
            if (top) QuadN(slot, colour, w.At(s0, h1, o0), w.At(s1, h1, o0), w.At(s1, h1, o1), w.At(s0, h1, o1), Vector3.UnitZ);
            if (bottom) QuadN(slot, colour, w.At(s0, h0, o0), w.At(s1, h0, o0), w.At(s1, h0, o1), w.At(s0, h0, o1), -Vector3.UnitZ);
        }

        internal void Pilaster(Wall w, float c, float width, float h0, float h1, float proud, bool corinthian = false, bool plain = false)
        {
            float half = width / 2;
            WBox(w, Trim, White, c - half, c + half, h0, h1, 0, proud, top: false, bottom: false);
            if (plain) return;
            WBox(w, Trim, White, c - half - .12f, c + half + .12f, h0, h0 + .4f, 0, proud + .12f, bottom: false);   // base
            if (corinthian)
            {
                WBox(w, Trim, White, c - half - .06f, c + half + .06f, h1 - .6f, h1 - .2f, 0, proud + .08f);
                WBox(w, Trim, White, c - half - .16f, c + half + .16f, h1 - .2f, h1, 0, proud + .16f);
            }
            else
            {
                WBox(w, Trim, White, c - half - .04f, c + half + .04f, h1 - .4f, h1 - .3f, 0, proud + .04f);
                WBox(w, Trim, White, c - half - .14f, c + half + .14f, h1 - .3f, h1, 0, proud + .14f);
            }
        }

        // A planar polygon on a wall (any winding), at the given offset out, facing out.
        internal void Polygon(Wall w, string slot, Vector3 colour, List<Vector2> outline, float o)
        {
            var pts = Ccw(outline);
            var tris = Triangulation.EarClip(pts, $"{site.Name} polygon at {w.O}");
            for (int i = 0; i < tris.Count; i += 3) FlatTri(slot, colour, w.At(pts[tris[i]], o), w.At(pts[tris[i + 1]], o), w.At(pts[tris[i + 2]], o), w.N);
        }

        internal void Disc(Wall w, string slot, Vector3 colour, float s, float h, float r, float proud)
        {
            var circle = Circle(s, h, r, 16);
            Polygon(w, slot, colour, circle, proud);
            for (int i = 0; i < circle.Count; i++)
            {
                var a = circle[i]; var b = circle[(i + 1) % circle.Count]; var mid = (a + b) / 2 - new Vector2(s, h);
                QuadN(slot, colour, w.At(a, 0), w.At(b, 0), w.At(b, proud), w.At(a, proud), Vector3.Normalize(w.InPlane(Vector2.Normalize(mid))));
            }
        }

        // A clock: the white dial, a dark ring and the two hands, standing on the wall.
        internal void Clock(Wall w, float s, float h, float r)
        {
            Disc(w, Dial, White, s, h, r, .06f);
            var outer = Circle(s, h, r + .14f, 20); var inner = Circle(s, h, r, 20);
            for (int i = 0; i < 20; i++)
            {
                int j = (i + 1) % 20;
                QuadN(Dark, White, w.At(inner[i], .09f), w.At(inner[j], .09f), w.At(outer[j], .09f), w.At(outer[i], .09f), w.N);
                var mid = Vector2.Normalize((outer[i] + outer[j]) / 2 - new Vector2(s, h));
                QuadN(Dark, White, w.At(outer[i], 0), w.At(outer[j], 0), w.At(outer[j], .09f), w.At(outer[i], .09f), Vector3.Normalize(w.InPlane(mid)));
                QuadN(Dark, White, w.At(inner[i], .06f), w.At(inner[j], .06f), w.At(inner[j], .09f), w.At(inner[i], .09f), -Vector3.Normalize(w.InPlane(mid)));   // over the dial
            }
            Hand(w, s, h, r * .55f, .07f, 2.2f); Hand(w, s, h, r * .85f, .05f, .55f);
        }
        void Hand(Wall w, float s, float h, float length, float width, float angle)
        {
            var d = new Vector2(MathF.Cos(angle), MathF.Sin(angle)); var n = new Vector2(-d.Y, d.X) * width / 2; var c = new Vector2(s, h);
            QuadN(Dark, White, w.At(c - n - d * .1f, .1f), w.At(c + n - d * .1f, .1f), w.At(c + n + d * length, .1f), w.At(c - n + d * length, .1f), w.N);
        }

        // A wall panel with openings: the wall with holes, then each opening's frame, reveal and back.
        internal void Panel(Wall w, string slot, Vector3 colour, float s0, float s1, float h0, float h1, List<Opening> openings)
        {
            var outer = new List<Vector2> { new(s0, h0), new(s1, h0), new(s1, h1), new(s0, h1) };
            var holes = new List<List<Vector2>>();
            foreach (var opening in openings)
            {
                var inner = Ccw(opening.Outline);
                var rim = opening.Frame > 0 ? Offset(inner, opening.Frame) : inner;
                if (rim.Any(p => p.X <= s0 || p.X >= s1 || p.Y <= h0 || p.Y >= h1)) throw new InvalidDataException($"Landmark opening outside its wall panel ({site.Name}).");
                holes.Add(rim);
            }
            var (pts, tris) = Triangulation.WithHoles(outer, holes, $"{site.Name} wall at {w.O}, s {s0}..{s1}, h {h0}..{h1}");
            for (int i = 0; i < tris.Count; i += 3) FlatTri(slot, colour, w.At(pts[tris[i]]), w.At(pts[tris[i + 1]]), w.At(pts[tris[i + 2]]), w.N);
            foreach (var opening in openings)
            {
                var inner = Ccw(opening.Outline);
                float front = 0;
                if (opening.Frame > 0)
                {
                    var rim = Offset(inner, opening.Frame); front = opening.Proud;
                    for (int i = 0; i < inner.Count; i++)
                    {
                        int j = (i + 1) % inner.Count;
                        QuadN(Trim, White, w.At(rim[i], front), w.At(rim[j], front), w.At(inner[j], front), w.At(inner[i], front), w.N);
                        var edge = rim[j] - rim[i]; if (edge.LengthSquared() < 1e-8f) continue;
                        QuadN(Trim, White, w.At(rim[i], 0), w.At(rim[j], 0), w.At(rim[j], front), w.At(rim[i], front), Vector3.Normalize(w.InPlane(new Vector2(edge.Y, -edge.X))));
                    }
                }
                var (revealSlot, revealColour) = opening.Frame > 0 ? (Trim, White) : (slot, colour);
                for (int i = 0; i < inner.Count; i++)
                {
                    int j = (i + 1) % inner.Count; var edge = inner[j] - inner[i]; if (edge.LengthSquared() < 1e-8f) continue;
                    QuadN(revealSlot, revealColour, w.At(inner[i], front), w.At(inner[j], front), w.At(inner[j], -opening.Depth), w.At(inner[i], -opening.Depth),
                        Vector3.Normalize(w.InPlane(new Vector2(-edge.Y, edge.X))));
                }
                var (backSlot, backColour) = opening.Back == Render ? (slot, colour) : (opening.Back, White);
                var back = Triangulation.EarClip(inner, $"{site.Name} opening back at {w.O}");
                for (int i = 0; i < back.Count; i += 3)
                    FlatTri(backSlot, backColour, w.At(inner[back[i]], -opening.Depth), w.At(inner[back[i + 1]], -opening.Depth), w.At(inner[back[i + 2]], -opening.Depth), w.N);
                if (opening.Statue > 0) Figure(Trim, White, w.At(inner.Average(p => p.X), inner.Min(p => p.Y), -opening.Depth * .55f), opening.Statue);
            }
        }

        // A moulding run along a wall from s0 to s1 at height h: the profile extruded; caps close the ends;
        // a mitre (times the profile's offset) extends an end to meet the next wall's run at a corner.
        internal void Run(Wall w, float s0, float s1, float h, (float O, float H)[] profile, string slot, Vector3 colour,
            int copperFrom = int.MaxValue, (bool Start, bool End) cap = default, (float Start, float End) mitre = default)
        {
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                var (o0, z0) = profile[i]; var (o1, z1) = profile[i + 1];
                var d = new Vector2(o1 - o0, z1 - z0); if (d.LengthSquared() < 1e-10f) continue;
                var n2 = Vector2.Normalize(new Vector2(d.Y, -d.X));     // (out, up): right of the profile's run
                var (sl, col) = i >= copperFrom ? (Copper, White) : (slot, colour);
                QuadN(sl, col, w.At(s0 - mitre.Start * o0, h + z0, o0), w.At(s1 + mitre.End * o0, h + z0, o0),
                    w.At(s1 + mitre.End * o1, h + z1, o1), w.At(s0 - mitre.Start * o1, h + z1, o1), Vector3.Normalize(w.N * n2.X + Vector3.UnitZ * n2.Y));
            }
            if (!cap.Start && !cap.End) return;
            var pts = Ccw([.. profile.Select(p => new Vector2(p.O, p.H))]);
            if (MathF.Abs(Triangulation.Area(pts)) < 1e-6f) return;
            var tris = Triangulation.EarClip(pts, $"{site.Name} run cap");
            foreach (var (s, n) in new[] { (s0, -w.S), (s1, w.S) })
            {
                if (s == s0 ? !cap.Start : !cap.End) continue;
                for (int i = 0; i < tris.Count; i += 3)
                    FlatTri(slot, colour, w.At(s, h + pts[tris[i]].Y, pts[tris[i]].X), w.At(s, h + pts[tris[i + 1]].Y, pts[tris[i + 1]].X), w.At(s, h + pts[tris[i + 2]].Y, pts[tris[i + 2]].X), n);
            }
        }

        // A profile swept along a path in a wall's plane (s, h): profile (out, across), across to the path's
        // left (up for a path running in +s); mitred at the path's corners.
        internal void Sweep(Wall w, List<Vector2> path, (float O, float H)[] profile, string slot, Vector3 colour,
            int copperFrom = int.MaxValue, (bool Start, bool End) cap = default)
        {
            int n = path.Count;
            static Vector2 Left(Vector2 d) { d = Vector2.Normalize(d); return new(-d.Y, d.X); }
            var across = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                if (i == 0) across[i] = Left(path[1] - path[0]);
                else if (i == n - 1) across[i] = Left(path[n - 1] - path[n - 2]);
                else
                {
                    var a = Left(path[i] - path[i - 1]); var b = Left(path[i + 1] - path[i]); var m = Vector2.Normalize(a + b);
                    across[i] = m / MathF.Max(.3f, Vector2.Dot(m, a));
                }
            }
            Vector3 P(int i, float o, float a) => w.At(path[i] + across[i] * a, o);
            for (int k = 0; k + 1 < profile.Length; k++)
            {
                var d = new Vector2(profile[k + 1].O - profile[k].O, profile[k + 1].H - profile[k].H); if (d.LengthSquared() < 1e-10f) continue;
                var n2 = Vector2.Normalize(new Vector2(d.Y, -d.X));
                var (sl, col) = k >= copperFrom ? (Copper, White) : (slot, colour);
                for (int i = 0; i + 1 < n; i++)
                {
                    var acrossDir = Vector2.Normalize(Left(path[i + 1] - path[i]));
                    var normal = Vector3.Normalize(w.N * n2.X + w.InPlane(acrossDir) * n2.Y);
                    QuadN(sl, col, P(i, profile[k].O, profile[k].H), P(i + 1, profile[k].O, profile[k].H), P(i + 1, profile[k + 1].O, profile[k + 1].H), P(i, profile[k + 1].O, profile[k + 1].H), normal);
                }
            }
            if (!cap.Start && !cap.End) return;
            var pts = Ccw([.. profile.Select(p => new Vector2(p.O, p.H))]);
            if (MathF.Abs(Triangulation.Area(pts)) < 1e-6f) return;
            var tris = Triangulation.EarClip(pts, $"{site.Name} sweep cap");
            foreach (var (i, sign) in new[] { (0, -1f), (n - 1, 1f) })
            {
                if (i == 0 ? !cap.Start : !cap.End) continue;
                var along = i == 0 ? path[1] - path[0] : path[n - 1] - path[n - 2];
                var normal = Vector3.Normalize(w.InPlane(Vector2.Normalize(along) * sign));
                for (int t = 0; t < tris.Count; t += 3)
                    FlatTri(slot, colour, P(i, pts[tris[t]].X, pts[tris[t]].Y), P(i, pts[tris[t + 1]].X, pts[tris[t + 1]].Y), P(i, pts[tris[t + 2]].X, pts[tris[t + 2]].Y), normal);
            }
        }

        // The volute at a scroll's foot: a drum standing out of the wall with a raised eye.
        internal void Volute(Wall w, float s, float h, float r, float depth) =>
            Revolve(Trim, White, w.At(s, h, -.3f), [(0, 0), (r, 0), (r, depth), (r * .55f, depth), (r * .55f, depth + .15f), (0, depth + .15f)], 16, axis: w.N);

        // An obelisk: pedestal, tapering shaft and a copper ball, standing at p (local).
        internal void Obelisk(Vector3 p, float pedestal, float pedestalHeight, float height)
        {
            float a = pedestal / 2;
            Box(Trim, White, p.X - a, p.X + a, p.Y - a, p.Y + a, p.Z, p.Z + pedestalHeight, Faces.All & ~Faces.Bottom);
            float b0 = pedestal * .32f, b1 = pedestal * .1f, z0 = p.Z + pedestalHeight, z1 = z0 + height;
            Vector3[] lo = [new(p.X - b0, p.Y - b0, z0), new(p.X + b0, p.Y - b0, z0), new(p.X + b0, p.Y + b0, z0), new(p.X - b0, p.Y + b0, z0)];
            Vector3[] hi = [new(p.X - b1, p.Y - b1, z1), new(p.X + b1, p.Y - b1, z1), new(p.X + b1, p.Y + b1, z1), new(p.X - b1, p.Y + b1, z1)];
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4; var mid = (lo[i] + lo[j]) / 2 - new Vector3(p.X, p.Y, z0);
                QuadN(Trim, White, lo[i], lo[j], hi[j], hi[i], Vector3.Normalize(new Vector3(mid.X, mid.Y, .15f * pedestal)));
            }
            Revolve(Copper, White, new(p.X, p.Y, z1 - .02f), Sphere(pedestal * .22f), 10);
        }

        static (float R, float Z)[] Sphere(float r) => [.. Enumerable.Range(0, 7).Select(i => { float a = -MathF.PI / 2 + i * MathF.PI / 6; return (r * MathF.Cos(a), r + r * MathF.Sin(a)); })];

        // A standing robed figure of height h, its feet at p (local).
        internal void Figure(string slot, Vector3 colour, Vector3 p, float h)
        {
            (float R, float Z)[] body = [(0, 0), (.16f, 0), (.17f, .05f), (.15f, .45f), (.12f, .7f), (.14f, .78f), (.13f, .82f), (.05f, .85f), (.06f, .88f), (.075f, .93f), (.06f, .98f), (0, 1)];
            Revolve(slot, colour, p, [.. body.Select(q => (q.R * h, q.Z * h))], 12);
        }

        // A surface of revolution about the axis through c (local; default up): smooth normals, split at
        // turns over 35 degrees; u around at the profile's widest radius, v along the profile, in metres.
        internal void Revolve(string slot, Vector3 colour, Vector3 c, (float R, float Z)[] profile, int segments, Vector3? axis = null, float phase = 0)
        {
            var ax = Vector3.Normalize(axis ?? Vector3.UnitZ);
            var r1 = MathF.Abs(ax.Z) < .9f ? Vector3.Normalize(Vector3.Cross(ax, Vector3.UnitZ)) : Vector3.UnitX;
            var r2 = Vector3.Cross(ax, r1);
            float rRef = MathF.Max(.05f, profile.Max(p => p.R));
            var runs = new List<List<int>> { new() { 0 } };
            for (int i = 1; i < profile.Length; i++)
            {
                runs[^1].Add(i);
                if (i + 1 < profile.Length)
                {
                    var a = new Vector2(profile[i].R - profile[i - 1].R, profile[i].Z - profile[i - 1].Z);
                    var b = new Vector2(profile[i + 1].R - profile[i].R, profile[i + 1].Z - profile[i].Z);
                    if (a.LengthSquared() > 1e-10f && b.LengthSquared() > 1e-10f && Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)) < MathF.Cos(35 * MathF.PI / 180)) runs.Add([i]);
                }
            }
            var length = new float[profile.Length];
            for (int i = 1; i < profile.Length; i++) length[i] = length[i - 1] + Vector2.Distance(new(profile[i].R, profile[i].Z), new(profile[i - 1].R, profile[i - 1].Z));
            var bag = Bag(slot, colour);
            foreach (var run in runs)
            {
                if (run.Count < 2) continue;
                int start = bag.P.Count;
                for (int q = 0; q < run.Count; q++)
                {
                    int j = run[q], prev = run[Math.Max(0, q - 1)], next = run[Math.Min(run.Count - 1, q + 1)];
                    var t = new Vector2(profile[next].R - profile[prev].R, profile[next].Z - profile[prev].Z);
                    var n2 = t.LengthSquared() > 1e-12f ? Vector2.Normalize(new Vector2(t.Y, -t.X)) : new Vector2(0, 1);
                    for (int k = 0; k <= segments; k++)
                    {
                        float a = phase + k * MathF.PI * 2 / segments; var radial = r1 * MathF.Cos(a) + r2 * MathF.Sin(a);
                        bag.P.Add(G(c + ax * profile[j].Z + radial * profile[j].R));
                        bag.N.Add(GN(ax * n2.Y + radial * n2.X));
                        bag.UV.Add(new(a * rRef, -length[j]));
                    }
                }
                int ring = segments + 1;
                for (int q = 0; q + 1 < run.Count; q++)
                    for (int k = 0; k < segments; k++)
                    {
                        int i00 = start + q * ring + k, i01 = i00 + 1, i10 = i00 + ring, i11 = i10 + 1;
                        AddSmooth(bag, i00, i01, i11); AddSmooth(bag, i00, i11, i10);
                    }
            }
        }
        static void AddSmooth((List<Vector3> P, List<Vector3> N, List<Vector2> UV, List<int> I) bag, int a, int b, int c)
        {
            var cross = Vector3.Cross(bag.P[b] - bag.P[a], bag.P[c] - bag.P[a]);
            if (cross.LengthSquared() < 1e-12f) return;
            if (Vector3.Dot(cross, bag.N[a] + bag.N[b] + bag.N[c]) < 0) (b, c) = (c, b);
            bag.I.AddRange([a, b, c]);
        }

        // A dome rib: a small rectangular section standing on the dome along its profile, at angle a.
        internal void Rib(Vector3 c, (float R, float Z)[] profile, float a, float width, float height)
        {
            var radial = new Vector3(MathF.Cos(a), MathF.Sin(a), 0); var tangent = new Vector3(-MathF.Sin(a), MathF.Cos(a), 0);
            Vector3 P(int j, float up, float across)
            {
                int jp = Math.Max(0, j - 1), jn = Math.Min(profile.Length - 1, j + 1);
                var d = new Vector2(profile[jn].R - profile[jp].R, profile[jn].Z - profile[jp].Z); var n2 = Vector2.Normalize(new Vector2(d.Y, -d.X));
                return c + radial * (profile[j].R + n2.X * up) + Vector3.UnitZ * (profile[j].Z + n2.Y * up) + tangent * across;
            }
            float hw = width / 2;
            for (int i = 1; i + 1 < profile.Length; i++)
            {
                Vector3 a0 = P(i, height, -hw), a1 = P(i, height, hw), b0 = P(i + 1, height, -hw), b1 = P(i + 1, height, hw);
                Vector3 s0 = P(i, 0, -hw), s1 = P(i, 0, hw), t0 = P(i + 1, 0, -hw), t1 = P(i + 1, 0, hw);
                var outN = Vector3.Normalize(Vector3.Cross(b0 - a0, a1 - a0));
                if (Vector3.Dot(outN, (a0 + b1) / 2 - (s0 + t1) / 2) < 0) outN = -outN;
                QuadN(Copper, White, a0, a1, b1, b0, outN);
                QuadN(Copper, White, s0, a0, b0, t0, -tangent);
                QuadN(Copper, White, s1, a1, b1, t1, tangent);
            }
        }

        // A lantern: a dark core inside eight white posts between white rings (z0 to z1 above c), under a
        // copper cap and a spike to the given height above c.
        internal void Lantern(Vector3 c, float z0, float z1, float r, (float R, float Z)[] cap, float spike)
        {
            Revolve(Dark, White, c, [(r * .78f, z0), (r * .78f, z1)], 12);
            Revolve(Trim, White, c, [(0, z0 - .01f), (r + .2f, z0 - .01f), (r + .2f, z0 + .3f), (r * .78f, z0 + .3f)], 16);
            Revolve(Trim, White, c, [(r * .78f, z1 - .35f), (r + .25f, z1 - .35f), (r + .25f, z1), (0, z1)], 16);
            for (int k = 0; k < 8; k++)
            {
                float a = k * MathF.PI / 4; var q = c + new Vector3(MathF.Cos(a), MathF.Sin(a), 0) * r;
                Box(Trim, White, q.X - .16f, q.X + .16f, q.Y - .16f, q.Y + .16f, c.Z + z0 + .3f, c.Z + z1 - .35f, Faces.All & ~(Faces.Top | Faces.Bottom));
            }
            Revolve(Copper, White, c, cap, 16);
            Revolve(Copper, White, c, [(.07f, cap[^1].Z - .05f), (.02f, spike), (0, spike)], 6);
            Revolve(Copper, White, c + Vector3.UnitZ * (spike - .9f), Sphere(.13f), 8);
        }

        // An octagonal drum (apothem a) from z0 to z1: arched windows, corner pilasters, the cornice.
        internal void Drum(Vector3 c, float a, float z0, float z1, string slot, Vector3 colour)
        {
            float half = a * MathF.Tan(MathF.PI / 8), mitre = MathF.Tan(MathF.PI / 8);
            for (int k = 0; k < 8; k++)
            {
                float ang = k * MathF.PI / 4; var n = new Vector2(MathF.Cos(ang), MathF.Sin(ang)); var dir = new Vector2(-n.Y, n.X);
                var wall = WallAt(new Vector2(c.X, c.Y) + n * a - dir * half, dir);
                Panel(wall, slot, colour, 0, 2 * half, z0, z1 - 1.0f, [Opening.Arch(half, 26.6f, 1.6f, 28.8f, frame: .25f, proud: .08f, depth: .5f)]);
                Pilaster(wall, .3f, .6f, z0, z1 - 1.0f, .2f, plain: true); Pilaster(wall, 2 * half - .3f, .6f, z0, z1 - 1.0f, .2f, plain: true);
                Run(wall, 0, 2 * half, z1 - 1.0f, [(0, 0), (.25f, 0), (.25f, .3f), (.55f, .6f), (.6f, .8f), (0, 1.0f)], Trim, White, copperFrom: 4, mitre: (mitre, mitre));
            }
        }

        // A square bell tower centred at c (plan), side d: plinth, shaft with corner lesenes, clock stage,
        // belfry with arched openings, crowning cornice and the helmet with its lantern and onion.
        internal void Tower(Vector2 c, float d, string slot, Vector3 colour, TowerSpec t)
        {
            float h = d / 2;
            Vector2[] corners = [c + new Vector2(-h, -h), c + new Vector2(h, -h), c + new Vector2(h, h), c + new Vector2(-h, h)];
            for (int k = 0; k < 4; k++)
            {
                // Counterclockwise seen from above: outside is to the right of each side's direction.
                var wall = WallAt(corners[k], corners[(k + 1) % 4] - corners[k]);
                var shaft = new List<Opening>();
                if (t.ShaftWindows) { shaft.Add(Opening.Rect(h, 6.0f, .9f, 2.5f, frame: .2f, depth: .3f)); shaft.Add(Opening.Arch(h, 10.6f, .9f, 12.2f, frame: .2f, depth: .3f)); }
                Panel(wall, slot, colour, 0, d, 0, t.Shaft, shaft);
                Run(wall, 0, d, 0, PlinthProfile, Steps, White, mitre: (1, 1));
                Panel(wall, slot, colour, 0, d, t.Shaft, t.ClockTop, []);
                Clock(wall, h, (t.Shaft + 1.0f + t.ClockTop) / 2 + .3f, t.ClockRadius);
                Panel(wall, slot, colour, 0, d, t.ClockTop, t.BelfryTop, [Opening.Arch(h, t.Belfry.Sill, t.Belfry.Width, t.Belfry.Spring, frame: .3f, proud: .1f, depth: 1.0f, back: Dark)]);
                if (t.Balustrade) WBox(wall, Trim, White, h - t.Belfry.Width / 2, h + t.Belfry.Width / 2, t.Belfry.Sill - .02f, t.Belfry.Sill + .9f, -.45f, -.2f);
                Panel(wall, slot, colour, 0, d, t.BelfryTop, t.Crown, []);
                Run(wall, 0, d, t.Shaft, [(0, 0), (.2f, 0), (.2f, .25f), (.45f, .5f), (.5f, .8f), (0, 1.0f)], Trim, White, copperFrom: 4, mitre: (1, 1));
                Run(wall, 0, d, t.ClockTop, [(0, 0), (.15f, 0), (.15f, .2f), (.35f, .45f), (.4f, .7f), (0, .7f)], Trim, White, mitre: (1, 1));
                Run(wall, 0, d, t.Crown - .2f, [(0, 0), (.2f, 0), (.2f, .25f), (.45f, .5f), (.6f, .75f), (.6f, .95f), (0, 1.2f)], Trim, White, copperFrom: 5, mitre: (1, 1));
                // Corner lesenes at both ends of each face.
                foreach (var (z0, z1, w, o) in new[] { (1.62f, t.Shaft, .7f, .18f), (t.Shaft + 1.0f, t.ClockTop, .6f, .14f), (t.ClockTop + .7f, t.BelfryTop, .55f, .12f) })
                {
                    WBox(wall, Trim, White, 0, w, z0, z1, 0, o, top: false, bottom: false);
                    WBox(wall, Trim, White, d - w, d, z0, z1, 0, o, top: false, bottom: false);
                }
            }
            var top = new Vector3(c, t.Crown + 1.0f);
            Box(Copper, White, c.X - h, c.X + h, c.Y - h, c.Y + h, t.Crown - .1f, t.Crown + 1.0f, Faces.Top);
            Revolve(Copper, White, top, t.Helmet, 16, phase: MathF.PI / 16);
            Lantern(top, t.Lantern.Bottom, t.Lantern.Top, t.Lantern.Radius, t.Upper, t.Upper[^1].Z + 1.6f);
        }

        // A gable roof along the ridge a -> b (plan), half width at the eaves, eaves and ridge heights.
        internal void Gable(Vector2 a, Vector2 b, float halfWidth, float eave, float ridge, string slot)
        {
            var n = Outward(Vector2.Normalize(b - a)) * halfWidth;
            static Vector3 V(Vector2 p, float z) => new(p.X, p.Y, z);
            Quad(slot, White, V(a + n, eave), V(b + n, eave), V(b, ridge), V(a, ridge), up: true);
            Quad(slot, White, V(a - n, eave), V(b - n, eave), V(b, ridge), V(a, ridge), up: true);
        }

        // ------------------------------------------------------------------------------------------
        static List<Vector2> Ccw(List<Vector2> outline) => Triangulation.Area(outline) < 0 ? [.. Enumerable.Reverse(outline)] : [.. outline];
        static List<Vector2> Circle(float s, float h, float r, int n) => [.. Enumerable.Range(0, n).Select(i => new Vector2(s + r * MathF.Cos(i * MathF.PI * 2 / n), h + r * MathF.Sin(i * MathF.PI * 2 / n)))];

        // A counterclockwise outline offset outward by d (mitred).
        static List<Vector2> Offset(List<Vector2> outline, float d)
        {
            int n = outline.Count; var result = new List<Vector2>(n);
            static Vector2 Normal(Vector2 e) { e = Vector2.Normalize(e); return new(e.Y, -e.X); }
            for (int i = 0; i < n; i++)
            {
                var n1 = Normal(outline[i] - outline[(i + n - 1) % n]); var n2 = Normal(outline[(i + 1) % n] - outline[i]);
                float k = 1 + Vector2.Dot(n1, n2);
                result.Add(outline[i] + (k < .2f ? n1 + n2 : (n1 + n2) / k) * d);
            }
            return result;
        }
    }
}

// Polygon triangulation: ear clipping, with holes bridged to the outline (Eberly).
internal static class Triangulation
{
    internal static float Area(IReadOnlyList<Vector2> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += (double)q.X * r.Y - (double)r.X * q.Y; }
        return (float)(a / 2);
    }

    static double Cross(Vector2 o, Vector2 a, Vector2 b) => ((double)a.X - o.X) * ((double)b.Y - o.Y) - ((double)a.Y - o.Y) * ((double)b.X - o.X);

    static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        const double E = -1e-9;
        return Cross(a, b, p) >= E && Cross(b, c, p) >= E && Cross(c, a, p) >= E;
    }

    // Triangles (index triples) of a simple counterclockwise polygon.
    internal static List<int> EarClip(IReadOnlyList<Vector2> pts, string what)
    {
        var idx = Enumerable.Range(0, pts.Count).ToList(); var tris = new List<int>();
        int guard = 0;
        while (idx.Count > 3)
        {
            if (++guard > 200000) throw new InvalidDataException($"Landmark triangulation did not finish ({what}).");
            bool clipped = false;
            for (int i = 0; i < idx.Count && !clipped; i++)
            {
                int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                if (Cross(pts[a], pts[b], pts[c]) <= 1e-12) continue;
                bool blocked = false;
                foreach (int j in idx)
                {
                    if (j == a || j == b || j == c) continue;
                    var p = pts[j];
                    if (p == pts[a] || p == pts[b] || p == pts[c]) continue;
                    if (InTriangle(p, pts[a], pts[b], pts[c])) { blocked = true; break; }
                }
                if (blocked) continue;
                tris.AddRange([a, b, c]); idx.RemoveAt(i); clipped = true;
            }
            if (!clipped)
            {
                // Only degenerate (collinear) corners are left: drop one.
                int drop = -1;
                for (int i = 0; i < idx.Count && drop < 0; i++)
                    if (Math.Abs(Cross(pts[idx[(i + idx.Count - 1) % idx.Count]], pts[idx[i]], pts[idx[(i + 1) % idx.Count]])) <= 1e-9) drop = i;
                if (drop < 0) throw new InvalidDataException($"Landmark polygon has no ear ({what}, {idx.Count} of {pts.Count} corners left: {string.Join(" ", idx.Take(12).Select(i => $"({pts[i].X:0.###},{pts[i].Y:0.###})"))}).");
                idx.RemoveAt(drop);
            }
        }
        if (idx.Count == 3 && Cross(pts[idx[0]], pts[idx[1]], pts[idx[2]]) > 1e-12) tris.AddRange(idx);
        return tris;
    }

    // Whether the segment from corner i to b starts into the polygon's inside (counterclockwise polygon).
    static bool LocallyInside(List<Vector2> poly, int i, Vector2 b)
    {
        var a = poly[i]; var p = poly[(i + poly.Count - 1) % poly.Count]; var n = poly[(i + 1) % poly.Count];
        return Cross(p, a, n) > 0 ? Cross(a, n, b) > 0 && Cross(p, a, b) > 0 : Cross(a, n, b) > 0 || Cross(p, a, b) > 0;
    }

    // A counterclockwise outline with holes inside it: the bridged points and their triangles.
    internal static (List<Vector2> Points, List<int> Triangles) WithHoles(List<Vector2> outer, List<List<Vector2>> holes, string what)
    {
        var poly = Area(outer) < 0 ? Enumerable.Reverse(outer).ToList() : [.. outer];
        foreach (var hole0 in holes.OrderByDescending(h => h.Max(p => p.X)))
        {
            var hole = Area(hole0) > 0 ? Enumerable.Reverse(hole0).ToList() : [.. hole0];   // clockwise
            int mi = 0; for (int i = 1; i < hole.Count; i++) if (hole[i].X > hole[mi].X) mi = i;
            var m = hole[mi];
            // The nearest outline edge the ray +x from m meets.
            double best = double.MaxValue; int edge = -1; var hit = default(Vector2);
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                if (a.Y == b.Y || m.Y < Math.Min(a.Y, b.Y) || m.Y > Math.Max(a.Y, b.Y)) continue;
                double x = a.X + (double)(m.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                if (x < m.X - 1e-9 || x >= best) continue;
                best = x; edge = i; hit = new((float)x, m.Y);
            }
            if (edge < 0) throw new InvalidDataException($"Landmark wall hole not inside its outline ({what}).");
            int pi = poly[edge].X > poly[(edge + 1) % poly.Count].X ? edge : (edge + 1) % poly.Count;
            // A reflex vertex inside (m, hit, P) blocks the view: take the one nearest the ray's angle.
            var target = poly[pi]; double bestAngle = double.MaxValue;
            var (t0, t1, t2) = (m, hit, target);
            if (Cross(t0, t1, t2) < 0) (t1, t2) = (t2, t1);
            double bestDistance = double.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                var v = poly[i];
                if (v == target || Cross(poly[(i + poly.Count - 1) % poly.Count], v, poly[(i + 1) % poly.Count]) >= 0) continue;
                if (!InTriangle(v, t0, t1, t2)) continue;
                double angle = Math.Abs(Math.Atan2(v.Y - m.Y, v.X - m.X)), distance = Vector2.DistanceSquared(v, m);
                if (angle < bestAngle - 1e-9 || (angle < bestAngle + 1e-9 && distance < bestDistance)) { bestAngle = angle; bestDistance = distance; pi = i; }
            }
            // A corner earlier bridges already reach appears more than once: splice into the copy whose
            // corner angle holds the new bridge, or the bridges cross there.
            for (int i = 0; i < poly.Count; i++)
                if (poly[i] == poly[pi] && LocallyInside(poly, i, m)) { pi = i; break; }
            var spliced = new List<Vector2>(poly.Count + hole.Count + 2);
            spliced.AddRange(poly.Take(pi + 1));
            for (int k = 0; k <= hole.Count; k++) spliced.Add(hole[(mi + k) % hole.Count]);
            spliced.Add(poly[pi]);
            spliced.AddRange(poly.Skip(pi + 1));
            poly = spliced;
        }
        return (poly, EarClip(poly, what));
    }
}
