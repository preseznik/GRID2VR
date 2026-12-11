using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using ModelRoot = SharpGLTF.Schema2.ModelRoot;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace GRID2VR.Tracks;

// The original Blender city has baked world-space geometry and one UV-mapped PNG
// per material. Reuse Ljubljana's tile batching, tangent calculation and ambient bake.
internal static class SpillwayVisuals
{
    static readonly string[] Slots = ["Asphalt", "Concrete", "Housing", "Office", "Shutter", "SignRose",
        "Chevron", "Paint", "Iron", "Amber", "Cyan", "Awning", "Channel", "Tube", "Rose", "Patina",
        "Facades", "Stalls", "Neon", "ArcadeRoad", "BridgeRoad", "Kerb", "Caution",
        "Tenement", "Glass", "Gallery", "StartRoad", "TramRoad", "DeckRoad",
        "Depth", "Cloud", "GateBoard", "PortBoard", "QuayBoard"];

    // A preset replaces the whole visible city and its visibility cells. Share the road
    // alignment and gates, never the base city's tile numbers or collision inputs.
    internal static AcSource City(AcSource road, string root, TrackDefinition definition, string set)
    {
        var city = new AcSource { Origin = road.Origin, Gates = road.Gates, Length = road.Length };
        string Input(string relative)
        {
            var path = Files.Inside(root, relative);
            city.Inputs[path] = Files.Hash(path);
            return path;
        }
        var track = definition.AcTrack;
        city.Report = Read(city, Input, track, $"Content/SourceArt/GLB/Tracks/{track}/Runtime/SM_{track}_Environment_{set}.glb", set);
        SourcePins.CheckInputs(definition, root, city.Inputs);
        return city;
    }

    internal static object Read(AcSource source, Func<string, string> input, string track, string environment, string? set = null)
    {
        var surfaces = new Dictionary<string, GoRacerVisuals.Surface>(StringComparer.Ordinal);
        string[] slots = track == "SpillwayNineSnow" ? [.. Slots, "LoopBoard", "LoopRoad", "Snow", "Sleigh"] : Slots;
        foreach (string slot in slots)
        {
            string texture = "spillway_" + slot.ToLowerInvariant();
            bool styled = slot is "Facades" or "Stalls" or "Iron" or "Shutter" or "Concrete" or "Patina"
                or "Awning" or "Cyan" or "Rose" or "Tube" or "Amber" or "Kerb" or "Caution" or "SignRose" or "Glass" or "Tenement"
                || (slot == "Neon" && set == "day_alt");
            var name = set != null && styled ? $"{set}_{slot}" : slot;
            using var image = Image.Load<Rgba32>(input($"Content/SourceArt/{track}/Textures/{name}.png"));
            if (slot is "Facades" or "Stalls" or "Neon")
                image.Mutate(op => op.Resize(1024, 1024, KnownResamplers.Lanczos3));
            var pixels = new Rgba32[image.Width * image.Height];
            image.CopyPixelDataTo(pixels);
            var encoder = new BcEncoder(CompressionFormat.Bc1);
            encoder.OutputOptions.GenerateMipMaps = true;
            using var buffer = new MemoryStream();
            encoder.EncodeToDds(MemoryMarshal.AsBytes(pixels.AsSpan()), image.Width, image.Height, PixelFormat.Rgba32).Write(buffer);
            var bytes = buffer.ToArray();
            source.Textures.Add(texture, new(bytes, Convert.ToHexString(SHA256.HashData(bytes))));
            bool road = slot is "Asphalt" or "ArcadeRoad" or "BridgeRoad" or "StartRoad" or "TramRoad" or "DeckRoad" or "LoopRoad";
            // The Atlantis palette uses blue and coral as painted trim.
            bool lightbox = slot is "Tube" or "Amber" or "Depth" or "Cloud"
                || (set != "day_alt" && slot is "Cyan" or "Rose");
            float gain = slot switch
            {
                "Facades" when set == "night" || track == "SpillwayNineSnow" => .29f,
                "Facades" when set == "day_alt" => .4f,
                "Stalls" or "LoopBoard" => .27f,
                "Snow" or "Sleigh" => .52f,
                "Tenement" or "Glass" => .295f,
                "Gallery" => .26f,
                "Depth" or "Cloud" => .31f,
                "GateBoard" or "PortBoard" or "QuayBoard" => .27f,
                "Neon" or "SignRose" => .39f,
                "Facades" or "Kerb" or "Caution" or "Concrete" => .43f,
                _ when lightbox => .46f,
                _ when road => .43f,
                _ => .3f,
            };
            var material = new Material(texture, texture, "ksPerPixel", 0, false, new() { ["txDiffuse"] = texture })
            {
                Properties = { ["ksAmbient"] = [gain], ["ksDiffuse"] = [gain],
                    [TrackVisuals.SpecularProperty] = [road ? 52 : slot is "Depth" or "Cloud" ? 0 : 10] },
            };
            if (lightbox) material.Properties[TrackVisuals.Lightbox] = [1];
            else material.Properties[SpillwayLighting.Receiver] = [1];
            surfaces.Add(slot, new(material));
        }
        var model = ModelRoot.Load(input(environment));
        foreach (var node in model.LogicalNodes.Where(n => n.Mesh is not null))
        {
            if (!node.WorldMatrix.IsIdentity) throw new InvalidDataException("Spillway city meshes must be in world space.");
            var transit = Transit.Read(node.Name);
            foreach (var primitive in node.Mesh.Primitives)
            {
                string slot = primitive.Material?.Name ?? "";
                if (!surfaces.TryGetValue(slot, out var surface)) throw new InvalidDataException("Unknown Spillway material: " + slot);
                if (transit != null)
                {
                    var template = surface.Material;
                    string id = template.Id + "_" + transit.Group;
                    if (!surfaces.TryGetValue(id, out surface))
                    {
                        var material = template with { Id = id, Transit = transit, Properties = new(template.Properties) };
                        material.Properties.Remove(SpillwayLighting.Receiver);
                        surfaces.Add(id, surface = new(material));
                    }
                }
                var p = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var n = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
                var uv = primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
                foreach (var (a, b, c) in primitive.GetTriangleIndices())
                {
                    // A metre of road is a single 18 m wide quad. Sample the interior for lamp
                    // pools and shadows, preserving the original diagonals, normals and UVs.
                    if (slot is "Asphalt" or "ArcadeRoad" or "BridgeRoad" or "StartRoad" or "TramRoad" or "DeckRoad" or "LoopRoad"
                        or "Neon" or "SignRose" or "Stalls" or "GateBoard" or "PortBoard" or "QuayBoard" or "LoopBoard")
                    {
                        SpillwayLighting.Subdivide(surface, (p[a], n[a], uv[a]), (p[b], n[b], uv[b]), (p[c], n[c], uv[c]));
                        continue;
                    }
                    surface.Add(p[a], n[a], uv[a], Vector4.Zero, 1);
                    surface.Add(p[b], n[b], uv[b], Vector4.Zero, 1);
                    surface.Add(p[c], n[c], uv[c], Vector4.Zero, 1);
                }
            }
        }
        var all = surfaces.Values.SelectMany(s => GoRacerVisuals.Meshes(s, source.Origin)).ToList();
        var (meshes, ambient) = SkyVisibility.Bake(all.Where(m => m.Material.Transit == null).ToList());
        source.Visuals.AddRange(meshes);
        source.Visuals.AddRange(all.Where(m => m.Material.Transit != null));
        return new { TrianglesByMaterial = surfaces.ToDictionary(s => s.Key, s => s.Value.Triangles), SkyVisibility = ambient };
    }
}
