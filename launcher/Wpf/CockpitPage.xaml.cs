namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;

/// <summary>What the driver sees from the seat: cockpit view, seat position and the HUD in VR.</summary>
internal sealed partial class CockpitPage : SettingsPage
{
    private ContentItem[] cars = [];
    private string? seat;

    public CockpitPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        Bind(VrCockpit, c => c.VrCockpit, (c, v) => c with { VrCockpit = v });
        Bind(CockpitExposureLimit, c => c.CockpitExposureLimit, (c, v) => c with { CockpitExposureLimit = v }, now => now.CanAdjustCockpit);
        Bind(CockpitDriver, [new("HeadOnly", "Hide head"), new("HideDriver", "Hide entire driver")], c => c.CockpitDriver, (c, v) => c with { CockpitDriver = v }, now => now.CanAdjustCockpit);
        CockpitTextures.Fill([new("Off", "Original"), new("Replace", "New")]);
        CockpitTextures.Chosen += id => { if (!Showing) owner.ChooseCockpitTextures(id); };
        Bind(HudDistance, c => (double)c.Graphics.HudDistance, Graphics<double>((g, v) => g with { HudDistance = (decimal)v }));
        Bind(HudFollowView, c => c.Graphics.HudFollowView, Graphics<bool>((g, v) => g with { HudFollowView = v }));

        foreach (var slider in new[] { SeatHeight, SeatForward, SeatRight })
            slider.Moved += _ => { if (!Showing && seat is not null) owner.EditSeats(s => s.Set(seat, new((int)SeatHeight.Slider.Value, (int)SeatForward.Slider.Value, (int)SeatRight.Slider.Value))); };
        InGameSeatAdjustment.Ticked += value => { if (!Showing) owner.EditSeats(s => s.InGameSeat = value); };
        DesktopSeatPosition.Ticked += value => { if (!Showing) owner.EditSeats(s => s.ApplyToDesktop = value); };
        DesktopCockpitFov.Moved += value => { if (!Showing) owner.EditSeats(s => s.DesktopFov = (int)value); };
    }

    // The car chosen to drive is the one most likely to be adjusted.
    public override void Opened() { if (Shell.Draft.Car is { CockpitAvailable: true } car) seat = car.Id; }

    protected override void Draw(LauncherState now)
    {
        CockpitTextures.Show(Value.CockpitTextures);
        var seats = Shell.Draft.Seats;
        if (!cars.SequenceEqual(Shell.Draft.Cars.Where(c => c.CockpitAvailable))) cars = [.. Shell.Draft.Cars.Where(c => c.CockpitAvailable)];
        seat = LauncherModel.Keep(cars, seat)?.Id;
        DrivePage.Fill(SeatCar, cars, seat);
        var offset = seats.For(seat);
        SeatHeight.Show(offset.Height); SeatForward.Show(offset.Forward); SeatRight.Show(offset.Right);
        InGameSeatAdjustment.IsChecked = seats.InGameSeat; DesktopSeatPosition.IsChecked = seats.ApplyToDesktop; DesktopCockpitFov.Show(seats.DesktopFov);
        foreach (var control in new UIElement[] { CockpitTextures, SeatCar, SeatHeight, SeatForward, SeatRight, InGameSeatAdjustment, DesktopSeatPosition, DesktopCockpitFov }) control.IsEnabled = now.Editable;
        ResetSeat.IsEnabled = now.Editable && offset != new SeatOffset();
    }

    private void SeatCarChanged(object sender, SelectionChangedEventArgs e) { if (!Showing && SeatCar.SelectedItem is ContentItem car) { seat = car.Id; Shell.Refresh(); } }
    private void ResetClick(object sender, RoutedEventArgs e) { if (seat is not null) Shell.EditSeats(s => s.Set(seat, new())); }
}
