namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>A painted starting-grid box around its content: closed at the front, open at the back.</summary>
public sealed class GridSlot : Decorator
{
    private static DependencyProperty Drawn<T>(string name, T value) => DependencyProperty.Register(name, typeof(T), typeof(GridSlot), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = Drawn<Brush?>(nameof(Stroke), null);
    public static readonly DependencyProperty FillProperty = Drawn<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty FrontProperty = Drawn(nameof(Front), Dock.Left);
    public static readonly DependencyProperty ArmProperty = Drawn(nameof(Arm), 12d);
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Dock Front { get => (Dock)GetValue(FrontProperty); set => SetValue(FrontProperty, value); }
    public double Arm { get => (double)GetValue(ArmProperty); set => SetValue(ArmProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Fill is not null) dc.DrawRectangle(Fill, null, new Rect(RenderSize));
        if (Stroke is not null) Draw(dc, new Pen(Stroke, 3), new Rect(1.5, 1.5, Math.Max(0, ActualWidth - 3), Math.Max(0, ActualHeight - 3)), Front, Arm);
    }

    internal static void Draw(DrawingContext dc, Pen pen, Rect r, Dock front, double arm)
    {
        Point[] p = front == Dock.Right
            ? [new(r.Right - arm, r.Top), r.TopRight, r.BottomRight, new(r.Right - arm, r.Bottom)]
            : [new(r.Left + arm, r.Top), r.TopLeft, r.BottomLeft, new(r.Left + arm, r.Bottom)];
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(p[0], false, false); c.PolyLineTo(p[1..], true, false); }
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>Eight grid boxes, filled for each car in the race. It does not say who starts where.</summary>
public sealed class StartGrid : FrameworkElement
{
    public static readonly DependencyProperty CarsProperty = DependencyProperty.Register(nameof(Cars), typeof(int), typeof(StartGrid), new FrameworkPropertyMetadata(8, FrameworkPropertyMetadataOptions.AffectsRender));
    public int Cars { get => (int)GetValue(CarsProperty); set => SetValue(CarsProperty, value); }
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 420 : Math.Min(s.Width, 420), 74);
    protected override void OnRender(DrawingContext dc)
    {
        Brush B(string k) => (Brush)FindResource(k);
        const double w = 46, h = 26, stagger = 26;
        var step = (ActualWidth - w - stagger) / 3;
        for (var i = 0; i < 8; i++)
        {
            var on = i < Cars; double x = ActualWidth - w - (i / 2) * step - (i % 2) * stagger, y = i % 2 == 0 ? 3 : 44;
            GridSlot.Draw(dc, new Pen(on ? B("Ink") : B("Line"), 2), new Rect(x, y, w, h), Dock.Right, 14);
            if (!on) continue;
            // A car from above: body and cabin.
            dc.DrawRoundedRectangle(B("Accent"), null, new Rect(x + 3, y + 6, 36, 14), 5, 5);
            dc.DrawRoundedRectangle(B("Surface"), null, new Rect(x + 13, y + 8.5, 14, 9), 3, 3);
        }
    }
}

/// <summary>A segmented bar, 0–100, with an optional second mark.</summary>
public sealed class Meter : FrameworkElement
{
    private static DependencyProperty Drawn(string name, double value) => DependencyProperty.Register(name, typeof(double), typeof(Meter), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ValueProperty = Drawn(nameof(Value), 0), LowProperty = Drawn(nameof(Low), double.NaN);
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Low { get => (double)GetValue(LowProperty); set => SetValue(LowProperty, value); }
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 200 : s.Width, 12);
    protected override void OnRender(DrawingContext dc)
    {
        const int cells = 36;
        var step = ActualWidth / cells;
        for (var i = 0; i < cells; i++)
            dc.DrawRectangle((Brush)FindResource((i + .5) * 100 / cells <= Value ? "Accent" : "Line"), null, new Rect(i * step, 1, Math.Max(1, step - 2), 9));
        if (!double.IsNaN(Low)) dc.DrawRectangle((Brush)FindResource("Ink"), null, new Rect(Math.Clamp(Low, 0, 100) / 100 * (ActualWidth - 2), -1, 2, 13));
    }
}

/// <summary>The start line above the launch buttons: the logo's checkered flag, two rows.</summary>
public sealed class StartLine : FrameworkElement
{
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 200 : s.Width, 10);
    protected override void OnRender(DrawingContext dc)
    {
        var n = Math.Max(1, (int)Math.Round(ActualWidth / 5)); var d = ActualWidth / n;
        for (var i = 0; i < n; i++) dc.DrawRectangle((Brush)FindResource("Ink"), null, new Rect(i * d, i % 2 * 5, d, 5));
    }
}

/// <summary>Equal columns while each stays at least MinColumn wide, otherwise fewer and more rows.</summary>
public sealed class Columns : Panel
{
    public double MinColumn { get; set; } = 150;
    public double Gap { get; set; } = 14;
    public double RowGap { get; set; } = 12;

    private double Lay(double width, Action<UIElement, Rect>? place)
    {
        var shown = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToArray();
        if (shown.Length == 0) return 0;
        var count = Math.Clamp((int)((width + Gap) / (MinColumn + Gap)), 1, shown.Length);
        var column = (width - Gap * (count - 1)) / count;
        double top = 0;
        foreach (var row in shown.Chunk(count))
        {
            if (place is null) foreach (var child in row) child.Measure(new Size(column, double.PositiveInfinity));
            var height = row.Max(c => c.DesiredSize.Height);
            if (place is not null) for (var i = 0; i < row.Length; i++) place(row[i], new Rect(i * (column + Gap), top, column, height));
            top += height + RowGap;
        }
        return top - RowGap;
    }
    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 600 : available.Width;
        return new Size(width, Lay(width, null));
    }
    protected override Size ArrangeOverride(Size final) { Lay(final.Width, (child, area) => child.Arrange(area)); return final; }
}

/// <summary>"*new*" beside a feature added since the last release, by the same list as Classic.</summary>
public sealed class NewMark : TextBlock
{
    private static readonly HashSet<string> names = [.. NewFeatures.NamesFor(Updates.CurrentVersion, BuildInfo.Channel == "Experimental")];
    private string feature = "";
    public string For
    {
        get => feature;
        set { feature = value; Text = NewFeatures.Mark; Visibility = names.Contains(value) ? Visibility.Visible : Visibility.Collapsed; }
    }
}

internal static class Tips
{
    // Gives every named control the shared tooltip, also as its screen-reader help text.
    public static void Apply(DependencyObject root)
    {
        if (root is FrameworkElement { Name.Length: > 0 } element && LauncherTips.Text.TryGetValue(element.Name.StartsWith("Bar", StringComparison.Ordinal) ? element.Name[3..] : element.Name, out var text)) Set(element, text);
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) Apply(child);
    }

    public static void Set(FrameworkElement element, string text)
    {
        element.ToolTip = text;
        AutomationProperties.SetHelpText(element, text);
        ToolTipService.SetInitialShowDelay(element, 450);
        ToolTipService.SetShowDuration(element, 15000);
        ToolTipService.SetShowOnDisabled(element, true);
    }
}
