namespace GRID2VR;

// What opens the seat and HUD panel in the cockpit, and saves and closes it again: one key, Tab unless
// another is bound, and beside it a button on each controller or wheel. It is GRID2VR's own, so it is
// kept with the seat positions and not with the game's actions, and works without those.
internal static class PanelOpener
{
    public const string Action = "Seat and HUD panel";
    private const int Tab = 0x09;
    public static readonly DrivingBinding Default = new() { Action = Action, Device = "Keyboard", DeviceId = "keyboard", DeviceType = "keyboard", Input = DrivingControls.KeyInput(Tab)! };
    // Left for this by the open panel, which uses the other buttons of an Xbox controller.
    private static readonly string[] padButtons = ["xinput_button_start", "xinput_button_back", "xinput_button_left_stick", "xinput_button_right_stick"];

    // Everything that opens it, the key first.
    public static DrivingBinding[] All(IEnumerable<DrivingBinding> bound)
    {
        var list = bound.OrderBy(b => !b.Keyboard).ToArray();
        return list.Any(b => b.Keyboard) ? list : [Default, .. list];
    }
    // Binding Tab again is the same as binding no key.
    public static List<DrivingBinding> With(IEnumerable<DrivingBinding> bound, DrivingBinding next) =>
        [.. bound.Where(b => !StringComparer.OrdinalIgnoreCase.Equals(b.DeviceId, next.DeviceId)), .. next.Input == Default.Input ? Array.Empty<DrivingBinding>() : [next]];

    // Why an input cannot open the panel, or null when it can. tools/seat_session.py and src/seat_open_input.h refuse the same ones.
    public static string? Problem(DrivingBinding binding)
    {
        if (binding.Keyboard)
            return DrivingInput.KeyOf(binding) switch
            {
                0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5 => "Shift, Ctrl and Alt only work together with other keys. Try another key.",
                0x08 or 0x0D or 0x1B or 0x21 or 0x22 or >= 0x25 and <= 0x28 or 0x48 or 0x6B or 0x6D or 0xBB or 0xBD => "The open panel uses this key itself. Try another.",
                _ => null,
            };
        if (DrivingInput.IsAxis(binding)) return "Only a button or a hat direction can open the panel.";
        return binding.DeviceType == "xinput_pad" && !padButtons.Contains(binding.Input) ? "The open panel uses this button itself. Start, Back and both stick buttons are free." : null;
    }
    public static void Validate(List<DrivingBinding> bound)
    {
        new DrivingControls { Bindings = [.. bound.Select(b => b is null ? null! : b with { Action = "Pause" })] }.Validate(); // As the game's own bindings are checked.
        if (bound.Any(b => b.Action != Action) || bound.Select(Problem).FirstOrDefault(p => p is not null) is not null) throw new IOException("Invalid key or button for the seat and HUD panel.");
    }
    // What else GRID2VR does with the same keys and buttons: that then happens as well.
    public static string[] Shared(IEnumerable<DrivingBinding> bound, DrivingControls driving, Choices choices)
    {
        var all = All(bound); bool also(DrivingBinding? other) => other is not null && all.Any(b => b.Input == other.Input && StringComparer.OrdinalIgnoreCase.Equals(b.DeviceId, other.DeviceId));
        return [.. driving.Enabled ? driving.Bindings.Where(also).Select(d => d.Action).Distinct() : [],
            .. also(choices.RecenterDevice) || choices.RecenterModifiers == 0 && all.Any(b => b.Input == DrivingControls.KeyInput(choices.RecenterKey)) ? ["Recenter"] : Array.Empty<string>()];
    }
}
