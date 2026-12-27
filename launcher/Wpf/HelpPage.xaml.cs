namespace GRID2VR.Wpf;

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

/// <summary>The instructions, one topic per page of the launcher, and the version with its updates.</summary>
internal sealed partial class HelpPage : SettingsPage
{
    internal const string About = "About";
    private static readonly ContentItem[] topics = [.. HelpTopics.For("").Select(t => new ContentItem(t.Id, t.Title)), new(About, "About GRID2VR")];
    private string topic = "Drive", drawn = "";

    public HelpPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        HelpTopic.ItemsSource = TopicPicker.ItemsSource = topics;
        BuildVersion.Text = $"Version {GRID2VR.Updates.CurrentVersion} — {BuildInfo.Channel}\nBuild: {BuildInfo.Revision} — {BuildInfo.Built}";
        Updates.Attach(owner);
    }

    // section: the heading to begin at.
    internal void Select(string id, string section = "")
    {
        topic = topics.Any(t => t.Id == id) ? id : "Drive"; Shell.Refresh();
        if (topic == About) { _ = Shell.Updating.Start(forceCheck: true); return; }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            InstructionText.Focus();
            if (InstructionText.Document.Blocks.FirstOrDefault(b => Equals(b.Tag, section)) is { } heading)
                Shell.ScrollTo(InstructionText, heading.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top);
        });
    }

    protected override void Draw(LauncherState now)
    {
        LeaveHelp.Content = "‹ Back to " + Shell.HelpFrom;
        HelpTopic.SelectedItem = TopicPicker.SelectedItem = topics.Single(t => t.Id == topic);
        InstructionText.Visibility = DrivePage.Shown(topic != About); AboutPart.Visibility = DrivePage.Shown(topic == About);
        var shortcut = RecenterShortcut.Label(Value.RecenterKey, Value.RecenterModifiers);
        var panel = Shell.PanelLabel;
        if (topic == About || drawn == topic + shortcut + panel) return;
        drawn = topic + shortcut + panel;
        // The same document throughout: a screen reader would otherwise go on reading the first one.
        var document = InstructionText.Document; document.Blocks.Clear(); document.PagePadding = new Thickness(0); document.TextAlignment = TextAlignment.Left;
        foreach (var section in HelpTopics.For(shortcut, panel).Single(t => t.Id == topic).Sections)
        {
            var heading = new Paragraph(new Run(section.Title)) { Tag = section.Title, FontSize = 17, Margin = new Thickness(0, document.Blocks.Count > 0 ? 24 : 0, 0, 6) };
            heading.SetResourceReference(TextElement.FontFamilyProperty, "Head"); document.Blocks.Add(heading);
            foreach (var text in section.Text.Split("\n")) document.Blocks.Add(new Paragraph(new Run(text)) { Margin = new Thickness(0, 0, 0, 8), LineHeight = 21 });
        }
        InstructionText.Selection.Select(document.ContentStart, document.ContentStart);
    }

    // The topics stand beside the text, or in a list above it when there is little room.
    private void Arrange(object sender, SizeChangedEventArgs e)
    {
        var beside = ActualWidth >= 520;
        TopicColumn.Width = beside ? new GridLength(196) : new GridLength(0);
        HelpTopic.Visibility = DrivePage.Shown(beside); TopicPicker.Visibility = DrivePage.Shown(!beside);
    }

    // The keys scroll the page. With Shift or Ctrl they select text as usual.
    private void ReadingKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        var command = e.Key switch
        {
            Key.Down => ScrollBar.LineDownCommand, Key.Up => ScrollBar.LineUpCommand, Key.PageDown => ScrollBar.PageDownCommand, Key.PageUp => ScrollBar.PageUpCommand,
            Key.End => ScrollBar.ScrollToBottomCommand, Key.Home => ScrollBar.ScrollToTopCommand, _ => null,
        };
        if (command is null) return;
        e.Handled = true; command.Execute(null, this);
    }
    // The text getting the focus must not scroll the page's title away.
    private void ReadingShown(object sender, RequestBringIntoViewEventArgs e) => e.Handled = e.TargetObject == InstructionText && e.TargetRect.IsEmpty;

    private void ListChosen(object sender, SelectionChangedEventArgs e) => Choose(HelpTopic.SelectedItem);
    private void PickerChosen(object sender, SelectionChangedEventArgs e) => Choose(TopicPicker.SelectedItem);
    private void Choose(object? item)
    {
        if (Showing || item is not ContentItem chosen || chosen.Id == topic) return;
        topic = chosen.Id; Shell.Refresh();
        if (topic == About) _ = Shell.Updating.Start(forceCheck: true);
    }

    private void LeaveClick(object sender, RoutedEventArgs e) => Shell.CloseHelp();
    private void PatreonClick(object sender, RoutedEventArgs e) => Shell.Browse("https://www.patreon.com/cw/bohloney");
    private void IssueClick(object sender, RoutedEventArgs e) => Shell.Browse(GRID2VR.Updates.Repository + "/issues");
    private void ReadmeClick(object sender, RoutedEventArgs e) => Shell.OpenReadme();
}
