namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

/// <summary>A page of the launcher. Show brings it in line with the settings and the session.</summary>
internal interface IPage
{
    void Show(LauncherState now);
    // The player came to this page: read what changes outside the launcher.
    void Opened() { }
}

/// <summary>A page of settings. Each control is tied to one setting once: how to read it, how to
/// change it and when it can be changed.</summary>
internal abstract class SettingsPage : UserControl, IPage
{
    private readonly List<Action<LauncherState>> draw = [];
    protected bool Showing { get; private set; }
    protected Shell Shell { get; private set; } = null!;

    protected void Attach(Shell owner) { Shell = owner; Focusable = false; }

    public void Show(LauncherState now)
    {
        Showing = true;
        try { foreach (var item in draw) item(now); Draw(now); }
        finally { Showing = false; }
    }
    // What does not follow from a single setting.
    protected virtual void Draw(LauncherState now) { }
    public virtual void Opened() { }

    protected Choices Value => Shell.Draft.Current;
    private static bool Editable(LauncherState now) => now.Editable;

    protected void Bind(Option box, Func<Choices, bool> read, Func<Choices, bool, Choices> change, Func<LauncherState, bool>? enabled = null)
    {
        box.Ticked += value => { if (!Showing) Shell.Edit(c => change(c, value)); };
        draw.Add(now => { box.IsChecked = read(Value); box.IsEnabled = (enabled ?? Editable)(now); });
    }
    protected void Bind(Segments box, IReadOnlyList<ContentItem> items, Func<Choices, string> read, Func<Choices, string, Choices> change, Func<LauncherState, bool>? enabled = null)
    {
        box.Fill(items);
        box.Chosen += id => { if (!Showing) Shell.Edit(c => change(c, id)); };
        draw.Add(now => { box.Show(read(Value)); box.IsEnabled = (enabled ?? Editable)(now); });
    }
    protected void Bind(SliderField box, Func<Choices, double> read, Func<Choices, double, Choices> change, Func<LauncherState, bool>? enabled = null)
    {
        box.Moved += value => { if (!Showing) Shell.Edit(c => change(c, value)); };
        draw.Add(now => { box.Show(read(Value)); box.IsEnabled = (enabled ?? Editable)(now); });
    }
    protected void Bind(ComboBox box, IReadOnlyList<ContentItem> items, Func<Choices, string> read, Func<Choices, string, Choices> change, Func<LauncherState, bool>? enabled = null)
    {
        box.ItemsSource = items;
        box.SelectionChanged += (_, _) => { if (!Showing && box.SelectedItem is ContentItem item) Shell.Edit(c => change(c, item.Id)); };
        draw.Add(now => { DrivePage.Fill(box, items, read(Value)); box.IsEnabled = (enabled ?? Editable)(now); });
    }
    protected static Func<Choices, T, Choices> Graphics<T>(Func<GraphicsOptions, T, GraphicsOptions> change) => (c, value) => c with { Graphics = change(c.Graphics, value) };

    // Assigning the same text again would make a screen reader repeat it.
    protected static void Set(TextBlock box, string text) { if (box.Text != text) box.Text = text; }
    protected static void ShowText(TextBlock box, string text) { Set(box, text); box.Visibility = DrivePage.Shown(text.Length > 0); }
    protected static void ShowText(TextBox box, string text) { if (box.Text != text) box.Text = text; box.Visibility = DrivePage.Shown(text.Length > 0); }
}

/// <summary>A page's name and the way to its instructions.</summary>
public sealed class PageHead : DockPanel
{
    private readonly TextBlock title = new();
    private readonly NewMark mark = new() { Margin = new Thickness(10, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly HelpLink help = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 0, 4), Visibility = Visibility.Collapsed };
    public PageHead()
    {
        LastChildFill = false; Margin = new Thickness(0, 0, 0, 16);
        title.SetResourceReference(StyleProperty, "Title");
        SetDock(help, Dock.Right); Children.Add(help); Children.Add(title); Children.Add(mark);
    }
    public string Title { get => title.Text; set { title.Text = value; AutomationProperties.SetName(help, "Instructions for " + value); } }
    public string New { get => mark.For; set => mark.For = value; }
    // The topic in Help and about.
    public string Topic { get => help.Topic; set { help.Topic = value; help.Visibility = Visibility.Visible; } }
}

/// <summary>Opens a topic of Help and about. The shell answers the click.</summary>
public sealed class HelpLink : Button
{
    public string Topic { get; set; } = "";
    // The heading in it to begin at.
    public string Section { get; set; } = "";
    public HelpLink() { Content = "Instructions"; SetResourceReference(StyleProperty, "Link"); }
}

/// <summary>A setting that is on or off, with a short line about it.</summary>
public sealed class Option : CheckBox
{
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(nameof(Note), typeof(string), typeof(Option), new("")),
        MarkProperty = DependencyProperty.Register(nameof(Mark), typeof(string), typeof(Option), new("")),
        CostlyProperty = DependencyProperty.Register(nameof(Costly), typeof(bool), typeof(Option), new(false));
    public string Note { get => (string)GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    public string Mark { get => (string)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    // The note is a warning.
    public bool Costly { get => (bool)GetValue(CostlyProperty); set => SetValue(CostlyProperty, value); }
    // Not Click: screen readers and voice control change a box without one.
    public event Action<bool>? Ticked;
    protected override void OnChecked(RoutedEventArgs e) { base.OnChecked(e); Ticked?.Invoke(true); }
    protected override void OnUnchecked(RoutedEventArgs e) { base.OnUnchecked(e); Ticked?.Invoke(false); }
    protected override void OnInitialized(EventArgs e) { base.OnInitialized(e); if (NewMark.Has(Name)) Mark = "  " + NewFeatures.Mark; }
}

/// <summary>A labelled slider with its value, and optionally a mark at a suggested one.</summary>
public sealed class SliderField : StackPanel
{
    private readonly TextBlock label = new() { VerticalAlignment = VerticalAlignment.Bottom }, number = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 0, 0) };
    private readonly NewMark mark = new() { Visibility = Visibility.Collapsed };
    private readonly SliderMark suggestion = new() { Visibility = Visibility.Collapsed };
    private bool small;
    public Slider Slider { get; } = new() { LargeChange = 1 };
    public event Action<double>? Moved;

    public SliderField()
    {
        number.SetResourceReference(StyleProperty, "Value"); Small = false; Step = 1;
        var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 2) };
        DockPanel.SetDock(number, Dock.Right); head.Children.Add(number); head.Children.Add(label); head.Children.Add(mark);
        Children.Add(head); Children.Add(Slider); Children.Add(suggestion);
        suggestion.For = Slider;
        Slider.ValueChanged += (_, e) => { Write(); Moved?.Invoke(e.NewValue); };
    }
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == NameProperty) mark.For = Name; }

    public string Label { get => label.Text; set { label.Text = value; AutomationProperties.SetName(Slider, value); } }
    public double Minimum { get => Slider.Minimum; set => Slider.Minimum = value; }
    public double Maximum { get => Slider.Maximum; set => Slider.Maximum = value; }
    public double Step { get => Slider.TickFrequency; set => Slider.TickFrequency = Slider.SmallChange = value; }
    public double Jump { get => Slider.LargeChange; set => Slider.LargeChange = value; }
    private string suffix = "";
    private bool signed;
    public string Suffix { get => suffix; set { suffix = value; Write(); } }
    // Offsets show their sign.
    public bool Signed { get => signed; set { signed = value; Write(); } }
    // The name NewFeatures uses, where it is not the control's. Set after the name.
    public string NewName { get => mark.For; set => mark.For = value; }
    public bool Small
    {
        get => small;
        set
        {
            small = value; label.SetResourceReference(StyleProperty, small ? "Label" : "Section");
            if (small) number.FontSize = 15; else number.ClearValue(TextBlock.FontSizeProperty);
        }
    }
    public double Suggested { get => suggestion.At; set { suggestion.At = value; suggestion.Visibility = Visibility.Visible; } }
    public string SuggestedText { get => suggestion.Text; set => suggestion.Text = value; }

    public void Show(double value) { if (Slider.Value != value) Slider.Value = value; }
    private void Write() => number.Text = (Signed && Slider.Value > 0 ? "+" : "") + Slider.Value.ToString("0.#") + Suffix;
}

/// <summary>The line behind a slider's thumb, filled from zero or from the start.</summary>
public sealed class SliderTrack : Drawn
{
    public static readonly DependencyProperty ValueProperty = Property<SliderTrack>(nameof(Value), 0), MinimumProperty = Property<SliderTrack>(nameof(Minimum), 0), MaximumProperty = Property<SliderTrack>(nameof(Maximum), 1);
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    private const double thumb = 10;
    internal static double Place(double width, double value, double minimum, double maximum) => thumb / 2 + (width - thumb) * (value - minimum) / Math.Max(1e-9, maximum - minimum);
    protected override void OnRender(DrawingContext dc)
    {
        double top = Math.Round(ActualHeight / 2) - 2, now = Place(ActualWidth, Value, Minimum, Maximum), from = Minimum < 0 ? Place(ActualWidth, 0, Minimum, Maximum) : 0;
        dc.DrawRectangle(Colour("Line"), null, new(0, top, ActualWidth, 4));
        dc.DrawRectangle(Colour("Accent"), null, new(Math.Min(from, now), top, Math.Abs(now - from), 4));
        if (Minimum < 0) dc.DrawRectangle(Colour("Edge"), null, new(from - 1, top - 5, 2, 14));
    }
}

/// <summary>A small arrow and caption below a slider, at one of its values.</summary>
public sealed class SliderMark : Drawn
{
    public Slider? For { get; set; }
    public double At { get; set; }
    public string Text { get; set; } = "";
    private FormattedText Caption() => new(Text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)FindResource("Body"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12.5, Colour("Muted"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 200 : s.Width, 20);
    protected override void OnRender(DrawingContext dc)
    {
        if (For is null || For.Maximum <= For.Minimum) return;
        var x = SliderTrack.Place(ActualWidth, At, For.Minimum, For.Maximum);
        var arrow = new StreamGeometry();
        using (var g = arrow.Open()) { g.BeginFigure(new(x, 1), true, true); g.PolyLineTo([new(x + 5, 8), new(x - 5, 8)], true, false); }
        dc.DrawGeometry(Colour("Muted"), null, arrow);
        var text = Caption(); var left = x + 10;
        dc.DrawText(text, new(left + text.Width > ActualWidth ? Math.Max(0, x - 10 - text.Width) : left, 0));
    }
}

/// <summary>One choice from a few: joined boxes, or the tabs of a page.</summary>
public sealed class Segments : ContentControl
{
    private bool showing;
    public bool Tabs { get; set; }
    public event Action<string>? Chosen;
    public Segments() { Focusable = false; }

    internal void Fill(IReadOnlyList<ContentItem> items, string? prefix = null, Func<string, string>? help = null)
    {
        Panel panel = Tabs ? new StackPanel { Orientation = Orientation.Horizontal } : new UniformGrid { Rows = 1 };
        ChoiceKeys.Attach(panel);
        foreach (var item in items)
        {
            var button = new RadioButton { Name = (prefix ?? Name) + item.Id, Content = item.Label, Tag = item.Id };
            button.SetResourceReference(StyleProperty, Tabs ? "Tab" : "Segment");
            if (help is not null) AutomationProperties.SetHelpText(button, help(item.Id));
            button.Checked += (_, _) => { if (!showing) Chosen?.Invoke(item.Id); };
            panel.Children.Add(button);
        }
        Content = panel;
    }
    internal void Show(string id)
    {
        showing = true;
        try { foreach (RadioButton item in ((Panel)Content).Children) item.IsChecked = (string)item.Tag == id; }
        finally { showing = false; }
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private sealed class Peer(Segments owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(Segments);
    }
}

/// <summary>The keys in a row of choices: Tab stops once, on the chosen one, and the arrows choose.
/// WPF by itself would stop on the first one, and the arrows would only move the focus.</summary>
internal static class ChoiceKeys
{
    public static void Attach(Panel panel)
    {
        KeyboardNavigation.SetDirectionalNavigation(panel, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Once);
        panel.GotKeyboardFocus += (_, e) =>
        {
            if (InputManager.Current.MostRecentInputDevice is not KeyboardDevice || e.NewFocus is not RadioButton item) return;
            if (e.OldFocus is RadioButton from && panel.Children.Contains(from)) item.IsChecked = true;
            else if (panel.Children.OfType<RadioButton>().FirstOrDefault(choice => choice.IsChecked == true) is { } chosen && chosen != item) chosen.Focus();
        };
    }
}

/// <summary>Text the player types. Hint shows while it is empty.</summary>
public sealed class Input : TextBox
{
    public string Hint { get; set; } = "";
    public string Icon { get; set; } = "";
}

/// <summary>Both eyes of the headset: the full view dashed, and the part that is rendered.</summary>
public sealed class Lenses : Drawn
{
    public int Across { get; private set; } = 100;
    public int Down { get; private set; } = 100;
    internal void Show(GraphicsOptions value) { if ((Across, Down) == (value.VrFieldOfViewX, value.VrFieldOfViewY)) return; (Across, Down) = (value.VrFieldOfViewX, value.VrFieldOfViewY); InvalidateVisual(); }
    protected override Size MeasureOverride(Size s) => new(190, 104);
    protected override void OnRender(DrawingContext dc)
    {
        const double w = 90, h = 102;
        var full = new Pen(Colour("Edge"), 1.5) { DashStyle = new DashStyle([3, 2], 0) }; var used = new Pen(Colour("Accent"), 1.5);
        foreach (var left in new[] { 1d, 1 + w + 8 })
        {
            Rect all = new(left, 1, w, h);
            dc.DrawRoundedRectangle(null, full, all, 26, 26);
            double inner = (w - 8) * Across / 100, high = (h - 8) * Down / 100; var round = Math.Min(20, Math.Min(inner, high) / 2);
            dc.DrawRoundedRectangle(Colour("Tint"), used, new(left + (w - inner) / 2, 1 + (h - high) / 2, inner, high), round, round);
        }
    }
}
