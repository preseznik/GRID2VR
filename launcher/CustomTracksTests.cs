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

        // The Launcher tab carries the DiRT2VR-style panel: toggle, track list, build actions.
        using var form = new MainForm(client, new ProfileStore(client.Root, () => { }, () => null));
        var launcherTab = ((TabControl)form.Controls.Find("LauncherTabs", true).Single()).TabPages.Cast<TabPage>().Single(p => p.Text == "Launcher");
        Check(form.SectionHeaders.All(h => h.Title != "Custom tracks"), "no separate Settings section");
        var toggle = (CheckBox)launcherTab.Controls.Find("CustomTracks", true).Single();
        Check(!toggle.Checked && launcherTab.Controls.Find("CustomTrackList", true).Length == 0, "off by default; the track browser is hidden");
        var eventRow = form.Controls.Find("PracticeEventRow", true).Single(); var trackRow = form.Controls.Find("PracticeTrackRow", true).Single();
        toggle.Checked = true;
        Check(new[] { "CustomTrackList", "BuildCustomTrack", "ChooseCustomTrackSource", "ManageCustomTrack", "StopCustomTrack", "CustomTrackStatus", "CustomTrackProgress", "CustomTrackHighQuality" }
              .All(name => launcherTab.Controls.Find(name, true).Length == 1), "the CUSTOM tracks browser and actions are on the Launcher tab");
        var list = (ListBox)launcherTab.Controls.Find("CustomTrackList", true).Single();
        var downloads = (ListBox)launcherTab.Controls.Find("CustomTrackDownloads", true).Single();
        var listed = CustomTracks.Supported.Where(s => CustomTracks.Listed(s, CustomTracks.Status(client.Root, s))).ToArray();
        Check(list.Items.Cast<CustomTrackSource>().SequenceEqual(CustomTracks.Supported.Where(s => s.Kind == CustomTrackKind.Convert))
              && downloads.Items.Cast<CustomTrackSource>().SequenceEqual(listed.Where(s => s.Kind == CustomTrackKind.Pack).DistinctBy(s => s.BrowserKey)),
              "manual tracks and GRID2VR downloads have separate lists");
        Check(list.Parent!.Parent is CustomTrackPanel && !VerticalStack.IsShown(eventRow) && !VerticalStack.IsShown(trackRow), "on: the browser replaces the Event and Track rows");
        // A track pack track joins the list once its pack can be installed (here: its release is published), and leaves it again.
        if (!listed.Contains(ljubljana))
        {
            var panel = (CustomTrackPanel)list.Parent!.Parent!;
            panel.ApplyPreview(new(ljubljana, null, null, Download: CustomTracks.Downloads["ljubljana_city"]), true, null, null);
            Check(downloads.Items.Contains(ljubljana) && Equals(downloads.SelectedItem, ljubljana) && list.SelectedIndex == -1, "a published pack joins the downloads group");
            panel.ApplyPreview(new(ljubljana, null, null), true, null, null);
            Check(!downloads.Items.Contains(ljubljana) && list.SelectedItem is CustomTrackSource, "a track pack with nothing to install from is not listed");
        }
        // A layout is still a first-class launch/management target when the browser groups its venue.
        {
            var panel = (CustomTrackPanel)list.Parent!.Parent!;
            var picker = (ComboBox)panel.Controls.Find("CustomTrackLayout", true).Single();
            var all = (Button)panel.Controls.Find("InstallAllLayouts", true).Single();
            foreach (var route in routes)
                panel.ApplyPreview(new(route, null, null, Download: CustomTracks.Downloads[route.Pack]), true, null, null);
            // This fixture never launches the main form's startup checks.
            panel.SetIdle(true);
            Check(all.Text == "Install all layouts…" && all.Enabled && picker.Items.Count == 3, "a fresh install can request all layouts");
            panel.SetIdle(false);
            Check(!all.Enabled, "cannot start a batch during a session");
            panel.SetIdle(true);
            foreach (var route in new[] { winter, reverse, spillway })
            {
                var folder = Pack(route.Pack, Manifest(route.Id));
                foreach (var preset in route.Conditions.Where(c => c.Lighting != "day"))
                {
                    var dir = Path.Combine([folder, "presets", preset.Lighting, "tracks", "locations", .. route.Id.Split('/')[..2]]);
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "lighting_day.xml"), "<lighting/>");
                }
                panel.ApplyPreview(new(route, null, new(folder, 1000, DateTime.Now)), true, null, null);
                Check(panel.Selected == route && panel.SelectedInstalled && panel.SelectedCondition == route.Conditions[0].Id,
                    "a layout can be selected even if its siblings have not been installed");
            }
            panel.SetIdle(true);
            Check(!all.Enabled, "no batch to install when all three layouts are current");
            Check(downloads.Items.Cast<CustomTrackSource>().Count(s => s.Venue == "Spillway Nine") == 1 &&
                  picker.Items.Cast<CustomTrackSource>().Select(s => picker.GetItemText(s)).SequenceEqual(["Forward", "Reverse", "Snow Loop"]),
                  "one Spillway Nine entry offers three layouts in course order");
            panel.Load(true, reverse.Id, "market_night");
            Check(panel.Selected == reverse && panel.SelectedCondition == "market_night", "restore a saved reverse preset");
            var header = panel.DownloadHeader;
            Check(header.Top > list.Bottom && downloads.Top >= header.Bottom, "divider and downloads follow the manual list");
            Check(header.Title == "In-app Download", "download section title");
            form.ApplyCollapsedSections("GRID2VR on GitHub");
            Check(header.Collapsed, "the previous section name keeps downloads hidden");
            Check(form.CollapsedSections == header.Title && downloads.SelectedIndex == -1 && panel.Selected.Kind == CustomTrackKind.Convert,
                "collapsing downloads remembers the section and leaves a visible manual selection");
            panel.Load(true, reverse.Id, "market_night");
            Check(header.Collapsed && downloads.SelectedIndex == -1, "a saved route cannot silently select a hidden track");
            form.ApplyCollapsedSections(null);
            Check(panel.Selected == reverse && panel.SelectedCondition == "market_night", "expanding restores the layout and preset");
            form.ApplyCollapsedSections(header.Title);
            list.SelectedIndex = 1;
            header.Collapsed = false;
            Check(Equals(panel.Selected, list.SelectedItem) && list.SelectedIndex == 1 && downloads.SelectedIndex == -1,
                "selecting a manual track cancels the hidden selection");
            panel.Load(true, reverse.Id, "market_night");
            picker.SelectedIndex = 2;
            Check(panel.Selected == winter && panel.SelectedCondition == "snow_mist" && panel.LaunchBlockReason() == "",
                  "switching layouts changes the session and the available conditions");
            picker.SelectedIndex = 1;
            Check(panel.Selected == reverse && panel.SelectedCondition == "golden_sunset", "reverse defaults to sunset");
            panel.ApplyPreview(new(winter, root, null), true, null, null);
            Check(!panel.SelectedInstalled && panel.LaunchBlockReason().Contains(winter.Label), "another installed layout cannot bypass the install check");
            list.SelectedItem = source;
            Check(panel.Selected == source && !VerticalStack.IsShown(picker.Parent!), "standalone tracks have no layout picker");
        }
        toggle.Checked = false;
        Check(VerticalStack.IsShown(eventRow) && VerticalStack.IsShown(trackRow) && list.Parent!.Parent is null, "off: the original selection returns");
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

    // GRID2VR.exe --preview-custom-tracks (development): run after the launcher's
    // own startup configuration so the window looks exactly as users see it.
    internal static int Preview()
    {
        var repository = SessionClient.FindRoot(AppContext.BaseDirectory);
        var fixture = Path.Combine(repository, "build", "launcher-preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        CustomTracks.SetPublished([]); // Previews show given statuses; GitHub is never asked.
        try { SavePreviews(repository, new SessionClient(fixture)); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(fixture, true); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr hdc, uint flags);

    // Screenshots of the real launcher window with this PC's custom-track status and
    // installed content, idle and during a build. The window opens beyond every monitor,
    // never takes focus and runs none of its startup actions; it is captured by its own
    // handle (never the desktop) and closed. No input is sent.
    static void SavePreviews(string repository, SessionClient fixture)
    {
        var source = CustomTracks.Supported[0];
        var status = CustomTracks.Status(repository, source);
        var catalog = Task.Run(() => new SessionClient(repository).Catalog()).GetAwaiter().GetResult();
        var notInstalled = status with { Installed = null };
        var states = new (string Name, CustomTrackStatus Status, bool Enabled, int? Percent, string? Line)[]
        {
            ("off", status, false, null, null),
            ("installed", status, true, null, null),
            ("not-installed", notInstalled, true, null, null),
            ("building", notInstalled, true, 55, "Collision: 880,256 triangles read back, 0 unmatched at 2 cm."),
            ("simple-installed", status, true, null, null),
            // A track with lighting presets (Conditions picker), as installed on this PC.
            ("misty", CustomTracks.Status(repository, CustomTracks.PackSource("misty_loch")!), true, null, null),
        };
        // A track pack track (Ljubljana City): installed, an update, downloadable from the release
        // (as once its pack is public), a release with a newer pack, installing.
        var ljubljana = CustomTracks.Status(repository, CustomTracks.PackSource("ljubljana_city")!);
        var released = CustomTracks.Downloads["ljubljana_city"];
        states = [.. states,
            ("ljubljana", ljubljana, true, null, null),
            ("ljubljana-update", ljubljana with { Update = true }, true, null, null),
            ("ljubljana-download", ljubljana with { Installed = null, SourceFolder = null, Download = released }, true, null, null),
            ("ljubljana-download-update", ljubljana with { SourceFolder = null, Update = true, Download = released }, true, null, null),
            ("ljubljana-installing", ljubljana with { Installed = null }, true, 62, "Installed 30/91: overlay/tracks/locations/circuits/g2vr_ljubljana_city/route_0/track.jpk")];
        var spillway = CustomTracks.Supported.Where(s => s.Venue == "Spillway Nine").Select(s => CustomTracks.Status(repository, s)).ToArray();
        var fresh = spillway.Select(s => new CustomTrackStatus(s.Source, null, null, Download: CustomTracks.Downloads[s.Source.Pack])).ToArray();
        states = [.. states, ("spillway-download", fresh[0], true, null, null),
            ("downloads-expanded", fresh[0], true, null, null), ("downloads-hidden", status, true, null, null)];
        if (spillway.All(s => s.Installed != null)) states = [.. states, ("spillway", spillway[0], true, null, null)];
        foreach (var state in states)
        {
            var grouped = state.Name.StartsWith("downloads-", StringComparison.Ordinal);
            using var form = new MainForm(fixture, new ProfileStore(fixture.Root, () => { }, () => null))
            {
                PreviewMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new Point(SystemInformation.VirtualScreen.Right + 400, SystemInformation.VirtualScreen.Top),
                ClientSize = grouped ? new Size(1420, 1110) : new Size(1000, 1000),
            };
            LauncherAppearance.Modern = true; LauncherAppearance.Apply(form);
            form.Show();
            if (grouped)
                foreach (var manual in CustomTracks.Supported.Where(s => s.Kind == CustomTrackKind.Convert))
                    form.ShowCustomTrackPreview(CustomTracks.Status(repository, manual), catalog.Cars, catalog.Tracks, "circuits/brands_hatch/route_2", true);
            if (grouped || state.Name is "spillway" or "spillway-download")
            {
                form.ShowCustomTrackPreview(ljubljana with { Download = released }, catalog.Cars, catalog.Tracks, "circuits/brands_hatch/route_2", true);
                foreach (var route in (state.Name == "spillway" ? spillway : fresh).Skip(1))
                    form.ShowCustomTrackPreview(route, catalog.Cars, catalog.Tracks, "circuits/brands_hatch/route_2", true);
            }
            form.ShowCustomTrackPreview(state.Status, catalog.Cars, catalog.Tracks, "circuits/brands_hatch/route_2", state.Enabled, state.Percent, state.Line);
            if (state.Name == "downloads-hidden") form.ApplyCollapsedSections("In-app Download");
            if (catalog.Cars.FirstOrDefault(c => c.Id == "z28") is { } camaro) ((ComboBox)form.Controls.Find("PracticeCar", true).Single()).SelectedItem = camaro;
            if (state.Name.StartsWith("simple", StringComparison.Ordinal)) form.SelectSimplePreview(); else form.SelectPreviewTab("Launcher");
            for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(20); }
            // Scroll narrow previews to include the selected track's installation actions.
            if ((state.Name.StartsWith("spillway", StringComparison.Ordinal) || state.Name.StartsWith("ljubljana", StringComparison.Ordinal)) && form.Controls.Find("CustomTrackActions", true).SingleOrDefault() is { } actions)
            {
                for (var parent = actions.Parent; parent is not null; parent = parent.Parent)
                    if (parent is ScrollableControl { AutoScroll: true } scroll) { scroll.ScrollControlIntoView(actions); break; }
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(20); }
            }
            using var image = new Bitmap(form.Width, form.Height);
            using (var g = Graphics.FromImage(image)) { var hdc = g.GetHdc(); try { if (!PrintWindow(form.Handle, hdc, 2)) throw new Exception("Custom tracks: preview capture failed"); } finally { g.ReleaseHdc(hdc); } }
            image.Save(Path.Combine(repository, "build", $"launcher-custom-tracks-{state.Name}.png"));
            form.Close();
        }
    }
}
