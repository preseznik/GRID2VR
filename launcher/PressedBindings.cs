namespace GRID2VR;

// Which bindings are pressed right now, and how far. It only reads: nothing is bound or sent.
internal sealed class PressedBindings
{
    private readonly Dictionary<string, (DrivingInput.Sample First, uint Moved)> devices = new(StringComparer.OrdinalIgnoreCase);

    // For devices that were just opened.
    public void Reset() => devices.Clear();

    // 0 to 1 for every binding; null when its device is not connected or cannot be read.
    public Dictionary<DrivingBinding, double?> Read(IDrivingInput? input, IEnumerable<DrivingBinding> bindings, Func<int, bool> keyDown)
    {
        var samples = new Dictionary<string, DrivingInput.Sample>(StringComparer.OrdinalIgnoreCase); var levels = new Dictionary<DrivingBinding, double?>();
        foreach (var device in input?.Devices ?? [])
        {
            var sample = input!.Read(device); if (sample.Connected == 0) { devices.Remove(device.Id); continue; }
            samples[device.Id] = sample; if (!devices.TryGetValue(device.Id, out var seen)) seen = (sample, 0);
            for (var i = 0; i < 8; ++i) if (Math.Abs(sample.Values[i] - seen.First.Values[i]) > .02f) seen.Moved |= 1u << i;
            devices[device.Id] = seen;
        }
        foreach (var binding in bindings)
        {
            if (binding.Keyboard) { levels[binding] = keyDown(DrivingInput.KeyOf(binding)) ? 1 : 0; continue; }
            if (!samples.TryGetValue(binding.DeviceId, out var sample)) { levels[binding] = null; continue; }
            // Many pedals report the middle until they are first moved, which would look half pressed.
            var axis = DrivingInput.AxisOf(binding); levels[binding] = axis >= 0 && (devices[binding.DeviceId].Moved & 1u << axis) == 0 ? 0 : DrivingInput.Level(binding, sample);
        }
        return levels;
    }

    // A stick or wheel is rarely exactly centred, and a pedal rarely fully released.
    public static bool Lit(DrivingBinding binding, double? level) => level > (DrivingInput.AxisOf(binding) is var axis && axis < 0 ? 0 : binding.DeviceType == "xinput_pad" && axis < 4 ? .25 : .1);
}
