using System.Text.Json;

namespace GRID2VR;

internal sealed record CareerRow(ProfileEntry Entry, bool Active)
{
    public string Name => Entry.Info?.Name ?? (Entry.Id == ProfileStore.CurrentCareer ? "Current game career" : "Unavailable profile");
    public override string ToString() => Name + (Active ? " — Active" : "");
}

// The careers a launcher window lists, what it says about them and what can be done with each.
// Career selection is immediate and independent of graphics/control preferences.
internal sealed class CareerList(ProfileStore store)
{
    public const string NameRule = "1–24 letters (A–Z) or numbers (0–9). No spaces or symbols.";
    public ProfileStore Store => store;
    public IReadOnlyList<CareerRow> Rows { get; private set; } = [];
    public string Used { get; private set; } = "Used for all launches: Current game career";
    public string Message { get; private set; } = "";

    public string[] About => store.ManagedProfilesSupported
        ? ["Graphics settings and launcher controls are shared. Each new profile has separate career saves. Your current Steam career stays available.",
           "Fresh careers need initial setup in Normal mode. Managed careers stay on this PC; they do not sync to Steam Cloud."]
        : [store.HasCompletedCareer() ? "Create a completed career here and choose it in GRID 2 under Load Saved Data." : ProfileStore.StandaloneCareerMessage];

    public bool CanCreate => store.ManagedProfilesSupported || store.HasCompletedCareer();
    public static bool CanUse(CareerRow? row) => row != null && (row.Entry.Info != null || row.Entry.Id == ProfileStore.CurrentCareer) && !row.Active;
    public bool CanDelete(CareerRow? row) => store.ManagedProfilesSupported && row?.Entry.Info != null && !row.Active && row.Entry.Id != ProfileStore.CurrentCareer;

    public (string Name, string Status, string Saved, string Files) Details(CareerRow? row)
    {
        var info = row?.Entry.Info;
        return (info?.Name ?? "", info?.Status ?? row?.Entry.Error ?? "",
            !store.ManagedProfilesSupported ? "Managed by the game" : info?.LastSavedUtc?.ToLocalTime().ToString("g") ?? "Not saved yet",
            !store.ManagedProfilesSupported ? "Managed by the game" : info == null ? "" : $"{info.FileCount} {(info.FileCount == 1 ? "file" : "files")} · {info.Bytes / 1024.0:N1} KiB");
    }

    // Reads the careers again and returns the row to highlight.
    public CareerRow? Reload(string? highlighted)
    {
        try
        {
            string? selected = null, selectionError = null;
            try { selected = store.SelectedId(); }
            catch (Exception error) when (Expected(error)) { selectionError = error.Message; }
            Rows = [.. store.List().Select(entry => new CareerRow(entry, entry.Id == selected))];
            var active = Rows.FirstOrDefault(r => r.Active)?.Entry;
            Used = "Used for all launches: " + (active?.Info?.Name ?? "Unavailable profile");
            Message = selectionError ?? active?.Error ?? "Profile changes apply immediately to the next launch.";
        }
        catch (Exception error) when (Expected(error)) { Used = "Profile selection unavailable"; Message = error.Message; Rows = []; }
        return Rows.FirstOrDefault(r => r.Entry.Id == highlighted) ?? Rows.FirstOrDefault(r => r.Active) ?? Rows.FirstOrDefault();
    }

    public bool Use(CareerRow row) => Change(() => store.Select(row.Entry.Id));
    public bool Delete(CareerRow row) => Change(() => store.Delete(row.Entry.Id));
    // Null once the career exists; otherwise why it could not be created.
    public string? Create(string name, CareerStart start)
    {
        try { store.Create(name, start); return null; }
        catch (Exception error) when (Expected(error) || error is InvalidDataException) { return error.Message; }
    }

    private bool Change(Action action)
    {
        try { action(); return true; }
        catch (Exception error) when (Expected(error)) { Message = error.Message; return false; }
    }
    private static bool Expected(Exception error) => error is IOException or ArgumentException or UnauthorizedAccessException or JsonException;

    // What a new career starts from, and what that means.
    public IReadOnlyList<(CareerStart Start, string Label, string About)> Starts
    {
        get
        {
            const string separate = "Creates a separate career and selects it. Start Normal mode to initialize a fresh career. Your existing saves are not changed.";
            var starts = new List<(CareerStart, string, string)>();
            if (store.ManagedProfilesSupported) starts.AddRange([(CareerStart.Fresh, "Fresh career", separate), (CareerStart.CopyCurrent, "Copy current game career", separate)]);
            if (store.HasCompletedCareer()) starts.Add((CareerStart.Completed, "100% career", store.ManagedProfilesSupported
                ? "Uses your normal GRID 2 save to create a separate, named career with all five seasons completed."
                : "Adds a separate career with all five seasons completed. Choose its name under Load Saved Data in GRID 2."));
            return starts;
        }
    }
}
