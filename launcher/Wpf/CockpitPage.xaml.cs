namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;

/// <summary>What the driver sees from the seat: cockpit view, seat position and the HUD in VR.</summary>
internal sealed partial class CockpitPage : SettingsPage
{
    private ContentItem[] cars = [];
    private string? seat;
    // Tests supply their own devices.
    internal Func<nint, IDrivingInput> OpenInput { get; set; } = window => new DrivingInput(window);

    public CockpitPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        Bind(VrCockpit, c => c.VrCockpit, (c, v) => c with { VrCockpit = v });
        Bind(CockpitExposureLimit, c => c.CockpitExposureLimit, (c, v) => c with { CockpitExposureLimit = v }, now => now.CanAdjustCockpit);
        Bind(CockpitDriver, [new("HeadOnly", "Hide head"), new("HideDriver", "Hide entire driver")], c => c.CockpitDriver, (c, v) => c with { CockpitDriver = v }, now => now.CanAdjustCockpit);
        CockpitTextures.Fill([new("Off", "Original"), new("Replace", "New")]);
        CockpitTextures.Chosen += id => { if (!Showing) owner.ChooseCockpitTextures(id); };
        WheelRotation.Minimum = Choices.MinWheelRotation; WheelRotation.Maximum = Choices.MaxWheelRotation; WheelRotation.Step = Choices.WheelRotationStep; WheelRotation.Jump = 90;
        Bind(MatchWheel, c => c.MatchWheel, (c, v) => c with { MatchWheel = v });
        Bind(WheelRotation, c => c.WheelRotation, (c, v) => c with { WheelRotation = (int)v }, now => now.Editable && Value.MatchWheel);
        Bind(HudDistance, c => (double)c.Graphics.HudDistance, Graphics<double>((g, v) => g with { HudDistance = (decimal)v }));
        Bind(HudSize, c => c.Graphics.HudSize, Graphics<double>((g, v) => g with { HudSize = (int)v }));
        Bind(HudHeight, c => c.Graphics.HudHeight, Graphics<double>((g, v) => g with { HudHeight = (int)v }));
        Bind(HudRight, c => c.Graphics.HudRight, Graphics<double>((g, v) => g with { HudRight = (int)v }));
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
        var driving = Shell.Draft.Driving;
        Set(WheelNote, "Lock to lock, as set in your wheel's driver software." +
            (!Value.MatchWheel || Value.WheelRotation == Choices.MinWheelRotation ? "" : Value.CockpitDriver == "HideDriver" ? " It turns all the way in views that hide the driver."
                : " It turns all the way in Practice and Race. In Normal the driver's hands stop it at 90° each way, unless you choose Hide entire driver.") +
            (Value.MatchWheel && driving.Enabled && driving.SteeringLinearity != 0 ? " Set Wheel steering linearity in Controls to 0 for an exact match." : ""));
        var seats = Shell.Draft.Seats;
        if (!cars.SequenceEqual(Shell.Draft.Cars.Where(c => c.CockpitAvailable))) cars = [.. Shell.Draft.Cars.Where(c => c.CockpitAvailable)];
        seat = LauncherModel.Keep(cars, seat)?.Id;
        DrivePage.Fill(SeatCar, cars, seat);
        var offset = seats.For(seat);
        SeatHeight.Show(offset.Height); SeatForward.Show(offset.Forward); SeatRight.Show(offset.Right);
        InGameSeatAdjustment.IsChecked = seats.InGameSeat; DesktopSeatPosition.IsChecked = seats.ApplyToDesktop; DesktopCockpitFov.Show(seats.DesktopFov);
        foreach (var control in new UIElement[] { CockpitTextures, SeatCar, SeatHeight, SeatForward, SeatRight, InGameSeatAdjustment, DesktopSeatPosition, DesktopCockpitFov, BindPanel }) control.IsEnabled = now.Editable;
        Set(PanelInputs, string.Join(", ", PanelOpener.All(seats.PanelInputs).Select(BindingRow.Describe))); ResetPanel.IsEnabled = now.Editable && seats.PanelInputs.Count > 0;
        ShowText(PanelNote, Shell.PanelShared); Set(HudPanelNote, $"To place it while you look at it, press {Shell.PanelLabel} in the cockpit, then H.");
        ResetSeat.IsEnabled = now.Editable && offset != new SeatOffset();
    }

    private void SeatCarChanged(object sender, SelectionChangedEventArgs e) { if (!Showing && SeatCar.SelectedItem is ContentItem car) { seat = car.Id; Shell.Refresh(); } }
    private void BindPanelClick(object sender, RoutedEventArgs e) => Shell.BindPanel(OpenInput);
    private void ResetPanelClick(object sender, RoutedEventArgs e) => Shell.EditSeats(s => s.PanelInputs.Clear());
    private void ResetClick(object sender, RoutedEventArgs e) { if (seat is not null) Shell.EditSeats(s => s.Set(seat, new())); }
}
