using System.Text.Json;
using System.Text.RegularExpressions;

namespace GRID2VR;

internal sealed record SeatOffset(int Height = 0, int Forward = 0, int Right = 0)
{
    public void Validate()
    {
        if (new[] { Height, Forward, Right }.Any(v => v is < -50 or > 50))
            throw new IOException("Seat adjustments must be within 50 cm of the original cockpit.");
    }
}
internal sealed class SeatAlignment
{
    public int Version { get; set; } = 1;
    public bool ApplyToDesktop { get; set; }
    public int DesktopFov { get; set; }
    public bool InGameSeat { get; set; } = true;
    // What opens the panel in the game besides Tab, see PanelOpener.
    public List<DrivingBinding> PanelInputs { get; set; } = [];
    public Dictionary<string, SeatOffset> Cars { get; set; } = new(StringComparer.Ordinal);
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public void Validate()
    {
        if (Version != 1 || Cars is null || Cars.Count > 96) throw new IOException("Invalid cockpit alignments.");
        if (DesktopFov is < -30 or > 30) throw new IOException("Desktop field of view must be within 30 degrees of the car's original view.");
        PanelOpener.Validate(PanelInputs ??= []);
        foreach (var (car, offset) in Cars)
        {
            if (!Regex.IsMatch(car, @"\A[a-z0-9]{3}\z") || offset is null) throw new IOException("Invalid cockpit car.");
            offset.Validate();
        }
    }
    public SeatAlignment Copy() => new() { Version = Version, ApplyToDesktop = ApplyToDesktop, DesktopFov = DesktopFov, InGameSeat = InGameSeat, PanelInputs = [.. PanelInputs], Cars = new(Cars, StringComparer.Ordinal) };
    public bool Same(SeatAlignment other) => ApplyToDesktop == other.ApplyToDesktop && DesktopFov == other.DesktopFov && InGameSeat == other.InGameSeat && PanelInputs.SequenceEqual(other.PanelInputs) &&
        Cars.Count == other.Cars.Count && Cars.All(c => other.Cars.TryGetValue(c.Key, out var offset) && offset == c.Value);
    // The car's original position is stored as no entry at all.
    public SeatOffset For(string? car) => car is not null && Cars.TryGetValue(car, out var offset) ? offset : new();
    public void Set(string car, SeatOffset value) { if (value == new SeatOffset()) Cars.Remove(car); else Cars[car] = value; }
    public static SeatAlignment Load(string root)
    {
        var path = Path.Combine(AppPaths.Data(root), "seat-positions.json");
        if (!File.Exists(path)) return new();
        if (new FileInfo(path).Length > 32768) throw new IOException("Seat settings exceed their size limit.");
        var result = JsonSerializer.Deserialize<SeatAlignment>(File.ReadAllText(path), Json) ?? throw new IOException("Invalid seat settings.");
        result.Validate(); return result;
    }
    public void Save(string root)
    {
        Validate();
        var path = Path.Combine(AppPaths.Data(root), "seat-positions.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this, Json)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
