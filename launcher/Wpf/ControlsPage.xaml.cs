namespace GRID2VR.Wpf;

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

/// <summary>Driving bindings, force feedback and rumble, chase camera and recentering. Simple view keeps the bindings.</summary>
internal sealed partial class ControlsPage : SettingsPage
{
    private static readonly ContentItem[] tabs = [new("Driving", "Driving"), new("Feedback", "Feedback"), new("Camera", "Chase camera"), new("Vr", "VR")],
        mouseModes = [new("left", "Hold left"), new("right", "Hold right"), new("always", "Always on")],
        transmissions = [.. DrivingControls.Transmissions.Zip(DrivingControls.TransmissionLabels, (id, label) => new ContentItem(id, label))];
    private readonly ActionRow[] rows = [.. DrivingControls.WizardBatches.SelectMany(b => b.Actions.Select(a => new ActionRow(a, b.Name)))];
    private string tab = "Driving";

    // Tests supply their own devices and files. saving, start name -> chosen file, or null.
    internal Func<nint, IDrivingInput> OpenInput { get; set; } = window => new DrivingInput(window);
    internal Func<bool, string?> ChooseFile { get; set; }

    public ControlsPage(Shell owner)
    {
        InitializeComponent(); Attach(owner); ChooseFile = AskFile;
        ControlsTabs.Fill(tabs, "Controls"); ControlsTabs.Chosen += id => { tab = id; owner.CaptureRecenter(false); owner.Refresh(); };

        var actions = new ListCollectionView(rows); actions.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ActionRow.Group)));
        DrivingActions.ItemsSource = actions; DrivingActions.SelectedItem = rows[0]; DrivingTransmission.ItemsSource = transmissions;
        DrivingEnabled.Ticked += value => Change(d => d.Enabled = value);
        DrivingWarnMissing.Ticked += value => Change(d => d.WarnMissingDevices = value);
        SteeringLinearity.Moved += value => Change(d => d.SteeringLinearity = (int)value);
        ClutchShiftThreshold.Moved += value => Change(d => d.ClutchShiftThreshold = (int)value);

        static bool next(LauncherState now) => now.CanPrepareNext;
        bool forces(LauncherState now) => next(now) && Value.ForceFeedbackOverride;
        bool looks(LauncherState now) => next(now) && Value.ChaseFreeLook;
        Bind(ForceFeedbackOverride, c => c.ForceFeedbackOverride, (c, v) => c with { ForceFeedbackOverride = v }, next);
        Bind(ForceFeedbackStrength, c => c.ForceFeedbackStrength, (c, v) => c with { ForceFeedbackStrength = (int)v }, forces);
        Bind(ForceFeedbackWeight, c => c.ForceFeedbackWeight, (c, v) => c with { ForceFeedbackWeight = (int)v }, forces);
        Bind(ForceFeedbackEffects, c => c.ForceFeedbackEffects, (c, v) => c with { ForceFeedbackEffects = (int)v }, forces);
        ControllerRumble.Minimum = Choices.MinControllerRumble; ControllerRumble.Maximum = Choices.MaxControllerRumble; ControllerRumble.Step = Choices.ControllerRumbleStep; ControllerRumble.Jump = Choices.ControllerRumbleStep; ControllerRumble.Suffix = "%";
        RumbleEngine.Step = RumbleEngine.Jump = RumbleBraking.Step = RumbleBraking.Jump = Choices.RumbleEffectStep;
        Bind(ControllerRumble, c => c.ControllerRumble, (c, v) => c with { ControllerRumble = (int)v }, next);
        Bind(RumbleEngine, c => c.RumbleEngine, (c, v) => c with { RumbleEngine = (int)v }, next);
        Bind(RumbleBraking, c => c.RumbleBraking, (c, v) => c with { RumbleBraking = (int)v }, next);

        Bind(ChaseFreeLook, c => c.ChaseFreeLook, (c, v) => c with { ChaseFreeLook = v }, next);
        Bind(ChaseMouseMode, mouseModes, c => c.ChaseMouseMode, (c, v) => c with { ChaseMouseMode = v }, looks);
        Bind(ChaseMaxZoomOut, c => c.ChaseMaxZoomOut, (c, v) => c with { ChaseMaxZoomOut = (int)v }, looks);
        Bind(ChaseMouseSensitivity, c => c.ChaseMouseSensitivity, (c, v) => c with { ChaseMouseSensitivity = (int)v }, looks);
        Bind(ChaseStickSensitivity, c => c.ChaseStickSensitivity, (c, v) => c with { ChaseStickSensitivity = (int)v }, looks);
        Bind(ChaseKeepAngle, c => c.ChaseKeepAngle, (c, v) => c with { ChaseKeepAngle = v }, looks);
        Bind(ChaseHorizontalOnly, c => c.ChaseHorizontalOnly, (c, v) => c with { ChaseHorizontalOnly = v }, looks);
        // Vertical inversion has nothing to act on while the camera only turns left and right.
        Bind(ChaseInvertVertical, c => c.ChaseInvertVertical, (c, v) => c with { ChaseInvertVertical = v }, now => looks(now) && !Value.ChaseHorizontalOnly);

        Bind(KeepHorizonLevel, c => c.KeepHorizonLevel, (c, v) => c with { KeepHorizonLevel = v });
        // Another window, page or control now has the keyboard.
        RecenterKey.LostKeyboardFocus += (_, _) => owner.CaptureRecenter(false);
    }

    // Classic, or a launch, may have changed the bindings.
    public override void Opened() => Shell.ReadDriving();

    protected override void Draw(LauncherState now)
    {
        var part = now.Advanced ? tab : "Driving"; ControlsTabs.Show(part); ControlsTabs.Visibility = DrivePage.Shown(now.Advanced);
        DrivingPart.Visibility = DrivePage.Shown(part == "Driving"); FeedbackPart.Visibility = DrivePage.Shown(part == "Feedback");
        CameraPart.Visibility = DrivePage.Shown(part == "Camera"); VrPart.Visibility = DrivePage.Shown(part == "Vr"); SimpleNote.Visibility = DrivePage.Shown(!now.Advanced);

        var driving = Shell.Draft.Driving; var can = now.CanChangeControls && Shell.DrivingProblem.Length == 0;
        ShowText(DrivingProblem, Shell.DrivingProblem.Length > 0 ? Shell.DrivingProblem : driving.Enabled ? string.Join("\n", driving.Problems()) : "");
        DrivingEnabled.IsChecked = driving.Enabled; DrivingWarnMissing.IsChecked = driving.WarnMissingDevices;
        SteeringLinearity.Show(driving.SteeringLinearity); ClutchShiftThreshold.Show(driving.ClutchShiftThreshold);
        DrivePage.Fill(DrivingTransmission, transmissions, driving.Transmission);
        var devices = driving.LaunchDevices(driving.DirectLaunchDevice);
        DrivingDirectLaunchDevice.ItemsSource = DrivingDirectLaunchDevice.ItemsSource is List<ContentItem> old && old.SequenceEqual(devices) ? old : devices;
        DrivingDirectLaunchDevice.SelectedItem = devices.First(d => StringComparer.OrdinalIgnoreCase.Equals(d.Id, driving.DirectLaunchDevice));
        foreach (var row in rows) row.Inputs = string.Join(", ", driving.For(row.Action).Select(BindingRow.Name));
        foreach (var control in new System.Windows.Controls.Control[] { DrivingEnabled, DrivingWizard, DrivingXboxPreset, DrivingLiveInput, ChosenBindings, DrivingBindKeyboard, DrivingBindDevice, DrivingSaveProfile, DrivingLoadProfile, DrivingTransmission, DrivingDirectLaunchDevice, DrivingWarnMissing }) control.IsEnabled = can;
        SteeringLinearity.IsEnabled = can; ClutchShiftThreshold.IsEnabled = can && driving.Transmission == "hpattern_clutch";
        ShowChosen(can);

        Mouse.Show(Value.ChaseMouseMode, ChaseMouseMode.IsEnabled);
        var label = RecenterShortcut.Label(Value.RecenterKey, Value.RecenterModifiers);
        RecenterKey.Content = now.CapturingRecenter ? "Press a key…" : label; System.Windows.Automation.AutomationProperties.SetName(RecenterKey, now.CapturingRecenter ? "Press a key" : "Recenter key: " + label);
        RecenterKey.IsEnabled = now.CanChangeControls; RecenterCapture.Visibility = now.CapturingRecenter ? Visibility.Visible : Visibility.Hidden;
        Set(RecenterAbout, $"Sit comfortably, face forward and press {label} in GRID 2. It also works with the launcher closed.");
        Set(RecenterDeviceText, Value.RecenterDevice is { } bound ? DrivingInput.Description(bound) : "Not bound");
        RecenterDevice.IsEnabled = now.Editable; ClearRecenterDevice.IsEnabled = now.Editable && Value.RecenterDevice is not null;
    }

    // --- Bindings -----------------------------------------------------------------------

    private string Action => ((ActionRow)DrivingActions.SelectedItem).Action;
    private void ShowChosen(bool can)
    {
        var bindings = Shell.Draft.Driving.For(Action);
        Set(ChosenAction, Action); ChosenUnbound.Visibility = DrivePage.Shown(bindings.Length == 0);
        DrivingResetAction.IsEnabled = can && bindings.Length > 0;
        // Kept while nothing changed, so that its buttons keep the focus.
        if (ChosenBindings.ItemsSource is not BindingRow[] shown || !shown.Select(r => r.Binding).SequenceEqual(bindings)) ChosenBindings.ItemsSource = bindings.Select(b => new BindingRow(b)).ToArray();
    }
    private void ActionChosen(object sender, SelectionChangedEventArgs e)
    {
        if (Shell is null) return;
        if (DrivingActions.SelectedItem is null) { DrivingActions.SelectedItem = rows[0]; return; } // Ctrl+click clears it.
        Shell.Refresh();
    }
    private void Change(Action<DrivingControls> change) { if (!Showing) Shell.EditDriving(change); }

    private void WizardClick(object sender, RoutedEventArgs e) => Capture(null, false);
    private void KeyClick(object sender, RoutedEventArgs e) => Capture(Action, true);
    private void DeviceClick(object sender, RoutedEventArgs e) => Capture(Action, false);
    private void Capture(string? action, bool keyboard)
    {
        var view = new BindingView(action, keyboard, OpenInput, listenAll: Shell.Draft.Driving.ListenAllDevices);
        Shell.Present(view);
        if (!view.Kept) return;
        Shell.EditDriving(d =>
        {
            d.ListenAllDevices = view.ListenAllDevices;
            foreach (var binding in view.Bindings) d.Assign(binding);
            if (view.Bindings.Count > 0) d.Enabled = true;
        });
    }
    private void XboxClick(object sender, RoutedEventArgs e) => Shell.EditDriving(d => { d.ApplyXboxPreset(); d.Enabled = true; });
    private void LiveClick(object sender, RoutedEventArgs e) => Shell.Present(new LiveInputView(OpenInput, Shell.Draft.Driving.Bindings));
    private void CalibrateClick(object sender, RoutedEventArgs e)
    {
        var view = new CalibrationView(((BindingRow)((Button)sender).Tag).Binding); Shell.Present(view);
        if (view.Applied) Shell.EditDriving(d => d.Assign(view.Binding));
    }
    private void RemoveClick(object sender, RoutedEventArgs e) => Shell.EditDriving(d => d.Bindings.Remove(((BindingRow)((Button)sender).Tag).Binding));
    private void ResetClick(object sender, RoutedEventArgs e) => Shell.EditDriving(d => d.Reset(Action));

    private void TransmissionChosen(object sender, SelectionChangedEventArgs e) { if (DrivingTransmission.SelectedItem is ContentItem item) Change(d => d.Transmission = item.Id); }
    private void DeviceChosen(object sender, SelectionChangedEventArgs e) { if (DrivingDirectLaunchDevice.SelectedItem is ContentItem item) Change(d => d.DirectLaunchDevice = item.Id); }

    // --- Profiles -----------------------------------------------------------------------

    private void SaveProfileClick(object sender, RoutedEventArgs e) => WithFile(true, file =>
    {
        Shell.Draft.Driving.SaveFile(file); Shell.Say($"Profile {System.IO.Path.GetFileNameWithoutExtension(file)} saved.");
    });
    private void LoadProfileClick(object sender, RoutedEventArgs e) => WithFile(false, file =>
    {
        var profile = DrivingControls.LoadFile(file); Shell.Act(() => Shell.Draft.UseProfile(profile));
        Shell.Say($"Profile {System.IO.Path.GetFileNameWithoutExtension(file)} loaded. Save settings or launch to keep it.");
    });
    private void WithFile(bool saving, Action<string> act)
    {
        try { if (ChooseFile(saving) is { } file) act(file); }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { Shell.Say(error.Message); }
    }
    private string? AskFile(bool saving)
    {
        var folder = Shell.DrivingProfiles; if (saving) System.IO.Directory.CreateDirectory(folder);
        const string kind = "Driving bindings (*.json)|*.json";
        Microsoft.Win32.FileDialog dialog = saving
            ? new Microsoft.Win32.SaveFileDialog { Title = "Save driving bindings profile", Filter = kind, DefaultExt = "json", InitialDirectory = folder, FileName = "Driving controls.json" }
            : new Microsoft.Win32.OpenFileDialog { Title = "Load driving bindings profile", Filter = kind, InitialDirectory = folder };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
    }

    // --- Camera and recentering ---------------------------------------------------------

    private void CameraHelpClick(object sender, RoutedEventArgs e) => Shell.Present(new QuestionView("Chase camera", "Chase camera", ChaseCameraPanel.Instructions, []));
    private void RecenterKeyClick(object sender, RoutedEventArgs e) { RecenterKey.Focus(); Shell.CaptureRecenter(true); }
    private void RecenterDeviceClick(object sender, RoutedEventArgs e)
    {
        var view = new BindingView("Recenter", false, OpenInput, recenter: true); Shell.Present(view);
        if (!view.Kept || view.Bindings.FirstOrDefault() is not { } binding) return;
        DeviceRecenter.Validate(binding); Shell.Edit(c => c with { RecenterDevice = binding });
    }
    private void ClearRecenterClick(object sender, RoutedEventArgs e) => Shell.Edit(c => c with { RecenterDevice = null });
}

/// <summary>One action in the list, with everything it is bound to.</summary>
internal sealed class ActionRow(string action, string group) : INotifyPropertyChanged
{
    private string inputs = "";
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Action { get; } = action;
    public string Group { get; } = group;
    public string Inputs { get => inputs; set { if (inputs == value) return; inputs = value; PropertyChanged?.Invoke(this, new(nameof(Inputs))); PropertyChanged?.Invoke(this, new(nameof(InputsTip))); } }
    // The list may be too narrow for them all.
    public string? InputsTip => inputs.Length > 0 ? inputs : null;
    public override string ToString() => Action + ": " + (Inputs.Length > 0 ? Inputs : "game binding");
}

/// <summary>One binding of the chosen action.</summary>
internal sealed class BindingRow(DrivingBinding binding)
{
    public DrivingBinding Binding { get; } = binding;
    public string Input { get; } = Name(binding);
    public string Device => Binding.Device;
    public string DeviceId => Binding.DeviceId;
    public string Range => $"Deadzone {Binding.DeadZone:P0} · full at {Binding.Saturation:P0}";
    public Visibility Analogue => DrivePage.Shown(DrivingInput.IsAxis(Binding));
    // Any device input can be calibrated, as in Classic.
    public Visibility Calibrates => DrivePage.Shown(!Binding.Keyboard);
    public static string Name(DrivingBinding binding)
    {
        if (binding.Keyboard) return KeyCodes.Name(Convert.ToInt32(binding.Input[10..], 16));
        var text = DrivingInput.InputDescription(binding);
        if (binding.Input.StartsWith("xinput_button_", StringComparison.Ordinal)) text = text["button ".Length..] + " button"; else text = text.Replace("dpad", "D-pad");
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}

/// <summary>Keys as Windows numbers them, and the names players know them by.</summary>
internal static class KeyCodes
{
    public static int Of(System.Windows.Input.KeyEventArgs e) => KeyInterop.VirtualKeyFromKey(e.Key switch
    {
        Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, Key.DeadCharProcessed => e.DeadCharProcessedKey, var key => key,
    });
    // As settings store them: 1 Ctrl, 2 Alt, 4 Shift.
    public static int Modifiers(ModifierKeys keys) => (keys.HasFlag(ModifierKeys.Control) ? 1 : 0) | (keys.HasFlag(ModifierKeys.Alt) ? 2 : 0) | (keys.HasFlag(ModifierKeys.Shift) ? 4 : 0);
    // Left and right Shift, Ctrl and Alt as one key each.
    public static int WithoutSide(int key) => key is >= 0xA0 and <= 0xA5 ? 0x10 + (key - 0xA0) / 2 : key;

    public static string Name(int code) => (Keys)code switch
    {
        Keys.LShiftKey => "Left Shift", Keys.RShiftKey => "Right Shift", Keys.LControlKey => "Left Ctrl", Keys.RControlKey => "Right Ctrl", Keys.LMenu => "Left Alt", Keys.RMenu => "Right Alt",
        Keys.Left => "Left arrow", Keys.Right => "Right arrow", Keys.Up => "Up arrow", Keys.Down => "Down arrow",
        Keys.Return => "Enter", Keys.Back => "Backspace", Keys.Prior => "Page Up", Keys.Next => "Page Down", Keys.Capital => "Caps Lock", Keys.Snapshot => "Print Screen", Keys.Scroll => "Scroll Lock", Keys.NumLock => "Num Lock",
        >= Keys.D0 and <= Keys.D9 => ((char)code).ToString(), >= Keys.NumPad0 and <= Keys.NumPad9 => "Num " + (code - (int)Keys.NumPad0),
        Keys.Multiply => "Num *", Keys.Add => "Num +", Keys.Subtract => "Num −", Keys.Divide => "Num /", Keys.Decimal => "Num .",
        // Punctuation is named by what this keyboard layout prints on it.
        >= Keys.Oem1 and <= Keys.Oem102 when Printed(code) is { } text => text,
        var key => key.ToString(),
    };
    private static string? Printed(int code) { var letter = (char)(MapVirtualKey((uint)code, 2) & 0xFFFF); return letter > ' ' ? char.ToUpper(letter).ToString() : null; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint MapVirtualKey(uint code, uint kind);
}

/// <summary>A mouse with the button that has to be held.</summary>
public sealed class MouseButtons : Drawn
{
    private string mode = "";
    private bool on;
    internal void Show(string value, bool enabled) { if ((mode, on) == (value, enabled)) return; (mode, on) = (value, enabled); InvalidateVisual(); }
    protected override Size MeasureOverride(Size s) => new(84, 100);
    protected override void OnRender(System.Windows.Media.DrawingContext dc)
    {
        const double w = 58, h = 92, x = 13, y = 4; var line = new System.Windows.Media.Pen(Colour(on ? "Ink" : "Edge"), 1.5); var held = Colour(on ? "Accent" : "Edge");
        var body = new System.Windows.Media.RectangleGeometry(new(x, y, w, h), w / 2, w / 2);
        dc.DrawGeometry(Colour("Cell"), null, body); dc.PushClip(body);
        if (mode is "left") dc.DrawRectangle(held, null, new(x, y, w / 2, 38)); if (mode is "right") dc.DrawRectangle(held, null, new(x + w / 2, y, w / 2, 38));
        dc.Pop(); dc.DrawGeometry(null, line, body);
        dc.DrawLine(line, new(x, y + 38), new(x + w, y + 38)); dc.DrawLine(line, new(x + w / 2, y), new(x + w / 2, y + 38));
        dc.DrawRoundedRectangle(Colour("Cell"), line, new(x + w / 2 - 4, y + 11, 8, 16), 4, 4);
        if (mode != "always") return;
        // No button: the mouse only moves.
        var move = new System.Windows.Media.Pen(held, 2.5);
        foreach (var side in new[] { -1, 1 }) { double tip = x + w / 2 + side * 17, back = tip - side * 7; dc.DrawLine(move, new(back, y + 54), new(tip, y + 61)); dc.DrawLine(move, new(tip, y + 61), new(back, y + 68)); }
    }
}
