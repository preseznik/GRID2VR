namespace GRID2VR;

// The settings a launcher window is editing, beside the ones in the settings file. The car,
// track and conditions always come from the installed content; everything else is kept as
// saved until it is edited, including settings the window does not show.
internal sealed class LauncherDraft
{
    public ContentItem[] Cars { get; private set; } = [];
    public ContentItem[] Routes { get; private set; } = [];
    public ContentItem[] Events { get; private set; } = [];
    public Choices Saved { get; private set; } = new();
    public Choices Current { get; private set; } = new();
    public event Action? Changed;

    // Settings are records of plain values, so this compares every one of them.
    public bool Unsaved => Current != Saved;

    public ContentItem? Car => Cars.FirstOrDefault(c => c.Id == Current.Car);
    public ContentItem? Track => Routes.FirstOrDefault(t => t.Id == Current.Track);
    public ContentItem? Event => LauncherModel.EventOf(Events, Current.Track);
    public ContentItem[] Tracks => LauncherModel.TracksIn(Routes, Event?.Id);
    public ContentItem[] Conditions => LauncherModel.Conditions(Track?.Id);
    public bool Selected => Car is not null && Track is not null;

    public void SetContent(ContentItem[] cars, IEnumerable<ContentItem> tracks)
    {
        Cars = cars; Routes = LauncherModel.StockRoutes(tracks); Events = LauncherModel.Events(Routes);
        Load(Saved);
    }

    // The settings file as it is now; drops unsaved edits.
    public void Load(Choices saved) { Saved = saved; Current = Fit(saved); Changed?.Invoke(); }

    // The settings file now holds the edits.
    public void MarkSaved(Choices saved) { Saved = saved; Changed?.Invoke(); }

    public void Edit(Func<Choices, Choices> change)
    {
        var next = Fit(change(Current));
        if (next == Current) return;
        Current = next; Changed?.Invoke();
    }

    public void SelectEvent(string id) =>
        Edit(c => LauncherModel.Keep(LauncherModel.TracksIn(Routes, id), c.Track) is { } track ? c with { Track = track.Id } : c);

    private Choices Fit(Choices value)
    {
        if (LauncherModel.Keep(Cars, value.Car) is { } car) value = value with { Car = car.Id };
        if (LauncherModel.Keep(LauncherModel.TracksIn(Routes, LauncherModel.EventOf(Events, value.Track)?.Id), value.Track) is { } track)
            value = value with { Track = track.Id, Conditions = LauncherModel.Keep(LauncherModel.Conditions(track.Id), value.Conditions)?.Id ?? TrackNames.Day };
        return value;
    }
}
