using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GRID2VR;

internal static class GraphicsPresetTests
{
    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? text = null)
    { if (!value) throw new InvalidOperationException("Graphics preset regression: " + text); }
    private static void Reject(Action action)
    {
        var rejected = false;
        try { action(); } catch (ArgumentException) { rejected = true; }
        Check(rejected);
    }

    internal static void Run(string root, SessionClient fixture)
    {
        var client = new SessionClient(Path.Combine(fixture.Root, "expanded-graphics"));
        Check(!client.UseAdvancedView(new())); // Fresh install starts Simple.
        var original = fixture.Load();
        var legacy = new GraphicsOptions(237, false, "8xmsaa", "medium", "high", "low", "high", 175, "4xmsaa")
        { VrRenderScale = 137, DesktopRenderScale = 219, HudDistance = 4.5m, HudSize = 130, HudHeight = -7, HudRight = 2, HudFollowView = true, DesktopBorderless = false };
        var choices = original with { Graphics = legacy };
        client.Save(choices);
        Check(client.UseAdvancedView(new())); // Existing install keeps Advanced.
        Check(!client.UseAdvancedView(new(AdvancedView: false)) && client.UseAdvancedView(new(AdvancedView: true)));
        Check(GraphicsCatalog.Categories.Count == 21 && GraphicsCatalog.Presets.Count == 5);
        Check(GraphicsCatalog.PresetId(new()) == "working");
        foreach (var category in GraphicsCatalog.Categories)
        {
            Check(GraphicsCatalog.Get(new(), category.Field) == category.Default);
            foreach (var choice in category.Choices)
            {
                if (!category.Available && choice.Id != category.Default)
                { Reject(() => GraphicsCatalog.WithQuality(legacy, new Dictionary<string, string> { [category.Field] = choice.Id })); continue; }
                var graphics = GraphicsCatalog.WithQuality(legacy, new Dictionary<string, string> { [category.Field] = choice.Id });
                client.Save(choices with { Graphics = graphics }); Check(client.Load().Graphics == graphics);
                Check(GraphicsCatalog.Get(graphics, category.Field) == choice.Id);
                Check(graphics.VrRenderScale == 137 && graphics.EffectiveDesktopRenderScale == 219 && graphics.VrMsaa == "4xmsaa" && graphics.HudDistance == 4.5m);
            }
            Reject(() => GraphicsCatalog.WithQuality(legacy, new Dictionary<string, string> { [category.Field] = "invented" }));
        }
        Reject(() => GraphicsCatalog.WithQuality(legacy, new Dictionary<string, string> { ["RenderScale"] = "100" }));
        foreach (var preset in GraphicsCatalog.Presets)
        {
            var graphics = GraphicsCatalog.ApplyPreset(legacy, preset.Id);
            Check(GraphicsCatalog.PresetId(graphics) == preset.Id);
            Check(graphics.VrRenderScale == legacy.VrRenderScale && graphics.EffectiveDesktopRenderScale == legacy.EffectiveDesktopRenderScale && graphics.VrMsaa == legacy.VrMsaa && graphics.DesktopMsaa == legacy.DesktopMsaa);
            Check(graphics.IntelAOIT == "off" && graphics.IntelAVSM == "off");
            client.Save(choices with { Graphics = graphics }); Check(client.Load().Graphics == graphics);
            foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
            foreach (var vr in new[] { false, true })
            {
                var args = client.LaunchCommand(choices with { Graphics = graphics, LaunchMode = mode }, vr).ArgumentList;
                var payload = Convert.FromBase64String(args[args.IndexOf("-GraphicsQualityBase64") + 1]);
                var expanded = JsonSerializer.Deserialize<Dictionary<string, string>>(payload)!;
                Check(expanded.Count == 17 && expanded.All(p => GraphicsCatalog.Get(graphics, p.Key) == p.Value));
                Check(!expanded.Keys.Intersect(GraphicsCatalog.LegacyFields).Any());
                Check(args[args.IndexOf("-CrowdDetail") + 1] == graphics.CrowdDetail);
            }
        }
        var potato = GraphicsCatalog.ApplyPreset(legacy, "potato");
        Check(GraphicsCatalog.PresetId(potato) == "potato" && potato.VrRenderScale == 70 && potato.VrMsaa == "off");
        Check(potato.CrowdDetail == "off" && potato.VehicleDetail == "low" && potato.Shadows == "ultralow" && potato.SoftAmbientOcclusion == "off");
        Check(potato.EffectiveDesktopRenderScale == 219 && potato.DesktopMsaa == "8xmsaa" && potato.HeadsetScale == 175 && potato.HudDistance == 4.5m);
        var custom = potato with { Shadows = "medium" };
        Check(GraphicsCatalog.PresetId(custom) == "custom");
        var oldJson = "{\"Graphics\":{\"RenderScale\":237,\"TreeDetail\":\"medium\",\"CrowdDetail\":\"low\",\"VrMsaa\":\"4xmsaa\"}}";
        var upgraded = SessionClient.ParseChoices(oldJson).Graphics;
        Check(upgraded.RenderScale == 237 && upgraded.TreeDetail == "medium" && upgraded.CrowdDetail == "low" && upgraded.VrMsaa == "4xmsaa" && upgraded.SoftAmbientOcclusion == "on" && upgraded.Shadows == "ultra");
        RunProfilePipeline(root, client, legacy);
        fixture.Save(original);
    }

    private static void RunProfilePipeline(string root, SessionClient client, GraphicsOptions original)
    {
        using var catalogStream = typeof(GraphicsCatalog).Assembly.GetManifestResourceStream("GRID2VR.GraphicsOptions.json")!;
        var catalogHash = Convert.ToHexStringLower(SHA256.HashData(catalogStream));
        foreach (var preset in GraphicsCatalog.Presets.Select(p => p.Id).Append("potato").Append("vrbalanced"))
        foreach (var mode in new[] { "VR", "Desktop" })
        {
            var graphics = GraphicsCatalog.ApplyPreset(original, preset);
            var output = Path.Combine(client.Root, $"profile-{preset}-{mode}.xml");
            var info = new ProcessStartInfo(AppPaths.Python(root))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = root };
            info.Environment.Remove("PYTHONHOME"); info.Environment.Remove("PYTHONPATH");
            info.Environment["PYTHONDONTWRITEBYTECODE"] = "1"; info.Environment["PYTHONNOUSERSITE"] = "1";
            foreach (var argument in new[] { "-B", Path.Combine(root, "tools", "graphics_profile.py"), "--output", output,
                "--game-root", Path.Combine(client.Root, "inert-game"), "--mode", mode, "--quality-base64", GraphicsCatalog.EncodeExpanded(graphics),
                "--tree-detail", graphics.TreeDetail, "--object-detail", graphics.ObjectDetail, "--crowd-detail", graphics.CrowdDetail,
                "--texture-filtering", graphics.TextureFiltering, "--vr-msaa", graphics.VrMsaa, "--desktop-msaa", graphics.DesktopMsaa,
                "--render-scale", graphics.EffectiveDesktopRenderScale.ToString(System.Globalization.CultureInfo.InvariantCulture) }) info.ArgumentList.Add(argument);
            if (mode == "VR")
                foreach (var argument in new[] { "--scene-width", (2400 * graphics.VrRenderScale / 100).ToString(), "--scene-height", (2600 * graphics.VrRenderScale / 100).ToString() })
                    info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000)) { process.Kill(entireProcessTree: true); throw new IOException("Offline graphics fixture timed out."); }
            var text = stdout.GetAwaiter().GetResult(); var error = stderr.GetAwaiter().GetResult();
            if (process.ExitCode != 0) throw new IOException("Offline graphics fixture failed: " + error);
            using var document = JsonDocument.Parse(text);
            var receipt = document.RootElement;
            Check(receipt.GetProperty("catalogSha256").GetString() == catalogHash);
            Check(receipt.GetProperty("sha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(output))));
            foreach (var category in GraphicsCatalog.Categories)
                Check(receipt.GetProperty("qualityChoices").GetProperty(category.Field).GetString() == GraphicsCatalog.Get(graphics, category.Field));
            Check(receipt.GetProperty("resolution").GetProperty("multisampling").GetString() == (mode == "VR" ? graphics.VrMsaa : graphics.DesktopMsaa));
            Check(receipt.GetProperty("installed").ValueKind == JsonValueKind.False);
        }
    }
}
