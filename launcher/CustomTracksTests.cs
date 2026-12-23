namespace GRID2VR;

internal static class CustomTracksTests
{
    internal static void Run(string repository, string fixture, SessionClient client)
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception("Custom tracks: " + message); }
        // Event labels: converted g2vr_ locations are named and marked; stock names are unchanged.
        Check(SessionClient.LocationLabel("circuits/g2vr_nordschleife") == "Nordschleife (custom)", "custom event label");
        Check(SessionClient.LocationLabel("circuits/brands_hatch") == "Brands Hatch" && !SessionClient.LocationLabel("circuits/g2vr_").Contains("(custom)"), "stock and degenerate labels");
        Check(SessionClient.LocationLabel("circuits/g2vr_misty_loch") == "Misty Loch (custom)", "multi-word custom event label");
        // Ids, locations and packs must match tools/track-converter/TrackDefinitions.cs.
        Check(CustomTracks.Supported.Select(s => (s.Id, s.SourceTrack, s.Layout, s.Pack, s.SteamAppId)).SequenceEqual(new[]
        {
            ("circuits/g2vr_nordschleife/route_0", "ks_nordschleife", "nordschleife", "nordschleife", "244210"),
            ("circuits/g2vr_misty_loch/route_0", "rt_misty_loch", "normal", "misty_loch", "244210"),
            ("circuits/g2vr_misty_loch/route_1", "rt_misty_loch", "reverse", "misty_loch", "244210"),
            ("circuits/g2vr_ljubljana_city/route_0", "LjubljanaCity", "route_0", "ljubljana_city", ""),
            ("circuits/g2vr_spillway_nine/route_0", "SpillwayNine", "route_0", "spillway_nine", ""),
            ("circuits/g2vr_spillway_reverse/route_0", "SpillwayNineReverse", "route_0", "spillway_reverse", ""),
            ("circuits/g2vr_spillway_snow/route_0", "SpillwayNineSnow", "route_0", "spillway_snow", ""),
        }), "the supported sources match the converter's locations");
        // Ljubljana City installs from its track pack, with the converter's Evening and Morning Fog presets.
        var ljubljana = CustomTracks.PackSource("ljubljana_city")!;
        var spillway = CustomTracks.PackSource("spillway_nine")!;
        Check(spillway.Kind == CustomTrackKind.Pack && spillway.Conditions[0].Lighting == "night" &&
              !CustomTracks.Listed(spillway, null), "Spillway Nine defaults to Market Night and stays hidden until available");
        var reverse = CustomTracks.PackSource("spillway_reverse")!;
        var winter = CustomTracks.PackSource("spillway_snow")!;
        Check(reverse.Kind == CustomTrackKind.Pack && winter.Kind == CustomTrackKind.Pack &&
              CustomTracks.Lighting(spillway.Id, "golden_sunset") == "day_alt" &&
              reverse.Conditions.Select(c => c.Lighting).SequenceEqual(["day_alt", "night", "day"]) &&
              CustomTracks.Lighting(winter.Id, "snow_mist") == "night_alt" &&
              CustomTracks.Lighting(winter.Id, "market_night") == "day", "Spillway layouts expose only their installed lighting sets");
        Check(ljubljana.Kind == CustomTrackKind.Pack && CustomTracks.Supported.Where(s => s != ljubljana && s != spillway && s != reverse && s != winter).All(s => s.Kind == CustomTrackKind.Convert) &&
              ljubljana.Conditions.Select(c => c.Lighting).SequenceEqual(["day", "day_alt", "night_alt"]), "Ljubljana City is a track pack with its presets");
        var routes = new[] { spillway, reverse, winter };
        var offers = routes.ToDictionary(s => s.Id, s => new CustomTrackStatus(s, null, null, Download: CustomTracks.Downloads[s.Pack]));
        CustomTrackSource[] Pending(CustomTrackSource s) => CustomTracks.PendingLayouts(s, offers).Select(p => p.Source).ToArray();
        Check(Pending(reverse).SequenceEqual(routes) && Pending(ljubljana).Length == 0 &&
              routes.All(s => offers[s.Id].Download!.Tag.StartsWith($"track-{s.Pack}-", StringComparison.Ordinal)),
              "one venue offers all three pinned downloads regardless of the selected layout");
        offers[winter.Id] = new(winter, null, null);
        Check(Pending(spillway).Length == 0, "an unavailable layout blocks only the all-layout action");
        offers[winter.Id] = new(winter, fixture, null);
        offers[spillway.Id] = new(spillway, null, new(fixture, 1, DateTime.Now));
        Check(Pending(spillway).SequenceEqual([reverse, winter]), "resume with the remaining download and local pack");
        offers[reverse.Id] = offers[reverse.Id] with { Installed = offers[spillway.Id].Installed, Update = true };
        Check(Pending(winter).SequenceEqual([reverse, winter]), "updates are included");
        offers[reverse.Id] = offers[reverse.Id] with { Update = false };
        offers[winter.Id] = offers[winter.Id] with { Installed = offers[spillway.Id].Installed };
        Check(Pending(reverse).Length == 0, "all layouts are current");
        // Misty Loch Reverse is route_1 of the Misty Loch pack: built from the normal layout's entry.
        Check(CustomTracks.PackSource("misty_loch")?.Layout == "normal" && CustomTracks.PackSource("nope") is null &&
              CustomTracks.Sharing(CustomTracks.Supported[2]).Single() == CustomTracks.Supported[1] && CustomTracks.Sharing(CustomTracks.Supported[0]).Length == 0, "shared pack entries");
        var source = CustomTracks.Supported[0];

        var root = Path.Combine(fixture, "custom-tracks-test"); Directory.CreateDirectory(root);
        string Pack(string name, string json, bool overlay = true)
        {
            var folder = Path.Combine(root, name); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "custom-track.json"), json);
            if (overlay) { Directory.CreateDirectory(Path.Combine(folder, "overlay")); File.WriteAllBytes(Path.Combine(folder, "overlay", "data.bin"), new byte[1000]); }
            return folder;
        }
        string Manifest(string id) => "{\"schema\":1,\"tracks\":[{\"id\":\"" + id + "\",\"label\":\"x\"}]}";
        var good = Pack("nordschleife", Manifest(source.Id));
        Pack("no-overlay", Manifest(source.Id), overlay: false);
        Pack("other", Manifest("circuits/g2vr_other/route_0"));
        Pack("broken", "{not json");
        Pack("schema2", "{\"schema\":2,\"tracks\":[{\"id\":\"" + source.Id + "\"}]}");
        Pack("oversized", Manifest(source.Id) + new string(' ', 70 * 1024));
        var installed = CustomTracks.Installed(root, source.Id);
        Check(installed.Length == 1 && installed[0].Folder == good && installed[0].Bytes > 1000, "only a complete pack for this id is installed");
        Check(CustomTracks.Installed(Path.Combine(fixture, "missing"), source.Id).Length == 0, "a missing folder has no packs");

        // Source discovery requires the layout's AI line and the track model.
        var game = Path.Combine(fixture, "ac");
        var track = Path.Combine(game, "content", "tracks", source.SourceTrack);
        Directory.CreateDirectory(Path.Combine(track, source.Layout, "ai"));
        Check(CustomTracks.FindSource(source, [game]) is null, "an incomplete source is not offered");
        File.WriteAllBytes(Path.Combine(track, source.Layout, "ai", "fast_lane.ai"), [1]);
        File.WriteAllBytes(Path.Combine(track, source.SourceTrack + ".kn5"), [1]);
        Check(CustomTracks.FindSource(source, [Path.Combine(fixture, "none"), game]) == track, "the installed source is found");

        // A chosen folder may be the game folder or the track folder itself; anything else is refused.
        Check(CustomTracks.FindSource(source, [], game) == track && CustomTracks.FindSource(source, [], track) == track, "a chosen game or track folder is accepted");
        Check(CustomTracks.FindSource(source, [], Path.Combine(game, "content")) is null, "a folder without the track is not");

        var notInstalled = CustomTracks.Describe(new(source, null, null));
        Check(notInstalled.Contains("not installed") && notInstalled.Contains("Assetto Corsa") && notInstalled.Contains("choose its folder"), "missing source names the requirement and the folder choice");
        Check(CustomTracks.Describe(new(source, track, installed[0])).Contains("installed (") , "an installed pack shows its size");

        // Converter output → progress: monotonic, bounded, staged.
        var stages = new[] { "Checked source 17/17: x", "Reading 10.kn5", "Reading 3.kn5", "Course 20,695 m", "Collision: 1", "Converting scenery, materials and textures...", "Writing track tiles...", "Visuals: 180 tiles", "Route probe built; x", "unrelated line" };
        var percent = 0; var seen = new List<int>();
        foreach (var line in stages) { percent = CustomTracks.Percent(line, percent); seen.Add(percent); }
        Check(seen.SequenceEqual(seen.Order()) && seen[0] == 10 && seen[^1] == 96 && seen.All(p => p is >= 0 and <= 100), "progress is staged and never moves backwards");
        Check(CustomTracks.Percent("Checked source 0/17: a", 0) == 0 && CustomTracks.Percent("Checked source x/y: a", 5) == 5, "malformed counts keep the previous value");

        // Manual tracks and GRID2VR's downloads are told apart, and a track pack is listed once it can be installed.
        using (var library = new CustomTrackLibrary(root))
        {
            Check(library.Listed().SequenceEqual(CustomTracks.Supported.Where(s => s.Kind == CustomTrackKind.Convert)) && !library.Listed().Any(CustomTrackLibrary.Supplied), "only manual tracks before anything else is known");
            library.Preview(new(ljubljana, null, null, Download: CustomTracks.Downloads["ljubljana_city"]));
            Check(library.Listed().Single(CustomTrackLibrary.Supplied) == ljubljana, "a published pack joins the downloads");
            library.Preview(new(ljubljana, null, null)); Check(!library.Listed().Contains(ljubljana), "a track pack with nothing to install from is not listed");
            // A venue is one entry with its layouts in course order; each is installed and launched by itself.
            foreach (var route in routes) library.Preview(new(route, null, null, Download: CustomTracks.Downloads[route.Pack]));
            Check(library.Listed().Count(s => s.Venue == "Spillway Nine") == 3 && library.Layouts(reverse).Select(s => s.LayoutName).SequenceEqual(["Forward", "Reverse", "Snow Loop"]) && library.Layouts(source).Single() == source, "three layouts in course order");
            Check(library.PendingLayouts(spillway).Length == 3 && CustomTrackText.Row(library, spillway) == ("3 layouts", "Not installed"), "a fresh install can request all layouts");
            foreach (var route in new[] { winter, reverse, spillway })
            {
                var folder = Pack(route.Pack, Manifest(route.Id));
                foreach (var preset in route.Conditions.Where(c => c.Lighting != "day"))
                {
                    var dir = Path.Combine([folder, "presets", preset.Lighting, "tracks", "locations", .. route.Id.Split('/')[..2]]);
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "lighting_day.xml"), "<lighting/>");
                }
                library.Preview(new(route, null, new(folder, 1000, DateTime.Now)));
                Check(library.Installed(route) && library.LaunchBlockReason(route) == "" && CustomTracks.Available(library.Status(route)!).SequenceEqual(route.Conditions), "a layout can be used even if its siblings have not been installed");
            }
            Check(library.PendingLayouts(spillway).Length == 0 && CustomTrackText.Row(library, reverse) == ("3 layouts", "Installed"), "no batch to install when all three layouts are current");
            library.Preview(new(winter, root, null));
            Check(library.LaunchBlockReason(winter).Contains(winter.Label) && CustomTrackText.Row(library, reverse) == ("3 layouts", "2 of 3 installed"), "another installed layout cannot bypass the install check");
            library.Preview(new(winter, root, null), working: true);
            Check(library.LaunchBlockReason(reverse).StartsWith("Wait for the custom track", StringComparison.Ordinal), "nothing can be launched during an installation");
        }
        // Launch: Practice/Race load the custom track only while CUSTOM tracks is on.
        var choices = new Choices(Track: "circuits/brands_hatch/route_2") { LaunchMode = "Practice", CustomTracks = true };
        Check(choices.SessionTrack == source.Id && (choices with { CustomTracks = false }).SessionTrack == "circuits/brands_hatch/route_2" &&
              (choices with { LaunchMode = "Normal" }).SessionTrack == "circuits/brands_hatch/route_2", "session track follows the toggle and mode");
        var command = client.LaunchCommand(choices, false);
        var trackArgument = command.ArgumentList.IndexOf("-Track");
        Check(trackArgument > 0 && command.ArgumentList[trackArgument + 1] == source.Id, "Launch passes the custom track");
        Check(SessionClient.ParseChoices(System.Text.Json.JsonSerializer.Serialize(choices)) is { CustomTracks: true } parsed && parsed.CustomTrack == source.Id &&
              !System.Text.Json.JsonSerializer.Serialize(choices).Contains("SessionTrack"), "the toggle and selection persist");
        var invalid = false; try { SessionClient.Validate(choices with { CustomTrack = "circuits/brands_hatch/route_2" }); } catch (ArgumentException) { invalid = true; }
        Check(invalid, "only g2vr_ locations are custom tracks");

        // Lighting presets: Misty Loch offers Daylight/Evening/Morning Fog as day/day_alt/night_alt,
        // only those its installed pack contains; the Nordschleife and unknown choices are Daylight.
        var misty = CustomTracks.PackSource("misty_loch")!;
        Check(misty.Conditions.Select(c => (c.Id, c.Lighting)).SequenceEqual(new[] { ("day", "day"), ("evening", "day_alt"), ("morning_fog", "night_alt") }) &&
              source.Conditions.Single() == CustomTracks.Daylight, "preset lists");
        var mistyPack = Pack("misty", Manifest(misty.Id));
        var mistyVenue = Path.Combine(mistyPack, "overlay", "tracks", "locations", "circuits", "g2vr_misty_loch"); Directory.CreateDirectory(mistyVenue);
        var mistyStatus = new CustomTrackStatus(misty, null, CustomTracks.Installed(root, misty.Id).Single());
        File.WriteAllText(Path.Combine(mistyPack, "custom-track.json"), "{\"schema\":1,\"tracks\":[{\"id\":\"" + misty.Id + "\",\"label\":\"x\"},{\"id\":\"circuits/g2vr_misty_loch/route_1\",\"label\":\"y\"}]}");
        Check(CustomTracks.Installed(root, "circuits/g2vr_misty_loch/route_1").Single().Folder == mistyPack && CustomTracks.Installed(root, misty.Id).Single().Folder == mistyPack, "one pack installs both Misty Loch routes");
        // Quality: the manifest's "quality"; standard unless it says "high".
        Check(!CustomTracks.Installed(root, misty.Id).Single().HighQuality, "a pack without quality is standard");
        File.WriteAllText(Path.Combine(mistyPack, "custom-track.json"), "{\"schema\":1,\"quality\":\"high\",\"tracks\":[{\"id\":\"" + misty.Id + "\",\"label\":\"x\"}]}");
        var highPack = CustomTracks.Installed(root, misty.Id).Single();
        Check(highPack.HighQuality && CustomTracks.Describe(new(misty, null, highPack)).Contains("high quality assets"), "a high quality pack is shown as such");
        File.WriteAllText(Path.Combine(mistyPack, "custom-track.json"), "{\"schema\":1,\"quality\":7,\"tracks\":[{\"id\":\"" + misty.Id + "\",\"label\":\"x\"}]}");
        Check(!CustomTracks.Installed(root, misty.Id).Single().HighQuality, "a malformed quality is standard");
        Check(CustomTracks.Available(mistyStatus).SequenceEqual([CustomTracks.Daylight]) && CustomTracks.Available(mistyStatus with { Installed = null }).SequenceEqual([CustomTracks.Daylight]), "a pack without presets offers Daylight only");
        File.WriteAllBytes(Path.Combine(mistyVenue, "lighting_night_alt.xml"), [1]);
        Check(CustomTracks.Available(mistyStatus).SequenceEqual([CustomTracks.Daylight]), "an old in-overlay preset (ignored by GRID 2) is not offered");
        var fogVenue = Path.Combine(mistyPack, "presets", "night_alt", "tracks", "locations", "circuits", "g2vr_misty_loch"); Directory.CreateDirectory(fogVenue);
        File.WriteAllBytes(Path.Combine(fogVenue, "lighting_day.xml"), [1]);
        Check(CustomTracks.Available(mistyStatus).Select(c => c.Id).SequenceEqual(["day", "morning_fog"]), "presets follow the installed preset overlays");
        string? LightingArgument(Choices value) { var list = client.LaunchCommand(value, false).ArgumentList; var at = list.IndexOf("-Lighting"); return at > 0 ? list[at + 1] : null; }
        var fog = choices with { CustomTrack = misty.Id, CustomConditions = "morning_fog" };
        Check(LightingArgument(fog) == "night_alt" && LightingArgument(fog with { CustomConditions = "evening" }) == "day_alt" && LightingArgument(fog with { CustomConditions = "day" }) is null &&
              LightingArgument(fog with { CustomConditions = "unknown" }) is null && LightingArgument(fog with { CustomTrack = source.Id }) is null &&
              LightingArgument(fog with { LaunchMode = "Normal" }) is null, "Launch passes the preset's lighting set for Practice/Race only");
        Check(SessionClient.ParseChoices(System.Text.Json.JsonSerializer.Serialize(fog)) is { CustomConditions: "morning_fog" }, "the preset persists");
        var badCondition = false; try { SessionClient.Validate(fog with { CustomConditions = "../x" }); } catch (ArgumentException) { badCondition = true; }
        Check(badCondition, "custom conditions are validated");
        Directory.Delete(root, true); Directory.Delete(game, true);
    }
}
