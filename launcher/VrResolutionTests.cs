using System.Text.Json;

namespace GRID2VR;

internal static class VrResolutionTests
{
    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new InvalidOperationException("VR resolution regression: " + expression); }

    internal static void Run(SessionClient client)
    {
        var original = client.Load();
        Check(new Choices().Graphics.VrRenderScale == 100);
        foreach (var (render, output) in new[] { (100, 100), (200, 200), (300, 200), (237, 175), (50, 25) })
        {
            var legacy = SessionClient.ParseChoices(JsonSerializer.Serialize(new { Graphics = new { RenderScale = render, HeadsetScale = output, UseVrResolutionPreset = true } }));
            Check(legacy.Graphics.VrRenderScale == 100 && legacy.Graphics.RenderScale == render && legacy.Graphics.HeadsetScale == output && legacy.Graphics.EffectiveDesktopRenderScale == render);
            client.Save(legacy); Check(client.Load() == legacy);
        }
        foreach (var scale in new[] { 50, 75, 100, 137, 200, 300 })
        {
            var selected = original with { Graphics = original.Graphics with { VrRenderScale = scale, DesktopRenderScale = 237 } };
            client.Save(selected); Check(client.Load() == selected);
            foreach (var mode in new[] { "Normal", "Practice", "Race" })
                foreach (var vr in new[] { false, true })
                {
                    var args = client.LaunchCommand(selected with { LaunchMode = mode }, vr).ArgumentList;
                    Check(!args.Contains("-HeadsetScale") && args.Contains("-VrRenderScale") == vr);
                    if (vr) Check(args[args.IndexOf("-VrRenderScale") + 1] == scale.ToString());
                    else Check(args[args.IndexOf("-RenderScale") + 1] == "237");
                }
        }
        var headset = HeadsetResolution.Parse("{\"runtime\":\"VDXR\",\"headset\":\"Test headset\",\"width\":2400,\"height\":2600}", "VDXR");
        var systemHeadset = HeadsetResolution.Parse("{\"runtime\":\"Default\",\"runtimeName\":\"VendorOpenXR\",\"headset\":\"Test headset\",\"width\":2400,\"height\":2600}", "Default");
        Check(systemHeadset.Summary(100).Contains("Default OpenXR (VendorOpenXR)"));
        var selectedRuntime = original with { Runtime = "Default" };
        client.Save(selectedRuntime); Check(client.Load() == selectedRuntime);
        var launch = client.LaunchCommand(selectedRuntime, true).ArgumentList;
        Check(launch[launch.IndexOf("-XrRuntime") + 1] == "Default");
        var query = client.HeadsetQueryCommand("Default", []).ArgumentList;
        Check(query[query.IndexOf("-Runtime") + 1] == "Default");
        Check(headset.Summary(50).Contains("Render: 1200 × 1300 per eye") && headset.Summary(100).Contains("Render: 2400 × 2600 per eye"));
        Check(headset.Summary(150).Contains("Render: 3600 × 3900 per eye") && headset.Summary(150).Contains("Output: 2400 × 2600 per eye"));
        Check(!headset.Summary(200).Contains("Exceeds renderer limits"));
        var quest = new HeadsetResolution("VDXR", "Meta Quest 3", 3072, 3264);
        Check(quest.Summary(150).Contains("Render: 4608 × 4896 per eye") && quest.Summary(200).Contains("Render: 6144 × 6528 per eye"));
        Check(quest.MaximumRenderScale == 251 && !quest.Summary(251).Contains("Exceeds renderer limits") && quest.Summary(252).Contains("Exceeds renderer limits"));
        // Field of view shrinks the scene with the renderer's arithmetic; output stays fixed.
        Check(quest.Summary(150, 80, 80).Contains("Render: 3686 × 3916 per eye at 150%, 80% field of view.") && quest.Summary(150, 80, 80).Contains("Output: 3072 × 3264 per eye"));
        Check(quest.MaximumRenderScaleAt(80, 80) == 300 && !quest.Summary(300, 80, 80).Contains("Exceeds renderer limits"));
        Check(quest.Summary(150, 100, 80).Contains("Render: 4608 × 3916 per eye at 150%, 80% field of view, top and bottom."));
        Check(new HeadsetResolution("VDXR", "Small", 640, 640).Summary(50, 70, 70).Contains("Below the renderer minimum"));
        // Field of view goes down to 10% with either crop; 10% of a Quest 3 is below the renderer's minimum scene.
        Check(quest.Summary(100, 10, 10).Contains("Below the renderer minimum") && !quest.Summary(100, 11, 11).Contains("Below the renderer minimum"));
        foreach (var (fov, crop) in new[] { (100, "all"), (85, "all"), (70, "all"), (50, "all"), (10, "all"), (80, "vertical"), (50, "vertical"), (10, "vertical"), (100, "vertical") })
        {
            var selected = original with { Graphics = original.Graphics with { VrFieldOfView = fov, VrFieldOfViewCrop = crop } };
            client.Save(selected); Check(client.Load() == selected);
            var vrArgs = client.LaunchCommand(selected, true).ArgumentList; var desktopArgs = client.LaunchCommand(selected, false).ArgumentList;
            Check(!desktopArgs.Contains("-VrFieldOfView") && vrArgs.Contains("-VrFieldOfView") == fov < 100);
            Check(vrArgs.Contains("-VrFieldOfViewCrop") == (fov < 100 && crop == "vertical"));
            if (fov < 100) Check(vrArgs[vrArgs.IndexOf("-VrFieldOfView") + 1] == fov.ToString());
            if (fov < 100 && crop == "vertical") Check(vrArgs[vrArgs.IndexOf("-VrFieldOfViewCrop") + 1] == "Vertical");
            Check(selected.Graphics.VrFieldOfViewX == (crop == "vertical" ? 100 : fov) && selected.Graphics.VrFieldOfViewY == fov);
        }
        foreach (var (fov, crop) in new[] { (9, "all"), (9, "vertical"), (101, "all"), (80, "sideways") })
        {
            var rejected = false;
            try { client.Save(original with { Graphics = original.Graphics with { VrFieldOfView = fov, VrFieldOfViewCrop = crop } }); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected);
        }
        foreach (var scale in new[] { 49, 301 })
        {
            var rejected = false;
            try { client.Save(original with { Graphics = original.Graphics with { VrRenderScale = scale } }); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected);
        }
        foreach (var invalid in new[] { headset with { Runtime = "SteamVR" }, headset with { Width = 0 }, headset with { Width = 8193 }, headset with { Width = 8192, Height = 8192 } })
        {
            var rejected = false;
            try { HeadsetResolution.Parse(JsonSerializer.Serialize(invalid), "VDXR"); } catch (IOException) { rejected = true; }
            Check(rejected);
        }
        client.Save(original);
    }
}
