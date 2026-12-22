using System.Runtime.InteropServices;

namespace GRID2VR;

internal enum InputKind { Any, Axis, Button }

// What a binding window listens to: the keyboard, all devices, or one device by its id.
internal sealed record BindingSource(bool Keyboard = false, bool AllDevices = true, string? Device = null, InputKind Kind = InputKind.Any);

// One run of a binding window: the wizard, a single action or the recenter button. It decides which
// input the player means and what to tell them. A window shows it, and passes on keys and time.
internal sealed class BindingRun
{
    private const int LeftCtrl = 0xA2, RightAlt = 0xA5;
    private readonly bool recenter;
    private readonly Dictionary<string, DrivingCapture> captures = [];
    private DrivingCapture? active;
    private DrivingBinding? pendingKey;
    private int held;
    private long heldAt, releaseAt = -1;

    public DrivingWizard Wizard { get; }
    public BindingSource Source { get; set; } = new();
    public string Status { get; private set; } = "";
    // The key that is down now and is bound when it is released.
    public DrivingBinding? Pending => pendingKey;
    // The next step, or the same one again; and the end, whether completed or cancelled.
    public event Action? Began, Ended;
    // Finished batches are kept, also when a later one is cancelled.
    public bool Kept => Wizard.FinishedBatches > 0;

    // action: null runs the wizard.
    public BindingRun(string? action, bool recenter = false)
    {
        this.recenter = recenter;
        Wizard = new(action is null ? DrivingControls.WizardBatches : [new DrivingWizardBatch(action, action, [action])]);
        if (recenter) Source = Source with { Kind = InputKind.Button };
    }

    // Learns the inputs at rest again, so nothing pressed before this counts.
    public void Begin()
    {
        captures.Clear(); active = null; held = 0; pendingKey = null; releaseAt = -1;
        if (Wizard.Done) return;
        if (!Wizard.Asking) Status = Source.Keyboard ? "Ready" : "Waiting for stable rest…";
        Began?.Invoke();
    }
    public void Next(DrivingBinding? binding) { Wizard.Record(binding); if (Wizard.Done) End(); else Begin(); }
    public void Accept() { Wizard.Accept(); Begin(); }
    public void Skip() { Wizard.Skip(); if (Wizard.Done) End(); else Begin(); }
    public void End() { Wizard.Finish(); Ended?.Invoke(); }

    public string Instruction =>
        Wizard.Asking ? $"Bind {Wizard.Batch.Summary} next ({Wizard.Batch.Actions.Length} actions)? Skip batch keeps their current bindings. Finished batches are kept, even if you cancel a later one."
        : recenter ? "Release buttons and hats, wait a moment, then press and release the button or hat direction you want to use for recentering."
        : Source.Keyboard ? "Press and release a key. Escape can be assigned; use Cancel to leave."
        : Wizard.Action is { } action && action.StartsWith("Gear ", StringComparison.Ordinal) && action is not ("Gear Up" or "Gear Down")
            ? "Leave the shifter in neutral, select this gear, then return to neutral. Skip gears your shifter does not have. A separate USB shifter works with all-device detection."
        : "Center steering and release pedals. Keep still for a moment, then move the desired input and return it to rest.";

    // A key went down. False leaves it to the window: Tab always moves between its controls.
    public bool Key(int key, long now)
    {
        if (!Source.Keyboard || Wizard.Action is not { } action) return false;
        // AltGr arrives as Left Ctrl and Right Alt together.
        var altGr = held == LeftCtrl && key == RightAlt && now - heldAt <= 50;
        if (held != 0 && !altGr) return true;
        if (key == 0x09) return false;
        if (DrivingControls.KeyInput(key) is not { } input) { Status = "That key is not supported. Try another."; return true; }
        held = key; heldAt = now; releaseAt = -1;
        pendingKey = new() { Action = action, Device = "Keyboard", DeviceType = "keyboard", DeviceId = "keyboard", Input = input };
        Status = DrivingInput.Description(pendingKey) + " — release to continue."; return true;
    }

    // Windows reports Shift, Ctrl and Alt without their side. The scan code and the extended flag
    // of the key message tell which one it was.
    public static int SideOf(int key, nint details)
    {
        var right = key == 0x10 ? ((details >> 16) & 0xFF) == 0x36 : ((details >> 24) & 1) != 0;
        return key switch { 0x10 => right ? 0xA1 : 0xA0, 0x11 => right ? 0xA3 : LeftCtrl, 0x12 => right ? RightAlt : 0xA4, _ => key };
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    public static bool KeyDown(int key) => GetAsyncKeyState(key) < 0;

    // Reads the inputs; a window calls this about 25 times a second while it has the focus.
    public void Poll(IDrivingInput? input, long now, Func<int, bool> keyDown)
    {
        if (Wizard.Action is not { } action) return;
        if (Source.Keyboard)
        {
            if (held == 0) return;
            if (keyDown(held)) { releaseAt = -1; return; }
            if (releaseAt < 0) releaseAt = now;
            if (now - releaseAt >= 160) Next(pendingKey);
            return;
        }
        if (input is null || input.Devices.Count == 0) { Status = "Connect a device and Refresh, or choose Keyboard."; return; }
        if (!Source.AllDevices && Source.Device is null) { Status = "Select a device, or enable all-device detection."; return; }
        int ready = 0, axesReady = 0, connected = 0;
        foreach (var device in input.Devices)
        {
            if (!Source.AllDevices && Source.Device != device.Id) continue;
            if (!captures.TryGetValue(device.Id, out var capture)) captures[device.Id] = capture = new(device, action) { AxesOnly = Source.Kind == InputKind.Axis, ButtonsOnly = Source.Kind == InputKind.Button };
            var sample = input.Read(device); capture.Update(sample, now);
            if (sample.Connected != 0) ++connected;
            if (ReferenceEquals(active, capture) && sample.Connected == 0) { Begin(); Status = "Device disconnected. Reconnect and Refresh."; return; }
            if (capture.Ready) ++ready;
            if (capture.AxesReady) ++axesReady;
        }
        // Sample every device before choosing a candidate. A deliberate button
        // press must win over unrelated pedal/wheel movement in the same poll.
        active = DrivingCapture.ChooseActive(captures.Values, active);
        if (active is not null)
        {
            Status = DrivingInput.Description(active.Detected) + " — release / return to rest.";
            if (active.Completed is not null) Next(active.Completed);
        }
        else Status = ready > 0 ? Source.Kind == InputKind.Any && axesReady == 0 ? "Buttons / hats ready — keep axes still briefly." : "Ready — move an axis or press a button."
            : connected > 0 ? "Waiting for stable rest…" : "Device disconnected. Reconnect and Refresh.";
    }
}
