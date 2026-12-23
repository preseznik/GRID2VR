namespace GRID2VR;

// The settings the launcher window is editing, beside the ones in the settings file. The car,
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

    // Seat positions have their own file, which the seat panel in the game also writes.
    public SeatAlignment SavedSeats { get; private set; } = new();
    public SeatAlignment Seats { get; private set; } = new();
    // Driving bindings are in their own file as well. A launch corrects it when Windows gave a controller a new identity.
    public DrivingControls SavedDriving { get; private set; } = new();
    public DrivingControls Driving { get; private set; } = new();
    // The graphics before the last preset, until another graphics setting is edited.
    public GraphicsOptions? GraphicsUndo { get; private set; }

    // Settings are records of plain values, so this compares every one of them.
    public bool Unsaved => Current != Saved || SeatsUnsaved || DrivingUnsaved;
    public bool SeatsUnsaved => !Seats.Same(SavedSeats);
    public bool DrivingUnsaved => !Driving.Same(SavedDriving);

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
    public void Load(Choices saved) { Saved = saved; Current = Fit(saved); GraphicsUndo = null; Changed?.Invoke(); }
    public void LoadSeats(SeatAlignment saved) { SavedSeats = saved; Seats = saved.Copy(); Changed?.Invoke(); }
    // The panel in the game can also place the HUD. Only what it changed is taken over; other edits stay.
    public void LoadHud(GraphicsOptions saved)
    {
        static (decimal, int, int, int) Hud(GraphicsOptions g) => (g.HudDistance, g.HudSize, g.HudHeight, g.HudRight);
        if (Hud(saved) == Hud(Saved.Graphics)) return;
        Choices Take(Choices c) => c with { Graphics = c.Graphics with { HudDistance = saved.HudDistance, HudSize = saved.HudSize, HudHeight = saved.HudHeight, HudRight = saved.HudRight } };
        Saved = Take(Saved); Current = Take(Current); GraphicsUndo = null; Changed?.Invoke();
    }
    public void LoadDriving(DrivingControls saved) { SavedDriving = saved; Driving = saved.Copy(); Changed?.Invoke(); }

    // The settings file now holds the edits.
    public void MarkSaved(Choices saved) { Saved = saved; Changed?.Invoke(); }
    public void MarkSeatsSaved() { SavedSeats = Seats.Copy(); Changed?.Invoke(); }
    public void MarkDrivingSaved() { SavedDriving = Driving.Copy(); Changed?.Invoke(); }

    public void Edit(Func<Choices, Choices> change)
    {
        var next = Fit(change(Current));
        if (next == Current) return;
        // An old whole-selection snapshot must never discard later manual edits.
        if (next.Graphics != Current.Graphics) GraphicsUndo = null;
        Current = next; Changed?.Invoke();
    }

    public void EditSeats(Action<SeatAlignment> change) { change(Seats); Changed?.Invoke(); }
    public void EditDriving(Action<DrivingControls> change) { change(Driving); Changed?.Invoke(); }
    // A profile replaces everything but this PC's choice about the missing-controller warning.
    public void UseProfile(DrivingControls profile) { profile.WarnMissingDevices = Driving.WarnMissingDevices; Driving = profile; Changed?.Invoke(); }

    // A preset changes many settings at once, so it can be undone. True when it changed anything.
    public bool ApplyPreset(Func<GraphicsOptions, GraphicsOptions> preset)
    {
        var previous = Current.Graphics; var undo = GraphicsUndo;
        Edit(c => c with { Graphics = preset(previous) });
        var changed = Current.Graphics != previous;
        GraphicsUndo = changed ? previous : undo;
        Changed?.Invoke();
        return changed;
    }
    public void UndoPreset() { if (GraphicsUndo is { } previous) Edit(c => c with { Graphics = previous }); }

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
