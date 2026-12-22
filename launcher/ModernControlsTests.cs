using System.Reflection;
using System.Runtime.CompilerServices;
using GRID2VR.Wpf;
using static GRID2VR.ModernLauncherTests;
using static GRID2VR.ModernSettingsTests;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;

namespace GRID2VR;

// Driving bindings and the recenter shortcut: what is bound here and in Classic ends up the same in the
// file, every key can be captured, and nothing is saved behind the player's or the running game's back.
internal static class ModernControlsTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new Exception("Modern controls regression failed: " + expression); }

    private static readonly DrivingInput.Device wheel = new(0, "{01234567-0000-0000-0000-504944564944}", "G29 Racing Wheel", "{C24F046D-0000-0000-0000-504944564944}"),
        shifter = new(1, "{01234568-0000-0000-0000-504944564944}", "USB shifter", "{00200EB7-0000-0000-0000-504944564944}"), pad = new(2, "xinput:0", "Xbox controller 1", "xinput_pad");
    internal static DrivingBinding RecenterButton => On(wheel, "Recenter", "di_button_11");
    private static DrivingBinding On(DrivingInput.Device device, string action, string input, string calibration = "uniDirPos") => new() { Action = action, Device = device.Name, DeviceId = device.Id, DeviceType = device.Product, Input = input, Calibration = calibration };
    private static DrivingBinding Key(string action, int key) => new() { Action = action, Device = "Keyboard", DeviceId = "keyboard", DeviceType = "keyboard", Input = DrivingControls.KeyInput(key)! };
    // A wheel with pedals, a separate shifter and some keys.
    internal static DrivingControls Example()
    {
        var driving = new DrivingControls { Enabled = true, Transmission = "hpattern_clutch" }; driving.ApplyXboxPreset();
        foreach (var binding in new[] { On(wheel, "Steer Left", "di_x_axis", "biDirLower"), On(wheel, "Steer Right", "di_x_axis", "biDirUpper"), On(wheel, "Accelerate", "di_y_axis", "uniDirNeg") with { DeadZone = .03m, Saturation = .9m },
            On(wheel, "Clutch", "di_slider_0"), On(shifter, "Gear 1", "di_button_0"), Key("Pause", 0x1B), Key("Handbrake", 0xA1), Key("Look Back", 0x22), Key("Steer Left", 0x25), Key("Steer Right", 0x27) }) driving.Assign(binding);
        return driving;
    }

    // Devices whose inputs the test moves.
    private sealed class Inputs(params DrivingInput.Device[] devices) : IDrivingInput
    {
        public Dictionary<string, DrivingInput.Sample> Samples { get; } = devices.ToDictionary(d => d.Id, d => { var rest = DrivingInput.Sample.Empty(); rest.Connected = 1; rest.Axes = d.Xbox ? 0x3Fu : 0x47u; if (!d.Xbox) rest.Values[1] = 1; return rest; });
        public List<(string Device, uint Time)> Played { get; } = [];
        public int Closed { get; private set; }
        public List<DrivingInput.Device> Devices { get; } = [.. devices];
        public DrivingInput.Sample Read(DrivingInput.Device device) => Samples[device.Id].Copy();
        public bool FeedbackAvailable => true;
        public string TestFeedback(DrivingInput.Device device, uint milliseconds, out bool playing) { Played.Add((device.Name, milliseconds)); playing = milliseconds > 0; return playing ? "Playing on " + device.Name + "." : ""; }
        public void Dispose() => Closed++;
    }
    private static readonly Func<int, bool> none = _ => false;
    private static long time = 1_000_000;
    // Rest, one gesture and rest again, at the pace of the window's timer.
    private static void Gesture(Action<long> poll, Inputs inputs, DrivingInput.Device device, Action<DrivingInput.Sample> press, int hold = 240)
    {
        void For(int span) { for (var end = time + span; time < end; time += 40) poll(time); }
        For(800); var rest = inputs.Samples[device.Id]; var pressed = rest.Copy(); press(pressed); inputs.Samples[device.Id] = pressed; For(hold); inputs.Samples[device.Id] = rest; For(200);
    }

    private static BindingView Listening(string? action, bool keyboard, IDrivingInput inputs, bool recenter = false, bool all = true)
        => Opened(new BindingView(action, keyboard, _ => inputs, recenter, all));
    // On screen and in front, but only the test moves time.
    private static BindingView Opened(BindingView view) { view.Opened(); Stop(view); view.Resumed(); return view; }
    private static void Stop(DialogView view) => ((W.Threading.DispatcherTimer)view.GetType().GetField("timer", Flags)!.GetValue(view)!).Stop();
    private static BindingRun Run(object form) => (BindingRun)form.GetType().GetField("run", Flags)!.GetValue(form)!;

    internal static void Run(string root, Shell shell, SessionClient client)
    {
        var present = shell.Present; shell.GameRuns = () => false; shell.SetAdvanced(true); shell.SetStatus(Json(Statuses[0].Status));
        try
        {
            SameFile(shell, client);
            Keys();
            Devices();
            Calibrating(root);
            Live(root);
            Saving(shell, client);
            Shortcut(shell);
            Views(root);
        }
        finally { shell.Present = present; }
    }

    // The same choices in both windows give the same file, byte for byte.
    private static void SameFile(Shell shell, SessionClient client)
    {
        var path = Path.Combine(client.Root, "classic"); Directory.CreateDirectory(path); var mine = Path.Combine(client.Root, "mine.json"); var theirs = Path.Combine(client.Root, "theirs.json");
        Go(shell, "Controls", "ControlsDriving"); Lay(shell, 1200, 900); var page = (ControlsPage)Part<C.ContentControl>(shell, "Page").Content; var actions = Part<C.ListBox>(shell, "DrivingActions");
        using var classic = new DrivingControlsForm(path); var rows = (ListView)classic.GetType().GetField("rows", Flags)!.GetValue(classic)!;
        DrivingControls Settings() => (DrivingControls)classic.GetType().GetField("settings", Flags)!.GetValue(classic)!;
        T Old<T>(string name) where T : Control => (T)classic.Controls.Find(name, true).Single();
        void Call(string name, params object[] args) => classic.GetType().GetMethod(name, Flags)!.Invoke(classic, args);
        void Press(string name) => typeof(Button).GetMethod("OnClick", Flags)!.Invoke(Old<Button>(name), [EventArgs.Empty]);
        void Same(string step)
        {
            Call("ReadOptions"); shell.Draft.Driving.SaveFile(mine); Settings().SaveFile(theirs);
            if (!File.ReadAllBytes(mine).SequenceEqual(File.ReadAllBytes(theirs))) throw new Exception($"Modern controls: {step} is saved differently.\n{File.ReadAllText(mine)}\n{File.ReadAllText(theirs)}");
        }
        void Choose(string action) => actions.SelectedItem = actions.Items.Cast<ActionRow>().Single(r => r.Action == action);
        // Classic answers a missing selection with a message box, so the selection is checked before its button is used.
        _ = rows.Handle;
        void Row(string action, DrivingBinding binding)
        {
            foreach (ListViewItem row in rows.Items) row.Selected = row.Text == action && binding.Equals(row.Tag);
            Check(classic.GetType().GetMethod("SelectedBinding", Flags)!.Invoke(classic, []) is DrivingBinding found && found == binding);
        }
        C.Button Of(string text, DrivingBinding binding) { Lay(shell, 1200, 900); return All(shell).OfType<C.Button>().Single(b => b.Content is string label && label == text && b.Tag is BindingRow row && row.Binding == binding); }
        Same("a new file"); Check(actions.Items.Cast<ActionRow>().Select(r => r.Action).SequenceEqual(DrivingControls.WizardBatches.SelectMany(b => b.Actions)) && actions.Items.Count == DrivingControls.Actions.Length);

        // The wizard: the essentials with a wheel, no shifter, some replay controls, and then Cancel.
        var gestures = new (string Action, DrivingInput.Device Device, Action<DrivingInput.Sample> Press)[]
        {
            ("Steer Left", wheel, s => s.Values[0] = -.9f), ("Steer Right", wheel, s => s.Values[0] = .9f), ("Accelerate", wheel, s => s.Values[1] = -1), ("Brake", wheel, s => s.Values[2] = 1),
            ("Handbrake", pad, s => s.Buttons[Array.IndexOf(DrivingControls.XboxButtons, "xinput_button_a")] = 1), ("Gear Up", wheel, s => s.Buttons[4] = 1), ("Gear Down", wheel, s => s.Buttons[5] = 1), ("Change View", wheel, s => s.Pov[0] = 0),
        };
        void Wizard(Action<long> poll, BindingRun run, Inputs inputs, Action skip, Action skipBatch, Action accept, Action cancel)
        {
            while (!run.Wizard.Asking)
            {
                var action = run.Wizard.Action!; var gesture = gestures.FirstOrDefault(g => g.Action == action);
                if (gesture.Press is null) skip(); else Gesture(poll, inputs, gesture.Device, gesture.Press);
                Check(run.Wizard.Asking || run.Wizard.Action != action);
            }
            skipBatch(); accept(); Gesture(poll, inputs, pad, s => s.Buttons[0] = 1); Check(run.Wizard.Step == 1); cancel();
        }
        var fake = new Inputs(wheel, shifter, pad); page.OpenInput = _ => fake;
        shell.Present = view =>
        {
            var binding = Opened((BindingView)view); void press(string name) => Click(Part<C.Button>(binding, name));
            Wizard(now => binding.Poll(now, none), Run(binding), fake, () => press("WizardSkip"), () => press("WizardSkipBatch"), () => press("WizardBindBatch"), () => press("BindingCancel")); binding.Closed(); Check(fake.Closed == 1);
        };
        Click(Part<C.Button>(shell, "DrivingWizard"));
        using (var form = new DrivingBindingForm(null, false))
        {
            var inputs = new Inputs(wheel, shifter, pad); var run = Run(form);
            Wizard(now => run.Poll(inputs, now, none), run, inputs, () => run.Next(null), run.Skip, run.Accept, run.End); Check(form.DialogResult == DialogResult.OK); Call("Take", form); Call("RefreshRows");
        }
        Same("the wizard"); Check(shell.Draft.Driving is { Enabled: true, Bindings.Count: 8 } && Part<Option>(shell, "DrivingEnabled").IsChecked == true && shell.Draft.Unsaved && shell.Now.CanSave);
        Check(((ActionRow)actions.Items[0]).Inputs == "X axis (−)" && actions.Items.Cast<ActionRow>().Single(r => r.Action == "Handbrake").Inputs == "A button");

        // One key and one button for an action that has others.
        foreach (var (action, key) in new[] { ("Handbrake", 0x20), ("Pause", 0x1B), ("Look Back", 0xA1), ("Look Back", 0xA3) })
        {
            Choose(action); shell.Present = view => { var binding = Opened((BindingView)view); Raise(binding, key); Release(binding); Check(binding.Kept); };
            Click(Part<C.Button>(shell, "DrivingBindKeyboard"));
            using var form = new DrivingBindingForm(action, true); Send(form, key); Run(form).Poll(null, time, none); Run(form).Poll(null, time + 200, none); Call("Take", form); Call("RefreshRows"); Same("key for " + action);
        }
        Check(shell.Draft.Driving.For("Look Back").Single().Input == "vk_code_0xA3");
        // Cancelling changes nothing, not even which devices are listened to.
        var before = shell.Draft.Driving.Copy(); shell.Present = view => Click(Part<C.Button>(view, "BindingCancel")); Click(Part<C.Button>(shell, "DrivingBindDevice")); Check(shell.Draft.Driving.Same(before));

        // Calibration, removing and resetting.
        var pedal = shell.Draft.Driving.For("Accelerate").Single(); Choose("Accelerate"); var calibrated = pedal;
        shell.Present = view => { var c = (CalibrationView)view; Part<C.Slider>(c, "DeadzoneSlider").Value = 7.4; Part<Input>(c, "SaturationPercent").Text = "82.5"; Click(Part<C.Button>(c, "CalibrationApply")); calibrated = c.Binding; };
        Click(Of("Calibrate…", pedal));
        using (var form = new DrivingCalibrationForm(pedal))
        {
            ((NumericUpDown)form.Controls.Find("DeadzonePercent", true).Single()).Value = 7; ((NumericUpDown)form.Controls.Find("SaturationPercent", true).Single()).Value = 82.5m; Check(form.Binding == calibrated);
            Settings().Assign(form.Binding); Call("RefreshRows");
        }
        Same("calibration"); Check(shell.Draft.Driving.For("Accelerate").Single() is { DeadZone: .07m, Saturation: .825m });
        Row("Handbrake", shell.Draft.Driving.For("Handbrake")[0]); Press("DrivingRemoveBinding"); Choose("Handbrake"); Click(Of("Remove", shell.Draft.Driving.For("Handbrake")[0])); Same("removing a key"); Check(shell.Draft.Driving.For("Handbrake").Length == 1);
        Row("Pause", shell.Draft.Driving.For("Pause")[0]); Press("DrivingResetAction"); Choose("Pause"); Click(Part<C.Button>(shell, "DrivingResetAction")); Same("resetting an action"); Check(!Part<C.Button>(shell, "DrivingResetAction").IsEnabled);
        Press("DrivingXboxPreset"); Click(Part<C.Button>(shell, "DrivingXboxPreset")); Same("the Xbox preset");

        // Options.
        foreach (var (item, i) in ((IEnumerable<ContentItem>)Part<C.ComboBox>(shell, "DrivingTransmission").ItemsSource).Select((item, i) => (item, i)).ToArray())
        {
            Part<C.ComboBox>(shell, "DrivingTransmission").SelectedItem = item; Old<ComboBox>("DrivingTransmission").SelectedIndex = i; Same(item.ToString()); Check(Old<ComboBox>("DrivingTransmission").Text == item.ToString() && Part<SliderField>(shell, "ClutchShiftThreshold").IsEnabled == (item.Id == "hpattern_clutch"));
        }
        var launch = Part<C.ComboBox>(shell, "DrivingDirectLaunchDevice"); var old = Old<ComboBox>("DrivingDirectLaunchDevice"); Check(launch.Items.Cast<ContentItem>().SequenceEqual(old.Items.Cast<ContentItem>()) && launch.Items.Count == 4);
        for (var i = launch.Items.Count - 1; i >= 0; i--) { launch.SelectedItem = launch.Items[i]; old.SelectedIndex = i; Same("driving device " + i); }
        foreach (var value in new[] { -10, 10, 3 }) { Part<SliderField>(shell, "SteeringLinearity").Slider.Value = value; ((TrackBar)classic.GetType().GetField("steeringLinearity", Flags)!.GetValue(classic)!).Value = value; Same("linearity"); }
        foreach (var value in new[] { 10, 100, 65 }) { Part<SliderField>(shell, "ClutchShiftThreshold").Slider.Value = value; ((TrackBar)classic.GetType().GetField("clutchShiftThreshold", Flags)!.GetValue(classic)!).Value = value; Same("clutch threshold"); }
        foreach (var (name, field) in new[] { ("DrivingWarnMissing", "warnMissing"), ("DrivingEnabled", "enabled") }) foreach (var _ in new[] { 1, 2, 3 })
        {
            var box = Part<Option>(shell, name); Toggle(box); ((CheckBox)classic.GetType().GetField(field, Flags)!.GetValue(classic)!).Checked = box.IsChecked == true; Same(name);
        }

        // A profile keeps this PC's choice about the warning, and says when a file cannot be used.
        var profile = Path.Combine(client.Root, "Race wheel.json"); Example().SaveFile(profile); var files = new List<bool>(); page.ChooseFile = saving => { files.Add(saving); return profile; };
        Click(Part<C.Button>(shell, "DrivingLoadProfile")); Call("Use", profile); Same("a profile"); Check(shell.Draft.Driving.Same(new DrivingControls { WarnMissingDevices = false }) == false && !shell.Draft.Driving.WarnMissingDevices && shell.NoticeText.StartsWith("Profile Race wheel loaded.", StringComparison.Ordinal));
        shell.EditDriving(d => d.SteeringLinearity = -4); Click(Part<C.Button>(shell, "DrivingSaveProfile")); Check(DrivingControls.LoadFile(profile).Same(shell.Draft.Driving) && files.SequenceEqual([false, true]) && shell.NoticeText == "Profile Race wheel saved.");
        before = shell.Draft.Driving.Copy(); File.WriteAllText(profile, "{"); Click(Part<C.Button>(shell, "DrivingLoadProfile")); Check(shell.Draft.Driving.Same(before) && shell.NoticeText.Length > 0 && !shell.NoticeText.Contains("loaded", StringComparison.Ordinal));
        page.ChooseFile = _ => null; Click(Part<C.Button>(shell, "DrivingLoadProfile")); Check(shell.Draft.Driving.Same(before));
    }

    // --- Keys ---------------------------------------------------------------------------

    private static readonly (int Key, int Reported, int Scan, bool Extended)[] sided = [(0xA0, 0x10, 0x2A, false), (0xA1, 0x10, 0x36, false), (0xA2, 0x11, 0x1D, false), (0xA3, 0x11, 0x1D, true), (0xA4, 0x12, 0x38, false), (0xA5, 0x12, 0x38, true)];
    // As WPF reports a key to the box that has the keyboard.
    private static bool Raise(W.UIElement at, int key, bool repeat = false)
    {
        using var source = new W.Interop.HwndSource(new W.Interop.HwndSourceParameters("GRID2VR key test") { WindowStyle = 0 }); // Never shown.
        var args = new I.KeyEventArgs(I.Keyboard.PrimaryDevice, source, 0, I.KeyInterop.KeyFromVirtualKey(key)) { RoutedEvent = I.Keyboard.PreviewKeyDownEvent };
        if (key is 0xA4 or 0xA5 or 0x79) typeof(I.KeyEventArgs).GetMethod("MarkSystem", Flags)!.Invoke(args, []); // Alt and F10 are system keys.
        if (repeat) typeof(I.KeyEventArgs).GetMethod("SetRepeat", Flags)!.Invoke(args, [true]);
        at.RaiseEvent(args); return args.Handled;
    }
    private static bool Raise(BindingView view, int key, bool repeat = false) => Raise(Part<C.Border>(view, "BindingCapture"), key, repeat);
    private static void Release(BindingView view) { view.Poll(time, none); view.Poll(time + 200, none); }
    // As Windows reports a key to Classic: Shift, Ctrl and Alt without their side.
    private static bool Send(DrivingBindingForm form, int key)
    {
        var (reported, scan, extended) = sided.Where(s => s.Key == key).Select(s => (s.Reported, s.Scan, s.Extended)).FirstOrDefault((key, 0, false));
        var message = Message.Create(0, 0x100, reported, (nint)(1 | scan << 16 | (extended ? 1 << 24 : 0)));
        return (bool)typeof(DrivingBindingForm).GetMethod("ProcessCmdKey", Flags)!.Invoke(form, [message, (Keys)reported])!;
    }

    private static void Keys()
    {
        var nothing = new Inputs();
        // Every key Classic can bind has the same number here.
        var lost = Enumerable.Range(0, 256).Where(k => DrivingControls.KeyInput(k) is not null && I.KeyInterop.KeyFromVirtualKey(k) != I.Key.None && I.KeyInterop.VirtualKeyFromKey(I.KeyInterop.KeyFromVirtualKey(k)) is var back && back != k && !(k is 0x10 or 0x11 or 0x12)).ToArray();
        if (lost.Length > 0) throw new Exception("Modern controls: WPF renumbers keys " + string.Join(", ", lost.Select(k => k.ToString("X2"))));
        foreach (var key in new[] { 0x1B, 0x0D, 0x20, 0x08, 0x70, 0x79, 0x22, 0x25, 0x60, 0x6B, 0x41, 0x31, 0xBC, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 })
        {
            var view = Listening("Horn", true, nothing); Check(Raise(view, key) && !view.Kept); view.Poll(time, k => k == key); view.Poll(time + 900, k => k == key); Check(!view.Kept); // Still held.
            Check(Part<C.TextBlock>(view, "BindingStatus").Text == KeyCodes.Name(key) + " — release to continue."); Release(view);
            using var form = new DrivingBindingForm("Horn", true); Check(Send(form, key)); Run(form).Poll(null, time, none); Run(form).Poll(null, time + 200, none);
            if (!view.Kept || view.Bindings.Single() != Key("Horn", key) || form.Bindings.Single() != view.Bindings.Single()) throw new Exception($"Modern controls: key {key:X2} is bound as {view.Bindings.FirstOrDefault()?.Input}, in Classic as {form.Bindings.FirstOrDefault()?.Input}.");
        }
        // AltGr arrives as Left Ctrl and Right Alt together, and is bound as the one key it is.
        var both = Listening("Horn", true, nothing); Check(Raise(both, 0xA2) && Raise(both, 0xA5)); Release(both); using var classic = new DrivingBindingForm("Horn", true); Check(Send(classic, 0xA2) && Send(classic, 0xA5)); Run(classic).Poll(null, time, none); Run(classic).Poll(null, time + 200, none);
        Check(both.Bindings.Single() == Key("Horn", 0xA5) && classic.Bindings.Single() == both.Bindings.Single());
        // The first key counts, a held one does not repeat into the next step, and Tab reaches the buttons.
        var steps = Listening(null, true, nothing); Check(Raise(steps, 0x41) && Raise(steps, 0x42)); Release(steps); Check(Run(steps).Wizard.Step == 1 && Raise(steps, 0x41, repeat: true)); Release(steps); Check(Run(steps).Wizard.Step == 1);
        Check(!Raise(steps, 0x09) && !Raise(steps, 0x09, repeat: true) && Raise(steps, 0x5B) && Part<C.TextBlock>(steps, "BindingStatus").Text == "That key is not supported. Try another.");
        // A key pressed for another window is forgotten. Escape is a key here, so no button takes it.
        Raise(steps, 0x43); steps.Paused(); Release(steps); steps.Resumed(); Release(steps); Check(Run(steps).Wizard.Step == 1 && !All(Laid(steps)).OfType<C.Button>().Any(b => b.IsCancel));
        foreach (var (key, name) in new[] { (0xA0, "Left Shift"), (0xA3, "Right Ctrl"), (0xA5, "Right Alt"), (0x22, "Page Down"), (0x1B, "Escape"), (0x26, "Up arrow"), (0x31, "1"), (0x67, "Num 7"), (0x41, "A"), (0x74, "F5"), (0x14, "Caps Lock") })
            if (KeyCodes.Name(key) != name) throw new Exception($"Modern controls: key {key:X2} is called {KeyCodes.Name(key)}.");
        Check(Enumerable.Range(8, 247).Where(k => DrivingControls.KeyInput(k) is not null).All(k => KeyCodes.Name(k).Length > 0));
    }
    private static T Laid<T>(T view) where T : DialogView { Lay(view, view.MaxWidth, 900); return view; }

    // --- Devices ------------------------------------------------------------------------

    private static void Devices()
    {
        string Status(BindingView view) => Part<C.TextBlock>(view, "BindingStatus").Text;
        // An axis only, a button only, and one device of several.
        var inputs = new Inputs(wheel, shifter); var view = Listening("Handbrake", false, inputs); Pick(Part<Segments>(view, "BindingKind"), "Axis");
        Gesture(now => view.Poll(now, none), inputs, wheel, s => s.Buttons[3] = 1); Check(!view.Kept); Gesture(now => view.Poll(now, none), inputs, wheel, s => { s.Values[2] = 1; s.Buttons[3] = 1; }); Check(view.Kept && view.Bindings.Single().Input == "di_z_axis");
        view = Listening("Gear 1", false, inputs); var devices = Part<C.ComboBox>(view, "BindingDevices"); Check(devices.Items.Count == 3 && devices.SelectedIndex == 0 && view.ListenAllDevices); devices.SelectedIndex = 2; Check(!view.ListenAllDevices);
        Gesture(now => view.Poll(now, none), inputs, wheel, s => s.Buttons[3] = 1); Check(!view.Kept); Gesture(now => view.Poll(now, none), inputs, shifter, s => s.Buttons[0] = 1); Check(view.Kept && view.Bindings.Single() == On(shifter, "Gear 1", "di_button_0"));
        view = Listening("Gear 1", false, inputs, all: false); Check(Part<C.ComboBox>(view, "BindingDevices").SelectedIndex == 1 && !view.ListenAllDevices);
        // Recentering takes a button or hat, never an axis.
        view = Listening("Recenter", false, inputs, recenter: true); Check(!Part<Segments>(view, "BindingKind").IsVisibleIn(view) && !Part<Segments>(view, "BindingSource").IsVisibleIn(view));
        Gesture(now => view.Poll(now, none), inputs, wheel, s => s.Values[2] = 1); Check(!view.Kept); Gesture(now => view.Poll(now, none), inputs, wheel, s => s.Buttons[11] = 1); Check(view.Kept && view.Bindings.Single() == RecenterButton);
        // While another window is in front nothing is read. A device that goes away says so.
        view = Listening("Horn", false, inputs); view.Paused(); Gesture(now => view.Poll(now, none), inputs, wheel, s => s.Buttons[3] = 1); Check(!view.Kept); view.Resumed();
        view.Poll(time, none); view.Poll(time += 40, none); var rest = inputs.Samples[wheel.Id]; var pressed = rest.Copy(); pressed.Buttons[3] = 1; inputs.Samples[wheel.Id] = pressed; view.Poll(time += 40, none); Check(Status(view) == "G29 Racing Wheel · button 3 — release / return to rest.");
        pressed = pressed.Copy(); pressed.Connected = 0; inputs.Samples[wheel.Id] = pressed; view.Poll(time += 40, none); Check(Status(view) == "Device disconnected. Reconnect and Refresh." && !view.Kept);
        // Without device support the keyboard still works, and Refresh tries again.
        var tries = 0; view = new BindingView("Horn", false, _ => ++tries == 1 ? throw new IOException("Device input is missing.") : inputs); Opened(view); Check(Status(view) == "Device input is missing."); view.Poll(time, none); Check(Status(view) == "Device input is missing.");
        Pick(Part<Segments>(view, "BindingSource"), "Keyboard"); Check(Raise(view, 0x48)); Release(view); Check(view.Kept);
        tries = 0; view = Opened(new BindingView("Horn", false, _ => ++tries == 1 ? throw new IOException("Device input is missing.") : inputs)); Click(Part<C.Button>(view, "BindingRefresh")); view.Poll(time, none); Check(Part<C.ComboBox>(view, "BindingDevices").Items.Count == 3 && Status(view) != "Device input is missing.");
    }

    // --- Calibration --------------------------------------------------------------------

    private static void Calibrating(string root)
    {
        var exact = On(wheel, "Brake", "di_z_axis") with { DeadZone = .0512m, Saturation = .98765m }; var view = Laid(new CalibrationView(exact)); Check(view.Binding == exact && !view.Applied);
        var apply = Part<C.Button>(view, "CalibrationApply"); var dead = Part<Input>(view, "DeadzonePercent"); var full = Part<Input>(view, "SaturationPercent"); string Problem() => Part<C.TextBlock>(view, "CalibrationProblem").Text;
        Check(apply.IsEnabled && Problem() == "" && dead.Text == 5.12m.ToString("0.##"));
        foreach (var bad in new[] { "", "x", "91", "-1", "1e1" }) { dead.Text = bad; if (apply.IsEnabled || Problem() != "Enter 0 to 90 percent.") throw new Exception("Modern controls: deadzone " + bad); }
        dead.Text = "12,5"; Check(apply.IsEnabled && view.Binding.DeadZone == .125m && view.Binding.Saturation == .98765m && Math.Abs(Part<C.Slider>(view, "DeadzoneSlider").Value - 12.5) < .01);
        full.Text = "10"; Check(!apply.IsEnabled && Problem() == "Deadzone must be below saturation."); Picture(root, view, "calibration-problem");
        Part<C.Slider>(view, "SaturationSlider").Value = 80.4; Check(apply.IsEnabled && full.Text == "80" && view.Binding.Saturation == .8m); Picture(root, view, "calibration");
        var direction = Part<C.ComboBox>(view, "AxisDirection"); Check(direction.Items.Cast<ContentItem>().Select(d => d.Id).Order().SequenceEqual(DrivingControls.Calibrations.Order()));
        foreach (ContentItem item in direction.Items)
        {
            direction.SelectedItem = item; var why = DrivingControls.CalibrationProblem(view.Binding); Check(view.Binding.Calibration == item.Id && apply.IsEnabled == (why is null) && Problem() == (why ?? ""));
        }
        direction.SelectedIndex = 1; Click(Part<C.Button>(view, "CalibrationReset")); Check(view.Binding == exact with { Calibration = "uniDirNeg", DeadZone = 0, Saturation = 1 }); Click(Part<C.Button>(view, "CalibrationCancel")); Check(!view.Applied); Click(apply); Check(view.Applied);
    }

    // --- Live input ---------------------------------------------------------------------

    private static void Live(string root)
    {
        var inputs = new Inputs(wheel, pad); var other = On(shifter, "Gear 1", "di_button_0"); var view = new LiveInputView(_ => inputs, [other, Key("Horn", 0x48)]); view.Opened(); Stop(view); view.Resumed(); Stop(view); Laid(view);
        string[] Texts() => [.. All(Laid(view)).OfType<C.TextBlock>().Where(b => b.IsVisibleIn(view)).Select(b => b.Text)]; string Said(string name) => Part<C.TextBlock>(view, name).Text;
        Check(Said("LiveStatus") == "Live — 2 of 2 detected devices connected" && Texts().Contains("USB shifter") && Texts().Any(t => t.StartsWith("Bound, but not connected.", StringComparison.Ordinal)) && Texts().Contains("Left trigger") && Texts().Contains("X rotation") == false && Texts().Contains("Slider 0"));
        var turned = inputs.Samples[wheel.Id].Copy(); turned.Values[0] = -.42f; turned.Buttons[3] = turned.Buttons[11] = 1; turned.Pov[0] = 9000; inputs.Samples[wheel.Id] = turned;
        var pulled = inputs.Samples[pad.Id].Copy(); pulled.Values[5] = .7f; pulled.Buttons[0] = 1; inputs.Samples[pad.Id] = pulled; view.Poll();
        Check(Texts().Contains(DrivingInputMonitor.AxisText(-.42f)) && Texts().Contains("Buttons, from 0: " + DrivingInputMonitor.ButtonsText(wheel, turned)) && Texts().Contains("Hats: " + DrivingInputMonitor.HatsText(turned)) && Texts().Contains("Buttons: " + DrivingInputMonitor.ButtonsText(pad, pulled))); Picture(root, view, "live");
        // A test plays for a second, one at a time, and never on after the window is left.
        var tests = All(view).OfType<C.Button>().Where(b => b.Content is string text && text.StartsWith("Test ", StringComparison.Ordinal)).ToArray(); Check(tests.Select(b => (string)b.Content).SequenceEqual(["Test force feedback", "Test rumble"]));
        Click(tests[0]); Check(Said("FeedbackStatus") == "Playing on G29 Racing Wheel."); Click(tests[1]); view.Paused(); Check(inputs.Played.SequenceEqual([(wheel.Name, 1000u), (wheel.Name, 0u), (pad.Name, 1000u), (pad.Name, 0u)]) && Said("LiveStatus") == "Paused while this window is inactive.");
        turned = turned.Copy(); turned.Connected = 0; inputs.Samples[wheel.Id] = turned; view.Resumed(); Stop(view); Check(Said("LiveStatus") == "Live — 1 of 2 detected devices connected" && Texts().Contains("Disconnected"));
        Click(tests[1]); view.Closed(); Check(inputs.Closed == 1 && inputs.Played[^1] == (pad.Name, 0u));
        view = new LiveInputView(_ => new Inputs(), []); view.Opened(); Stop(view); Check(Said("LiveStatus") == "No controllers detected. Connect a device, then refresh."); view.Closed();
        view = new LiveInputView(_ => throw new IOException("Device input is missing."), []); view.Opened(); view.Paused(); view.Resumed(); Check(Said("LiveStatus") == "Device input is missing."); view.Closed();
    }

    // --- Saving -------------------------------------------------------------------------

    private static void Saving(Shell shell, SessionClient client)
    {
        shell.Present = view => ((CockpitTextureView)view).Problem = null; // The saved settings use new textures.
        var path = DrivingControls.SettingsPath(client.Root); if (File.Exists(path)) File.Delete(path); shell.Draft.Load(shell.Draft.Saved); shell.Draft.LoadDriving(new()); Go(shell, "Controls", "ControlsDriving"); Check(!shell.Draft.Unsaved);
        string Problem() => Part<C.TextBlock>(shell, "DrivingProblem").Text; var save = Part<C.Button>(shell, "SaveSettings"); var example = Example();
        // Bindings count as unsaved changes, and are written with the other settings.
        shell.Act(() => shell.Draft.UseProfile(Example())); Check(shell.Draft.Unsaved && save.IsEnabled && !File.Exists(path)); Click(save);
        if (shell.Draft.Unsaved || !DrivingControls.Load(client.Root).Same(example) || !shell.NoticeText.StartsWith("Settings saved.", StringComparison.Ordinal)) throw new Exception($"Modern controls: bindings are not saved: {shell.NoticeText} {shell.Draft.DrivingUnsaved} {shell.Draft.Current == shell.Draft.Saved}");
        // Not while the game runs: neither by saving nor by a launch. Other settings can still be saved then.
        var bytes = File.ReadAllBytes(path); shell.GameRuns = () => true; shell.EditDriving(d => d.SteeringLinearity = 5); Click(save); Check(shell.Draft.DrivingUnsaved && shell.NoticeText == DrivingControls.CloseGame);
        shell.Say(""); shell.Launch(false); Check(shell.Draft.DrivingUnsaved && shell.NoticeText == DrivingControls.CloseGame && shell.Progress is null && File.ReadAllBytes(path).SequenceEqual(bytes));
        shell.Draft.LoadDriving(DrivingControls.Load(client.Root)); shell.Edit(c => c with { ControllerRumble = 250 }); Click(save); Check(!shell.Draft.Unsaved && client.Load().ControllerRumble == 250); shell.GameRuns = () => false;
        // Bindings the game cannot use are explained while they are edited, and are not saved.
        shell.EditDriving(d => d.Assign(On(wheel, "Steer Right", "di_x_axis", "biDirLower"))); var problems = shell.Draft.Driving.Problems(); Check(problems.Count > 0 && Problem() == string.Join("\n", problems)); Click(save); Check(shell.Draft.DrivingUnsaved && File.ReadAllBytes(path).SequenceEqual(bytes) && shell.NoticeText.Contains(problems[0], StringComparison.Ordinal));
        Toggle(Part<Option>(shell, "DrivingEnabled")); Check(Problem() == ""); // Unused bindings may be incomplete.
        // What Classic or a launch wrote meanwhile appears when the page opens, but never over edits.
        example.SteeringLinearity = -6; example.Save(client.Root); shell.Open("Drive"); shell.Open("Controls"); Check(shell.Draft.DrivingUnsaved && shell.Draft.Driving.SteeringLinearity != -6);
        shell.Draft.LoadDriving(DrivingControls.Load(client.Root)); example.SteeringLinearity = -7; example.Save(client.Root); shell.Open("Drive"); shell.Open("Controls"); Check(Part<SliderField>(shell, "SteeringLinearity").Slider.Value == -7 && !shell.Draft.Unsaved);
        // A damaged file is reported and left alone; the other settings still work.
        File.WriteAllText(path, "{"); shell.Open("Drive"); shell.Open("Controls"); Check(Problem().StartsWith("The driving bindings could not be read.", StringComparison.Ordinal) && !Part<C.Button>(shell, "DrivingWizard").IsEnabled && !Part<Option>(shell, "DrivingEnabled").IsEnabled);
        shell.Edit(c => c with { ControllerRumble = 260 }); Click(save); Check(client.Load().ControllerRumble == 260 && File.ReadAllText(path) == "{");
        example.Save(client.Root); shell.Open("Drive"); shell.Open("Controls"); Check(Problem() == "" && Part<C.Button>(shell, "DrivingWizard").IsEnabled);
    }

    // --- Recentering --------------------------------------------------------------------

    // Binds a new key and a wheel button.
    internal static void Recenter(Shell shell)
    {
        var key = Part<C.Button>(shell, "RecenterKey"); Click(key); shell.RecenterKeyDown(0x78, 5); Check(shell.Draft.Current is { RecenterKey: 0x78, RecenterModifiers: 5 });
        var page = (ControlsPage)Part<C.ContentControl>(shell, "Page").Content; var present = shell.Present; var inputs = new Inputs(wheel, pad); page.OpenInput = _ => inputs;
        shell.Present = view => { var binding = Opened((BindingView)view); Gesture(now => binding.Poll(now, none), inputs, wheel, s => s.Buttons[11] = 1); Check(binding.Kept); };
        Click(Part<C.Button>(shell, "RecenterDevice")); Check(shell.Draft.Current.RecenterDevice == RecenterButton && Part<C.TextBlock>(shell, "RecenterDeviceText").Text == DrivingInput.Description(RecenterButton)); shell.Present = present;
    }
    private static void Shortcut(Shell shell)
    {
        Go(shell, "Controls", "ControlsVr"); shell.Edit(c => c with { RecenterKey = 0x24, RecenterModifiers = 0, RecenterDevice = RecenterButton }); var button = Part<C.Button>(shell, "RecenterKey"); var start = shell.Draft.Current;
        string Label() => (string)button.Content; bool Waiting() => shell.CapturingRecenter && Label() == "Press a key…" && Part<C.TextBlock>(shell, "RecenterCapture").Visibility == W.Visibility.Visible;
        Check(Label() == "Home" && !Raise(button, 0x41)); // Without a request keys do what they always do.
        Click(button); Check(Waiting() && button.IsEnabled && !shell.Now.CanLaunch && !shell.Now.CanSave && !Part<Option>(shell, "KeepHorizonLevel").IsEnabled);
        foreach (var key in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B }) Check(Raise(button, key) && Waiting()); // More follows.
        Check(Raise(button, 0x2C) && Waiting() && shell.NoticeText == "Choose another key; system shortcuts are reserved."); Check(Raise(button, 0x73, repeat: true) && Waiting());
        Check(Raise(button, 0x1B) && !shell.CapturingRecenter && Label() == "Home" && shell.Draft.Current == start);
        // Help and the menu key are ordinary keys while waiting.
        foreach (var (key, name) in new[] { (0x70, "F1"), (0x79, "F10"), (0x09, "Tab"), (0x20, "Space") }) { Click(button); Check(Raise(button, key) && !shell.CapturingRecenter && shell.Draft.Current.RecenterKey == key && Label() == name && shell.NoticeText == "Recenter shortcut changed. Save settings or launch to keep it."); }
        Click(button); shell.RecenterKeyDown(0x73, 2); Check(Waiting()); shell.RecenterKeyDown(0x52, 7); Check(Label() == "Ctrl+Alt+Shift+R" && RecenterShortcut.Label(shell.Draft.Current.RecenterKey, shell.Draft.Current.RecenterModifiers) == Label());
        // Leaving the button, the tab or the page stops waiting.
        var kept = shell.Draft.Current; Click(button); button.RaiseEvent(new I.KeyboardFocusChangedEventArgs(I.Keyboard.PrimaryDevice, 0, button, null) { RoutedEvent = I.Keyboard.LostKeyboardFocusEvent }); Check(!shell.CapturingRecenter);
        Click(button); Go(shell, "Controls", "ControlsCamera"); Check(!shell.CapturingRecenter); Go(shell, "Controls", "ControlsVr"); Click(button); shell.Open("Drive"); Check(!shell.CapturingRecenter && shell.Now.CanSave && shell.Draft.Current == kept);
        Go(shell, "Controls", "ControlsVr"); var clear = Part<C.Button>(shell, "ClearRecenterDevice"); Check(clear.IsEnabled); Click(clear); Check(shell.Draft.Current.RecenterDevice is null && !clear.IsEnabled && Part<C.TextBlock>(shell, "RecenterDeviceText").Text == "Not bound");
        shell.Edit(_ => shell.Draft.Saved);
    }

    // --- Pictures -----------------------------------------------------------------------

    private static void Picture(string root, DialogView view, string name)
    {
        view.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); Save(root, view, (int)Math.Ceiling(view.DesiredSize.Width), (int)Math.Ceiling(view.DesiredSize.Height), "dialog-" + name);
    }
    private static void Views(string root)
    {
        var inputs = new Inputs(wheel, shifter, pad); var run = Listening(null, false, inputs); void poll(long now) => run.Poll(now, none);
        for (var end = time + 800; time < end; time += 40) poll(time); Picture(root, run, "binding");
        while (!Run(run).Wizard.Asking) Click(Part<C.Button>(run, "WizardSkip")); Picture(root, run, "binding-batch");
        Picture(root, Listening("Handbrake", true, inputs), "binding-key"); Picture(root, Listening("Recenter", false, inputs, recenter: true), "binding-recenter");
        Picture(root, new QuestionView("Chase camera", "Chase camera", ChaseCameraPanel.Instructions, []), "chase");
    }
}
