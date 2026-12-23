namespace GRID2VR;

// What the live view says about each connected controller. Raw axis values intentionally show
// the rest endpoint before any binding calibration.
internal static class DrivingInputMonitor
{
    internal const string MissingHelp = "Reconnect it and refresh. Changing a wheel's compatibility mode may change its identity.";
    internal static string StatusText(int detected, int connected) =>
        detected == 0 ? "No controllers detected. Connect a device, then refresh." : $"Live — {connected} of {detected} detected devices connected";
    internal static string[] AxisNames(DrivingInput.Device device) => device.Xbox
        ? ["Left stick X", "Left stick Y", "Right stick X", "Right stick Y", "Left trigger", "Right trigger", "—", "—"]
        : ["X axis", "Y axis", "Z axis", "X rotation", "Y rotation", "Z rotation", "Slider 0", "Slider 1"];
    // An axis from -1 to 1, or null when the device does not have it now.
    internal static float? AxisValue(DrivingInput.Sample sample, int axis) =>
        sample.Connected != 0 && (sample.Axes & (1u << axis)) != 0 && float.IsFinite(sample.Values[axis]) ? Math.Clamp(sample.Values[axis], -1, 1) : null;
    internal static string AxisText(float value) => value.ToString("+0.0%;−0.0%;0.0%");

    internal static IReadOnlyList<DrivingBinding> MissingDevices(IEnumerable<DrivingBinding> saved, IEnumerable<DrivingInput.Device> detected) =>
        saved.Where(b => !b.Keyboard && !detected.Any(d => string.Equals(d.Id, b.DeviceId, StringComparison.OrdinalIgnoreCase) && string.Equals(d.Product, b.DeviceType, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(b => (b.DeviceId.ToUpperInvariant(), b.DeviceType.ToUpperInvariant())).ToArray();

    internal static string ButtonsText(DrivingInput.Device device, DrivingInput.Sample sample)
    {
        if (sample.Connected == 0) return "Disconnected";
        var pressed = new List<string>();
        for (var i = 0; i < 128; ++i)
            if (sample.Buttons[i] != 0)
            {
                if (device.Xbox)
                {
                    if (i < DrivingControls.XboxButtons.Length && DrivingControls.XboxButtons[i].Length != 0)
                        pressed.Add(DrivingControls.XboxButtons[i].Replace("xinput_", "").Replace('_', ' '));
                }
                else pressed.Add(i.ToString());
            }
        return pressed.Count == 0 ? "None" : string.Join(", ", pressed);
    }

    internal static string HatsText(DrivingInput.Sample sample)
    {
        if (sample.Connected == 0) return "Disconnected";
        return string.Join("   ", Enumerable.Range(0, 4).Select(i => $"{i}: " + (DrivingInput.PovNeutral(sample.Pov[i]) ? "center" : (sample.Pov[i] / 100m).ToString("0.##") + "°")));
    }
}
