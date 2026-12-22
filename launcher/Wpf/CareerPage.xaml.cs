namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

/// <summary>The careers on this PC. Choosing, creating and deleting apply at once.</summary>
internal sealed partial class CareerPage : SettingsPage
{
    private readonly CareerList? careers;
    private readonly string problem = "";
    private bool idle;

    public CareerPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        try { careers = new(owner.OpenProfiles()); }
        catch (Exception error) { problem = error.Message; return; }
        ContentItem[] starts = [.. careers.Starts.Select(s => new ContentItem(s.Start.ToString(), s.Label))];
        StartFrom.ItemsSource = starts; StartFrom.SelectedItem = starts.FirstOrDefault();
        CareerAbout.Text = string.Join("\n", careers.About);
    }

    public override void Opened() => Reload();

    private void Reload()
    {
        if (careers is null) return;
        var highlighted = careers.Reload((CareerProfiles.SelectedItem as CareerRow)?.Entry.Id);
        CareerProfiles.ItemsSource = careers.Rows; CareerProfiles.SelectedItem = highlighted;
        ShowCareer();
    }

    protected override void Draw(LauncherState now) { idle = now.Idle; ShowCareer(); }

    private void ShowCareer()
    {
        Set(CareerUsed, careers?.Used ?? "Careers are unavailable"); Set(CareerMessage, careers?.Message ?? problem);
        NewCareer.Visibility = DrivePage.Shown(careers is { CanCreate: true });
        if (careers is null) { UseProfile.IsEnabled = DeleteProfile.IsEnabled = RefreshProfiles.IsEnabled = false; return; }
        var row = CareerProfiles.SelectedItem as CareerRow; var (_, status, saved, files) = careers.Details(row);
        Set(CareerStatus, status); Set(CareerSaved, saved); Set(CareerFiles, files);
        UseProfile.IsEnabled = idle && CareerList.CanUse(row); DeleteProfile.IsEnabled = idle && careers.CanDelete(row);
        ProfileName.IsEnabled = StartFrom.IsEnabled = idle;
        CreateProfile.IsEnabled = idle && ProfileStore.IsValidNewName(ProfileName.Text) && StartFrom.SelectedItem is not null;
    }

    private void CareerChosen(object sender, SelectionChangedEventArgs e) { if (!Showing) ShowCareer(); }
    private void RefreshClick(object sender, RoutedEventArgs e) => Reload();
    private void UseClick(object sender, RoutedEventArgs e) { if (CareerProfiles.SelectedItem is CareerRow row) After(careers!.Use(row)); }
    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (CareerProfiles.SelectedItem is not CareerRow { Entry.Info: { } info } row) return;
        if (Shell.Ask("Delete career", $"Delete {info.Name} and its career saves?", "This cannot be undone.", "Delete")) After(careers!.Delete(row));
    }
    private void After(bool changed) { if (changed) Reload(); else ShowCareer(); }

    private void NameChanged(object sender, TextChangedEventArgs e) => ShowCareer();
    private void NameKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && CreateProfile.IsEnabled) { e.Handled = true; Create(); } }
    private void StartChosen(object sender, SelectionChangedEventArgs e) => Set(StartAbout, careers?.Starts.FirstOrDefault(s => s.Start.ToString() == (StartFrom.SelectedItem as ContentItem)?.Id).About ?? "");
    private void CreateClick(object sender, RoutedEventArgs e) => Create();
    private void Create()
    {
        var name = ProfileName.Text; var start = Enum.Parse<CareerStart>(((ContentItem)StartFrom.SelectedItem).Id);
        if (careers!.Create(name, start) is { } failure) { Shell.Say(failure); return; }
        ProfileName.Clear(); CareerProfiles.SelectedItem = null; Reload();
        Shell.Say($"Career {name} created.");
    }
}
