namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

/// <summary>What to drive: launch mode, track, car and race. Shows the draft and sends edits to it.</summary>
internal sealed partial class DrivePage : UserControl
{
    private Shell shell = null!;
    private bool showing;

    public DrivePage()
    {
        showing = true;
        InitializeComponent();
        foreach (var mode in LauncherModel.LaunchModes)
        {
            var item = new RadioButton { Name = "Mode" + mode.Id, Content = mode.Label, Tag = mode.Id, GroupName = "LaunchMode" };
            item.SetResourceReference(StyleProperty, "Segment");
            AutomationProperties.SetHelpText(item, LauncherPresentation.ModeHint(mode.Id));
            item.Checked += (_, _) => { if (!showing) shell.Edit(c => c with { LaunchMode = mode.Id }); };
            LaunchMode.Children.Add(item);
        }
        showing = false;
    }

    internal void Attach(Shell owner) { shell = owner; Custom.Attach(owner); }

    internal void Show(LauncherState now)
    {
        showing = true;
        now = now with { Advanced = false }; // Both views leave out what the launch mode does not use.
        try
        {
            var draft = shell.Draft; var value = draft.Current;
            foreach (RadioButton item in LaunchMode.Children) item.IsChecked = (string)item.Tag == value.LaunchMode;
            LaunchMode.IsEnabled = now.CanChangeSession;
            ModeHint.Text = LauncherPresentation.ModeHint(value.LaunchMode);

            EventPart.Visibility = Shown(now.ShowEvent);
            CustomTracks.IsChecked = value.CustomTracks;
            CustomTracks.IsEnabled = now.Editable && !now.CustomTrackWorking;
            StockTracks.Visibility = Shown(now.ShowStockTracks);
            Fill(PracticeEvent, draft.Events, draft.Event?.Id); Fill(PracticeTrack, [.. draft.Tracks.Select(LayoutOf)], value.Track); Fill(Conditions, draft.Conditions, value.Conditions);
            PracticeEvent.IsEnabled = PracticeTrack.IsEnabled = now.CanChangeEvent;
            Conditions.IsEnabled = now.CanChangeConditions;
            Custom.Visibility = Shown(value.CustomTracks);
            if (value.CustomTracks) Custom.Show(now);
            ShowCars();
            CarSearch.IsEnabled = PracticeCar.IsEnabled = now.CanChangeEvent;

            var race = now.ShowOpponents;
            RacePart.Visibility = Shown(now.ShowEvent || race);
            RaceTitle.Text = race ? "Race" : "Distance";
            FieldPart.Visibility = OpponentCarsPart.Visibility = Shown(race);
            Opponents.Value = value.Opponents; Field.Cars = value.Opponents + 1;
            FieldText.Text = "You and " + Count(value.Opponents, "opponent");
            Fill(OpponentCars, LauncherModel.OpponentCars, value.OpponentCars);
            OpponentHint.Text = LauncherPresentation.OpponentHint(draft.Car, draft.Cars, value.LaunchMode, value.OpponentCars);
            Opponents.IsEnabled = OpponentCars.IsEnabled = now.CanChangeOpponents;
            Field.Opacity = now.CanChangeOpponents ? 1 : .55;
            LapsPart.Visibility = Shown(now.ShowEvent);
            Laps.Value = value.Laps; Laps.IsEnabled = now.CanChangeLaps;
            LapsText.Text = now.PointToPoint ? "" : value.Laps.ToString();
            LapsHint.Text = now.LapsHint;
        }
        finally { showing = false; }
    }

    // The event is chosen beside it, so the track needs only the layout's name.
    private static ContentItem LayoutOf(ContentItem track) => track.Label.IndexOf(" — ", StringComparison.Ordinal) is > 0 and var at ? track with { Label = track.Label[(at + 3)..] } : track;

    // The search only narrows the list. It never changes the chosen car by itself.
    private void ShowCars()
    {
        var draft = shell.Draft;
        var found = LauncherPresentation.FilterCars(draft.Cars, CarSearch.Text);
        var moved = !Equals(PracticeCar.SelectedItem, draft.Car);
        Fill(PracticeCar, found, draft.Current.Car);
        if (moved && PracticeCar.SelectedItem is { } car) PracticeCar.ScrollIntoView(car);
        CarCount.Text = draft.Cars.Length == 0 ? "" : LauncherPresentation.CarCount(found.Length, draft.Cars.Length);
    }

    private void CustomTracksClick(object sender, RoutedEventArgs e) => shell.Edit(c => c with { CustomTracks = CustomTracks.IsChecked == true });
    private void EventChanged(object sender, SelectionChangedEventArgs e) { if (!showing && PracticeEvent.SelectedItem is ContentItem item) shell.Act(() => shell.Draft.SelectEvent(item.Id)); }
    private void TrackChanged(object sender, SelectionChangedEventArgs e) { if (!showing && PracticeTrack.SelectedItem is ContentItem item) shell.Edit(c => c with { Track = item.Id }); }
    private void ConditionsChanged(object sender, SelectionChangedEventArgs e) { if (!showing && Conditions.SelectedItem is ContentItem item) shell.Edit(c => c with { Conditions = item.Id }); }
    private void CarChanged(object sender, SelectionChangedEventArgs e) { if (!showing && PracticeCar.SelectedItem is ContentItem item) shell.Edit(c => c with { Car = item.Id }); }
    private void OpponentCarsChanged(object sender, SelectionChangedEventArgs e) { if (!showing && OpponentCars.SelectedItem is ContentItem item) shell.Edit(c => c with { OpponentCars = item.Id }); }
    private void OpponentsChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!showing) shell.Edit(c => c with { Opponents = (int)Math.Round(e.NewValue) }); }
    private void LapsChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!showing) shell.Edit(c => c with { Laps = (int)Math.Round(e.NewValue) }); }
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (showing) return;
        showing = true;
        try { ShowCars(); } finally { showing = false; }
    }

    // Enter takes the first match, Down moves into the list, Escape clears the search.
    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CarSearch.Text.Length > 0) CarSearch.Clear();
        else if (e.Key == Key.Enter && PracticeCar.Items.Count > 0) PracticeCar.SelectedItem ??= PracticeCar.Items[0];
        else if (e.Key == Key.Down && PracticeCar.Items.Count > 0)
        {
            PracticeCar.SelectedItem ??= PracticeCar.Items[0];
            PracticeCar.UpdateLayout();
            (PracticeCar.ItemContainerGenerator.ContainerFromItem(PracticeCar.SelectedItem) as ListBoxItem)?.Focus();
        }
        else return;
        e.Handled = true;
    }

    internal static Visibility Shown(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    internal static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";

    // Replaces a list only when it changed, so refreshing never closes or scrolls one in use.
    internal static void Fill<T>(Selector box, IReadOnlyList<T> items, Func<T, bool> chosen) where T : class
    {
        if (box.ItemsSource is not IEnumerable<T> old || !old.SequenceEqual(items)) box.ItemsSource = items;
        var item = items.FirstOrDefault(chosen);
        if (!Equals(box.SelectedItem, item)) box.SelectedItem = item;
    }
    internal static void Fill(Selector box, IReadOnlyList<ContentItem> items, string? id) => Fill(box, items, i => i.Id == id);
}
