namespace GRID2VR.Wpf;

using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

/// <summary>Waits for the key, button or axis an action gets: for one action, for the wizard's batches, for recentering or for the seat panel.
/// It listens to the keyboard and every device at once; one of them can be chosen when another gets in the way.</summary>
internal sealed class BindingView : DialogView
{
    private static readonly ContentItem[] kinds = [new("Any", "Anything"), new("Button", "Key or button"), new("Axis", "Axis")];
    private readonly BindingRun run;
    private readonly Func<nint, IDrivingInput> open;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly TextBlock batch, heading = new() { Name = "BindingAction" }, status = new() { Name = "BindingStatus", MinHeight = 38, Margin = new Thickness(0, 6, 0, 0) }, instruction, last;
    private readonly Meter progress = new() { Margin = new Thickness(0, 0, 0, 14) };
    private readonly Border capture;
    private readonly StackPanel choices = new() { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button narrow = new() { Name = "BindingNarrow", Content = "Picks up the wrong input?", Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Segments kind = new() { Name = "BindingKind", Margin = new Thickness(0, 14, 0, 0) };
    private readonly ComboBox devices = new() { Name = "BindingDevices" };
    private readonly Button back, skip, retry, bindBatch, skipBatch, finish, cancel;
    private readonly bool recenter;
    private IDrivingInput? input;
    private DeviceChanges? changes;
    private string? problem;
    private bool showing, choosing, listening, away; private (bool Hears, bool Detects)? drawn;

    public IReadOnlyList<DrivingBinding> Bindings => run.Wizard.Bindings;
    public bool Kept => run.Kept;

    // action: null runs the wizard. refuse: see BindingRun.
    public BindingView(string? action, Func<nint, IDrivingInput> openInput, bool recenter = false, Func<DrivingBinding, string?>? refuse = null) : base(recenter ? "Bind recenter" : refuse is not null ? "Bind the seat and HUD panel" : "Bind driving controls")
    {
        this.recenter = recenter; open = openInput; run = new(action, recenter, refuse); Width = 540;
        batch = Text("", "Label", 6, "BindingBatch"); Body.Children.Add(progress);
        progress.Visibility = batch.Visibility = DrivePage.Shown(run.Wizard.Batches.Count > 1);
        heading.SetResourceReference(StyleProperty, "Title"); status.SetResourceReference(StyleProperty, "Text"); AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        // Keys are bound while this box has the keyboard. Tab leaves it for the buttons, where keys work as usual.
        capture = new Border { Name = "BindingCapture", Focusable = true, FocusVisualStyle = null, BorderThickness = new Thickness(2), Padding = new Thickness(18, 14, 18, 12), Child = new StackPanel { Children = { heading, status } } };
        AutomationProperties.SetName(capture, "Input");
        capture.PreviewKeyDown += (_, e) => { if (Press(KeyCodes.Of(e), e.IsRepeat)) e.Handled = true; };
        capture.MouseLeftButtonDown += (_, _) => capture.Focus();
        capture.GotKeyboardFocus += (_, _) => { away = false; ShowStatus(); }; capture.LostKeyboardFocus += (_, _) => { away = true; ShowStatus(); };
        Body.Children.Add(capture);
        instruction = Text("", "Hint", 0, "BindingInstruction"); instruction.Margin = new Thickness(0, 12, 0, 0); instruction.MinHeight = 36;
        last = Text("", "Text", 0, "BindingLast"); last.Margin = new Thickness(0, 6, 0, 0); last.Visibility = progress.Visibility;

        kind.Fill(kinds); AutomationProperties.SetName(kind, "Listen for"); AutomationProperties.SetName(devices, "Listen to");
        kind.Chosen += id => Listen(run.Source with { Kind = Enum.Parse<InputKind>(id) });
        devices.SelectionChanged += (_, _) => { if (!showing && devices.SelectedItem is ContentItem item) Listen(From(item.Id)); };
        narrow.SetResourceReference(StyleProperty, "Link"); narrow.Click += (_, _) => { choosing = true; ShowStep(); devices.Focus(); };
        var refresh = new Button { Name = "BindingRefresh", Content = "Refresh devices", Margin = new Thickness(0, 6, 0, 0) }; refresh.SetResourceReference(StyleProperty, "Link"); refresh.Click += (_, _) => RefreshDevices();
        choices.Children.Add(devices); choices.Children.Add(kind); choices.Children.Add(refresh); Body.Children.Add(narrow); Body.Children.Add(choices);
        kind.Visibility = DrivePage.Shown(!recenter && refuse is null); // It must be a button.

        finish = Button("Finish", "WizardFinish", run.End); skipBatch = Button("Skip batch", "WizardSkipBatch", run.Skip); bindBatch = Button("Bind", "WizardBindBatch", run.Accept);
        back = Button("Back", "WizardBack", run.Back); skip = Button("Skip", "WizardSkip", () => run.Next(null)); retry = Button("Try again", "BindingRetry", run.Begin);
        // Escape can be a binding, so it cancels only where keys are not bound.
        cancel = Button("Cancel", "BindingCancel", run.End, cancels: recenter);
        run.Source = run.Source with { Auto = true };
        run.Began += ShowStep; run.Ended += Finish; timer.Tick += (_, _) => Poll(Environment.TickCount64, BindingRun.KeyDown);
        run.Begin();
    }

    public override void Opened()
    {
        RefreshDevices(); timer.Start();
        // Opening the devices again starts the step anew, so what is held right now is finished first.
        changes = new(Handle, () => { if (run.Detected is null) RefreshDevices(); else changes!.Wait(); });
    }
    public override void Resumed() { listening = true; run.Begin(); }
    // What was pressed for another window is not meant for this one.
    public override void Paused() { listening = false; run.Begin(); }
    // Closing the window is the same as Cancel: finished batches are kept.
    public override bool MayClose() { if (!run.Wizard.Done) run.Wizard.Finish(); return true; }
    public override void Closed() { timer.Stop(); changes?.Dispose(); input?.Dispose(); input = null; }

    private void RefreshDevices()
    {
        input?.Dispose(); input = null; problem = null; var chosen = (devices.SelectedItem as ContentItem)?.Id ?? "";
        try { input = open(Handle); } catch (Exception error) { problem = error.Message; }
        var everything = recenter ? new ContentItem[] { new("", "All devices") } : [new("", "Keyboard and all devices"), new("Keyboard", "Keyboard only")];
        showing = true; devices.ItemsSource = everything.Concat(input?.Devices.Select(d => new ContentItem(d.Id, d.Name)) ?? []).ToArray();
        // A chosen device that is gone does not leave the window deaf.
        devices.SelectedItem = devices.Items.Cast<ContentItem>().FirstOrDefault(d => d.Id == chosen) ?? devices.Items[0]; showing = false;
        Listen(From(((ContentItem)devices.SelectedItem!).Id));
    }
    private BindingSource From(string id) => new(id == "Keyboard", id is "" or "Keyboard", id is "" or "Keyboard" ? null : id, run.Source.Kind, true);
    private void Listen(BindingSource next) { if (showing) return; run.Source = next; run.Begin(); }

    // False leaves the key to the window.
    internal bool Press(int key, bool repeat = false)
    {
        // A key still held from the step or button before is not an answer to this one.
        if (repeat) return run.TakesKeys && key != 9;
        var used = run.Key(key, Environment.TickCount64); ShowStatus(); return used;
    }
    internal void Poll(long now, Func<int, bool> keyDown)
    {
        if (!listening) return;
        run.Poll(input, now, keyDown); ShowStatus();
    }

    private void ShowStep()
    {
        var wizard = run.Wizard; var asking = wizard.Asking; var actions = wizard.Batch.Actions.Length;
        showing = true; kind.Show(run.Source.Kind.ToString()); kind.IsEnabled = !run.Source.Keyboard; showing = false;
        batch.Text = $"{(asking ? "Next: " : "")}{wizard.Batch.Name} · batch {wizard.BatchIndex + 1} of {wizard.Batches.Count}" + (asking ? "" : $" · {wizard.Step + 1} of {actions}");
        progress.Value = asking ? 0 : 100d * wizard.Step / actions;
        heading.Text = asking ? wizard.Batch.Name + "?" : recenter ? "Recenter" : wizard.Action;
        instruction.Text = run.Instruction;
        last.Text = run.Last is { } done ? $"Bound {done.Action} to {BindingRow.Describe(done)}." : "";
        status.Visibility = DrivePage.Shown(!asking); narrow.Visibility = DrivePage.Shown(!asking && !choosing); choices.Visibility = DrivePage.Shown(!asking && choosing);
        capture.Focusable = !asking; back.IsEnabled = wizard.CanGoBack;
        foreach (var button in new[] { retry, cancel }) button.Visibility = DrivePage.Shown(!asking);
        foreach (var button in new[] { back, skip }) button.Visibility = DrivePage.Shown(!asking && wizard.Batches.Count > 1); // A single action is left alone by Cancel.
        foreach (var button in new[] { finish, skipBatch, bindBatch }) button.Visibility = DrivePage.Shown(asking);
        ShowStatus();
        // Arrow keys go through the choices one by one, so they keep the keyboard there.
        if (asking) bindBatch.Focus(); else if (!choices.IsKeyboardFocusWithin || InputManager.Current.MostRecentInputDevice is not KeyboardDevice) capture.Focus();
    }
    private void ShowStatus()
    {
        var deaf = run.TakesKeys && away && listening; var found = run.Detected;
        var text = found is not null ? $"{BindingRow.Describe(found)} — let go to finish."
            : run.Source.Keyboard ? deaf ? "Click here, then press a key." : run.Status == "Ready" ? "Press a key." : run.Status
            : (problem ?? run.Status) + (deaf ? " Click here to bind a key." : problem is not null && run.TakesKeys ? " Keys can still be bound." : "");
        if (status.Text != text) status.Text = text;
        // An edge while something pressed now is bound, and filled while it is.
        var now = (!run.Wizard.Asking && !(run.Source.Keyboard && away), found is not null);
        if (now == drawn) return; drawn = now;
        capture.SetResourceReference(Border.BorderBrushProperty, now.Item1 ? "Accent" : "Edge"); capture.SetResourceReference(Border.BackgroundProperty, now.Item2 ? "Accent" : "Cell");
        foreach (var part in new[] { heading, status }) part.SetResourceReference(ForegroundProperty, now.Item2 ? "OnAccent" : "Ink");
    }
}

/// <summary>Tells when Windows adds or removes devices. A wheel arrives as several of them, so it waits for the last.</summary>
internal sealed class DeviceChanges : IDisposable
{
    private readonly System.Windows.Interop.HwndSource? window;
    private readonly DispatcherTimer settled = new() { Interval = TimeSpan.FromMilliseconds(700) };
    public DeviceChanges(nint handle, Action changed)
    {
        window = handle == 0 ? null : System.Windows.Interop.HwndSource.FromHwnd(handle); window?.AddHook(Heard);
        settled.Tick += (_, _) => { settled.Stop(); changed(); };
    }
    private nint Heard(nint _, int message, nint kind, nint data, ref bool handled) { if (message == 0x219 && kind == 7) Wait(); return 0; } // WM_DEVICECHANGE, DBT_DEVNODES_CHANGED
    public void Wait() { settled.Stop(); settled.Start(); }
    public void Dispose() { settled.Stop(); window?.RemoveHook(Heard); }
}

/// <summary>Direction, deadzone and sensitivity of one device input.</summary>
internal sealed class CalibrationView : DialogView
{
    // GRID 2's own names for how an axis is read.
    private static readonly ContentItem[] directions = [new("uniDirPos", "Pedal or lever"), new("uniDirNeg", "Pedal or lever, inverted"), new("biDirLower", "Centred axis, negative side"), new("biDirUpper", "Centred axis, positive side")];
    private readonly DrivingBinding original;
    private readonly ComboBox direction = new() { Name = "AxisDirection", ItemsSource = directions };
    private readonly Percent dead, full;
    private readonly ResponseCurve curve = new();
    private readonly TextBlock problem;
    private readonly Button apply;
    public bool Applied { get; private set; }
    public DrivingBinding Binding => original with { Calibration = ((ContentItem)direction.SelectedItem).Id, DeadZone = dead.Value / 100m, Saturation = full.Value / 100m };

    public CalibrationView(DrivingBinding binding) : base("Calibrate " + binding.Action)
    {
        original = binding; MinWidth = 500;
        Text(binding.Action, "Title", 2); Text(DrivingInput.Description(binding), "Hint", 18);
        Text("Reads as", "Label", 6); AutomationProperties.SetName(direction, "Reads as"); direction.SelectedItem = directions.Single(d => d.Id == binding.Calibration); Body.Children.Add(direction);
        dead = new("Deadzone", "Deadzone", 0, 90, binding.DeadZone * 100m); full = new("Saturation", "Saturation: travel for full output", 10, 100, binding.Saturation * 100m);
        Body.Children.Add(new Beside { Margin = new Thickness(0, 20, 0, 0), MinFirst = 240, Children = { new StackPanel { Children = { dead, full } }, curve } });
        Text("Movement below the deadzone is ignored. A lower saturation makes the control more sensitive." +
            (binding.Action == "Clutch" ? " Manual H-pattern + clutch treats the last 2% of the travel as fully pressed." : ""), "Hint").Margin = new Thickness(0, 16, 0, 0);
        problem = Text("", "Text", 0, "CalibrationProblem"); problem.SetResourceReference(ForegroundProperty, "Accent"); problem.Margin = new Thickness(0, 8, 0, 0); problem.MinHeight = 19; AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        direction.SelectionChanged += (_, _) => Check(); dead.Changed += Check; full.Changed += Check;
        Button("Reset", "CalibrationReset", () => { dead.Value = 0; full.Value = 100; });
        apply = Button("Apply", "CalibrationApply", () => { Applied = true; Finish(); }); apply.IsDefault = true;
        First = Button("Cancel", "CalibrationCancel", Finish, cancels: true);
        Check();
    }
    private void Check()
    {
        var why = dead.Problem ?? full.Problem ?? DrivingControls.CalibrationProblem(Binding);
        problem.Text = why ?? ""; apply.IsEnabled = why is null; curve.Show((double)dead.Value, (double)full.Value);
    }

    // A slider for whole percents, and a box for exact ones. A saved value is kept as it is until edited.
    private sealed class Percent : StackPanel
    {
        private readonly Slider slider; private readonly Input box; private readonly int least, most;
        private decimal value; private bool showing;
        public event Action? Changed;
        public string? Problem { get; private set; }
        public decimal Value { get => value; set { this.value = value; Problem = null; Draw(true); Changed?.Invoke(); } }
        public Percent(string name, string label, int minimum, int maximum, decimal start)
        {
            least = minimum; most = maximum; value = start; Margin = new Thickness(0, 0, 0, 10);
            var caption = new TextBlock { Text = label + ", %", Margin = new Thickness(0, 0, 0, 4) }; caption.SetResourceReference(StyleProperty, "Label");
            slider = new() { Name = name + "Slider", Minimum = minimum, Maximum = maximum, LargeChange = 10 }; box = new() { Name = name + "Percent", Width = 76, MaxLength = 8, Margin = new Thickness(14, 0, 0, 0) };
            AutomationProperties.SetName(slider, label); AutomationProperties.SetName(box, label + ", percent");
            var row = new DockPanel(); DockPanel.SetDock(box, Dock.Right); row.Children.Add(box); row.Children.Add(slider); Children.Add(caption); Children.Add(row);
            Draw(true);
            slider.ValueChanged += (_, _) => { if (!showing) Value = Math.Round((decimal)slider.Value); };
            box.TextChanged += (_, _) => { if (!showing) Read(); };
        }
        private void Read()
        {
            var good = decimal.TryParse(box.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var number) && number >= least && number <= most;
            Problem = good ? null : $"Enter {least} to {most} percent."; if (good) { value = Math.Round(number, 2); Draw(false); }
            Changed?.Invoke();
        }
        private void Draw(bool text) { showing = true; slider.Value = (double)value; if (text) box.Text = value.ToString("0.##"); showing = false; }
    }

    /// <summary>What the game gets for how far the control is moved.</summary>
    private sealed class ResponseCurve : Drawn
    {
        private double dead, full = 100;
        public void Show(double from, double to) { if ((dead, full) == (from, to)) return; (dead, full) = (from, to); InvalidateVisual(); }
        protected override Size MeasureOverride(Size s) => new(150, 104);
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth - 2, h = ActualHeight - 2; Point At(double x, double y) => new(1 + w * x / 100, 1 + h * (1 - y / 100));
            dc.DrawRectangle(Colour("Cell"), new Pen(Colour("Edge"), 1), new(1, 1, w, h));
            var guide = new Pen(Colour("Line"), 1); foreach (var i in new[] { 25, 50, 75 }) { dc.DrawLine(guide, At(i, 0), At(i, 100)); dc.DrawLine(guide, At(0, i), At(100, i)); }
            var line = new Pen(Colour("Accent"), 2.5) { LineJoin = PenLineJoin.Round }; var top = Math.Max(full, dead);
            dc.DrawLine(line, At(0, 0), At(dead, 0)); dc.DrawLine(line, At(dead, 0), At(top, 100)); dc.DrawLine(line, At(top, 100), At(100, 100));
        }
    }
}

/// <summary>What Windows reads from every device right now. Nothing is bound here.</summary>
internal sealed class LiveInputView : DialogView
{
    private readonly Func<nint, IDrivingInput> open;
    private readonly DrivingBinding[] bindings;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) }, test = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock status, feedback;
    private readonly StackPanel list = new() { Name = "LiveDevices" };
    private readonly List<DeviceView> views = [];
    private IDrivingInput? input;
    private DrivingInput.Device? playing;
    private DeviceChanges? changes;
    private bool opened;

    public LiveInputView(Func<nint, IDrivingInput> openInput, IReadOnlyList<DrivingBinding> saved) : base("Live input")
    {
        open = openInput; bindings = [.. saved]; MinWidth = 440; MaxWidth = 720; Width = 680;
        Text("Live input", "Title", 4);
        status = Text("", "Text", 4, "LiveStatus"); AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Text("Before calibration: a released pedal may read −100% or +100%.", "Hint", 14);
        Body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 500, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        feedback = Text("", "Hint", 0, "FeedbackStatus"); feedback.Margin = new Thickness(0, 12, 0, 0); feedback.MinHeight = 18; AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        Button("Refresh devices", "LiveRefresh", RefreshDevices); First = Button("Close", "LiveClose", Finish, cancels: true);
        timer.Tick += (_, _) => Poll(); test.Tick += (_, _) => StopTest();
    }

    public override void Opened() { base.Opened(); opened = true; RefreshDevices(); changes = new(Handle, () => { RefreshDevices(); if (Window.GetWindow(this) is { IsActive: false }) Paused(); }); }
    public override void Resumed() { if (!opened || input is null) return; Poll(); timer.Start(); }
    public override void Paused() { StopTest(); timer.Stop(); if (input is not null) status.Text = "Paused while this window is inactive."; }
    public override void Closed() { StopTest(); timer.Stop(); changes?.Dispose(); input?.Dispose(); input = null; }

    private void RefreshDevices()
    {
        StopTest(); timer.Stop(); input?.Dispose(); input = null; views.Clear(); list.Children.Clear(); feedback.Text = "";
        try { input = open(Handle); } catch (Exception error) { status.Text = error.Message; return; }
        foreach (var device in input.Devices) { var view = new DeviceView(device, input.FeedbackAvailable, Test); views.Add(view); list.Children.Add(view); }
        foreach (var missing in DrivingInputMonitor.MissingDevices(bindings, input.Devices)) list.Children.Add(Block(missing.Device, $"Bound, but not connected. {DrivingInputMonitor.MissingHelp}", missing.DeviceId));
        Poll(); timer.Start();
    }
    internal void Poll()
    {
        if (input is null) return;
        var connected = 0; foreach (var view in views) if (view.Update(input.Read(view.Device))) connected++;
        var text = DrivingInputMonitor.StatusText(views.Count, connected); if (status.Text != text) status.Text = text;
    }
    private void Test(DrivingInput.Device device)
    {
        if (input is null) return;
        StopTest(); feedback.Text = input.TestFeedback(device, 1000, out var plays);
        if (plays) { playing = device; test.Start(); }
    }
    private void StopTest() { test.Stop(); if (playing is not null) input?.TestFeedback(playing, 0, out _); playing = null; }

    private static TextBlock Line(string text, string style) { var block = new TextBlock { Text = text }; block.SetResourceReference(StyleProperty, style); return block; }
    private static Border Block(string name, string about, string id, params UIElement[] parts)
    {
        var title = Line(name, "Section"); title.ToolTip = id; var note = Line(about, "Hint"); note.Margin = new Thickness(0, 2, 0, 0); var inside = new StackPanel { Children = { title, note } };
        foreach (var part in parts) inside.Children.Add(part);
        var box = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 12), Child = inside };
        box.SetResourceReference(Border.BorderBrushProperty, "Edge"); box.SetResourceReference(Border.BackgroundProperty, "Cell"); return box;
    }

    private sealed class DeviceView : ContentControl
    {
        public DrivingInput.Device Device { get; }
        private readonly TextBlock buttons = Line("", "Text"), hats = Line("", "Hint"), connection;
        private readonly (StackPanel Row, TextBlock Text, AxisBar Bar)[] axes;
        public DeviceView(DrivingInput.Device device, bool feedback, Action<DrivingInput.Device> play)
        {
            Device = device; Focusable = false; var grid = new Columns { MinColumn = 220, Gap = 24, RowGap = 8, Margin = new Thickness(0, 10, 0, 10) };
            axes = [.. DrivingInputMonitor.AxisNames(device).Select((name, i) =>
            {
                var text = Line("", "Label"); text.HorizontalAlignment = HorizontalAlignment.Right; var bar = new AxisBar { From = device.Xbox && i >= 4 ? 0 : -1 };
                var row = new StackPanel { Children = { new Grid { Children = { Line(name, "Label"), text } }, bar } }; grid.Children.Add(row); return (row, text, bar);
            })];
            var test = new Button { Content = device.Xbox ? "Test rumble" : "Test force feedback", Height = 32, IsEnabled = feedback, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            AutomationProperties.SetName(test, $"{test.Content} on {device.Name}"); test.Click += (_, _) => play(device);
            var block = Block(device.Name, "", device.Id, grid, buttons, hats, test); connection = (TextBlock)((StackPanel)block.Child).Children[1]; hats.Visibility = DrivePage.Shown(!device.Xbox); Content = block;
        }
        // Axes the device does not have are left out.
        public bool Update(DrivingInput.Sample sample)
        {
            for (var i = 0; i < axes.Length; i++)
            {
                var value = DrivingInputMonitor.AxisValue(sample, i); axes[i].Row.Visibility = DrivePage.Shown(value is not null); if (value is not { } now) continue;
                Say(axes[i].Text, DrivingInputMonitor.AxisText(now)); axes[i].Bar.Value = now;
            }
            var on = sample.Connected != 0; Say(connection, on ? "Connected" : "Disconnected");
            Say(buttons, on ? (Device.Xbox ? "Buttons: " : "Buttons, from 0: ") + DrivingInputMonitor.ButtonsText(Device, sample) : ""); Say(hats, on ? "Hats: " + DrivingInputMonitor.HatsText(sample) : ""); return on;
        }
        private static void Say(TextBlock box, string text) { if (box.Text != text) box.Text = text; }
    }
}

/// <summary>Where an axis stands, from its centre or from its start.</summary>
public sealed class AxisBar : Drawn
{
    public static readonly DependencyProperty ValueProperty = Property<AxisBar>(nameof(Value), 0);
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double From { get; set; } = -1;
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 200 : s.Width, 14);
    protected override void OnRender(DrawingContext dc)
    {
        double At(double value) => ActualWidth * (Math.Max(From, value) - From) / (1 - From); double zero = At(0), now = At(Value);
        dc.DrawRectangle(Colour("Line"), null, new(0, 5, ActualWidth, 5)); dc.DrawRectangle(Colour("Accent"), null, new(Math.Min(zero, now), 5, Math.Abs(now - zero), 5));
        if (From < 0) dc.DrawRectangle(Colour("Edge"), null, new(zero - 1, 1, 2, 13));
        dc.DrawRectangle(Colour("Ink"), null, new(Math.Clamp(now - 1.5, 0, Math.Max(0, ActualWidth - 3)), 1, 3, 13));
    }
}
