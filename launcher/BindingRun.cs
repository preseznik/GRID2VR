using System.Runtime.InteropServices;

namespace GRID2VR;

internal enum InputKind { Any, Axis, Button }

// What a binding window listens to: the keyboard, all devices, or one device by its id. With Auto keys
// count beside all devices, without choosing the keyboard first.
internal sealed record BindingSource(bool Keyboard = false, bool AllDevices = true, string? Device = null, InputKind Kind = InputKind.Any, bool Auto = false);

// One run of a binding window: the wizard, a single action, the recenter button or what opens the seat panel. It decides which
// input the player means and what to tell them. A window shows it, and passes on keys and time.
internal sealed class BindingRun
{
    private const int LeftCtrl = 0xA2, RightAlt = 0xA5;
    private readonly bool recenter;
    private readonly Func<DrivingBinding, string?>? refuse;
    private readonly Dictionary<string, DrivingCapture> captures = [];
    private DrivingCapture? active;
    private DrivingBinding? pendingKey;
    private int held;
    private long heldAt, releaseAt = -1, saidUntil; // The last: a message stays long enough to be read.

    public DrivingWizard Wizard { get; }
    public BindingSource Source { get; set; } = new();
    public bool TakesKeys => Source.Keyboard || Source is { Auto: true, AllDevices: true, Kind: not InputKind.Axis } && !recenter;
    public string Status { get; private set; } = "";
    // The key that is down now and is bound when it is released.
    public DrivingBinding? Pending => pendingKey;
    // What is pressed or moved now, and is bound once it is let go.
    public DrivingBinding? Detected => pendingKey ?? (active?.Detected is { } found && refuse?.Invoke(found) is null ? found : null);
    // What the step before was bound to, so that a wrong one is noticed; null when it was skipped.
    public DrivingBinding? Last { get; private set; }
    // The next step, or the same one again; and the end, whether completed or cancelled.
    public event Action? Began, Ended;
    // Finished batches are kept, also when a later one is cancelled.
    public bool Kept => Wizard.FinishedBatches > 0;

    // action: null runs the wizard. refuse: why an input cannot be used here, or null; only keys, buttons and hats are then offered.
    public BindingRun(string? action, bool recenter = false, Func<DrivingBinding, string?>? refuse = null)
    {
        this.recenter = recenter; this.refuse = refuse;
        Wizard = new(action is null ? DrivingControls.WizardBatches : [new DrivingWizardBatch(action, action, [action])]);
        if (recenter || refuse is not null) Source = Source with { Kind = InputKind.Button };
    }

    // Learns the inputs at rest again, so nothing pressed before this counts.
    public void Begin()
    {
        captures.Clear(); active = null; held = 0; pendingKey = null; releaseAt = -1;
        if (Wizard.Done) return;
        if (!Wizard.Asking) Status = Source.Keyboard ? "Ready" : Source.Auto ? Waiting : "Waiting for stable rest…";
        Began?.Invoke();
    }
    public void Next(DrivingBinding? binding) { Last = binding; Wizard.Record(binding); if (Wizard.Done) End(); else Begin(); }
    // The action before this one once more.
    public void Back() { Last = null; Wizard.Back(); Begin(); }
    public void Accept() { Last = null; Wizard.Accept(); Begin(); }
    public void Skip() { Wizard.Skip(); if (Wizard.Done) End(); else Begin(); }
    public void End() { Wizard.Finish(); Ended?.Invoke(); }

    public string Instruction =>
        Wizard.Asking ? $"Bind {Wizard.Batch.Summary} next ({Wizard.Batch.Actions.Length} actions)? Skip batch keeps their current bindings. Finished batches are kept, even if you cancel a later one."
        : recenter ? "Release buttons and hats, wait a moment, then press and release the button or hat direction you want to use for recentering."
        : Source.Auto && !Shifting ? Source.Kind == InputKind.Axis ? "Move the pedal, stick or wheel, then let it return." : Source.Kind == InputKind.Button ? $"Press a {Pressable}, then let go."
            : Wizard.Action is "Steer Left" or "Steer Right" ? $"Turn the wheel or push the stick {(Wizard.Action == "Steer Left" ? "left" : "right")} and let it return, or press a {Pressable}." : $"Press a {Pressable}, or move a pedal, stick or lever, then let go."
        : Source.Keyboard ? "Press and release a key. Escape can be assigned; use Cancel to leave."
        : Shifting ? "Leave the shifter in neutral, select this gear, then return to neutral. Skip gears your shifter does not have." + (Source.Auto ? "" : " A separate USB shifter works with all-device detection.")
        : "Center steering and release pedals. Keep still for a moment, then move the desired input and return it to rest.";

    private bool Shifting => Wizard.Action is { } action && action.StartsWith("Gear ", StringComparison.Ordinal) && action is not ("Gear Up" or "Gear Down");
    private string Pressable => TakesKeys ? "key or button" : "button";
    private string Waiting => Source.Kind == InputKind.Axis ? "Keep everything still for a moment…" : Source.Kind == InputKind.Any ? $"Press a {Pressable}. Pedals, sticks and the wheel are ready in a moment…" : TakesKeys ? "Press a key or button." : "Release all buttons for a moment…";

    // A key went down. False leaves it to the window: Tab always moves between its controls.
    public bool Key(int key, long now)
    {
        if (!TakesKeys || Wizard.Action is not { } action) return false;
        if (Source.Auto)
        {
            // Some wheels and shifters also send a key for a button. The button is what the player pressed.
            if (active?.Detected is { } pressed && !DrivingInput.IsAxis(pressed)) return true;
            // Alt+F4 still closes the window and Shift+Tab still goes back.
            if (held is 0xA4 or RightAlt && key == 0x73 || held is 0xA0 or 0xA1 && key == 0x09) { held = 0; pendingKey = null; return false; }
        }
        // AltGr arrives as Left Ctrl and Right Alt together.
        var altGr = held == LeftCtrl && key == RightAlt && now - heldAt <= 50;
        if (held != 0 && !altGr) return true;
        if (key == 0x09) return false;
        if (DrivingControls.KeyInput(key) is not { } input) { Status = "That key is not supported. Try another."; saidUntil = now + 2000; return true; }
        var typed = new DrivingBinding { Action = action, Device = "Keyboard", DeviceType = "keyboard", DeviceId = "keyboard", Input = input };
        if (refuse?.Invoke(typed) is { } reason) { Status = reason; saidUntil = now + 3000; return true; }
        held = key; heldAt = now; releaseAt = -1; pendingKey = typed;
        Status = DrivingInput.Description(pendingKey) + " — release to continue."; return true;
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    public static bool KeyDown(int key) => GetAsyncKeyState(key) < 0;

    // Reads the inputs; a window calls this about 25 times a second while it has the focus.
    public void Poll(IDrivingInput? input, long now, Func<int, bool> keyDown)
    {
        if (Wizard.Action is not { } action) return;
        if (Source.Keyboard) { PollKey(now, keyDown); return; }
        if (Source.Auto && (input is null || input.Devices.Count == 0))
        {
            if (held != 0) PollKey(now, keyDown); else if (now >= saidUntil) Status = TakesKeys ? "Press a key." : "Connect a device.";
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
            if (ReferenceEquals(active, capture) && sample.Connected == 0) { Begin(); Status = Source.Auto ? "The device was disconnected." : "Device disconnected. Reconnect and Refresh."; saidUntil = now + 2000; return; }
            if (capture.Ready) ++ready;
            if (capture.AxesReady) ++axesReady;
        }
        // Sample every device before choosing a candidate. A deliberate button
        // press must win over unrelated pedal/wheel movement in the same poll.
        active = DrivingCapture.ChooseActive(captures.Values, active);
        if (held != 0)
        {
            // A key is as deliberate as a button, so an axis that moves along does not replace it.
            if (active?.Detected is not { } pressed || DrivingInput.IsAxis(pressed)) { active = null; PollKey(now, keyDown); return; }
            held = 0; pendingKey = null;
        }
        if (active is not null)
        {
            if (active.Detected is { } found && refuse?.Invoke(found) is { } reason) { if (active.Completed is not null) Begin(); Status = reason; saidUntil = now + 3000; return; }
            Status = DrivingInput.Description(active.Detected) + " — release / return to rest.";
            if (active.Completed is not null) Next(active.Completed);
        }
        else if (Source.Auto) { if (now >= saidUntil) Status = connected == 0 ? TakesKeys ? "Press a key." : "Connect a device." : axesReady > 0 || ready > 0 && Source.Kind == InputKind.Button ? "Ready." : Waiting; }
        else Status = ready > 0 ? Source.Kind == InputKind.Any && axesReady == 0 ? "Buttons / hats ready — keep axes still briefly." : "Ready — move an axis or press a button."
            : connected > 0 ? "Waiting for stable rest…" : "Device disconnected. Reconnect and Refresh.";
    }
    private void PollKey(long now, Func<int, bool> keyDown)
    {
        if (held == 0) return;
        if (keyDown(held)) { releaseAt = -1; return; }
        if (releaseAt < 0) releaseAt = now;
        if (now - releaseAt >= 160) Next(pendingKey);
    }
}
