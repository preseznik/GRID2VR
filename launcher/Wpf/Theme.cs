namespace GRID2VR.Wpf;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing = System.Drawing.Color;

/// <summary>The launcher's colours for the WPF window. The ones Classic also uses come from
/// LauncherAppearance; high contrast uses only the colours chosen in Windows.</summary>
internal static class Theme
{
    public static bool HighContrast => SystemParameters.HighContrast;

    // Loads the styles and the current colours. Calling it again only replaces the colours.
    public static void Apply(ResourceDictionary target) => Apply(target, LauncherAppearance.Dark, HighContrast);

    internal static void Apply(ResourceDictionary target, bool dark, bool contrast)
    {
        var colours = new ResourceDictionary { ["OffOpacity"] = contrast ? 1d : .55 };
        foreach (var (name, colour) in Colours(dark, contrast)) { var brush = new SolidColorBrush(colour); brush.Freeze(); colours[name] = brush; }
        if (target.MergedDictionaries.Count == 0)
        {
            target.MergedDictionaries.Add(colours);
            target.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/GRID2VR;component/Wpf/Theme.xaml") });
        }
        else target.MergedDictionaries[0] = colours;
    }

    // The contrast theme chosen in Windows. Tests draw with those Windows comes with.
    internal static Func<(Color Back, Color Text, Color Mark, Color OnMark, Color Off)> Chosen { get; set; } =
        () => (SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor, SystemColors.GrayTextColor);

    internal static Dictionary<string, Color> Colours(bool dark, bool contrast)
    {
        static Color C(Drawing value) => Color.FromRgb(value.R, value.G, value.B);
        static Color H(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        if (contrast)
        {
            var (back, text, mark, onMark, off) = Chosen();
            return new()
            {
                ["Surface"] = back, ["Cell"] = back, ["Side"] = back, ["Tint"] = back, ["Ink"] = text, ["Muted"] = text, ["Line"] = text, ["Edge"] = text,
                ["Accent"] = mark, ["OnAccent"] = onMark, ["Go"] = mark, ["GoHover"] = mark, ["OnGo"] = onMark, ["Off"] = off, ["Divider"] = text,
            };
        }
        return new()
        {
            ["Surface"] = C(LauncherAppearance.SurfaceFor(dark)), ["Cell"] = C(LauncherAppearance.CellFor(dark)), ["Ink"] = C(LauncherAppearance.InkFor(dark)),
            ["Line"] = C(LauncherAppearance.LineFor(dark)), ["Accent"] = C(LauncherAppearance.AccentFor(dark)),
            ["Side"] = H(dark ? 0x141316 : 0xEFEAEB), ["Muted"] = H(dark ? 0xB8ABAF : 0x675A5F), ["Edge"] = H(dark ? 0x857A80 : 0x87777D),
            ["Tint"] = H(dark ? 0x432B2F : 0xFDE7E6), ["OnAccent"] = H(dark ? 0x1B1A1D : 0xFFFFFF),
            ["Go"] = H(0xC62828), ["GoHover"] = H(0xAA1E1E), ["OnGo"] = H(0xFFFFFF), ["Off"] = H(dark ? 0xB8ABAF : 0x675A5F),
            ["Divider"] = Colors.Transparent, // The areas differ in tone; in high contrast only a line separates them.
        };
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // The title bar follows the same light or dark choice; older Windows versions ignore this.
    public static void TitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var dark = LauncherAppearance.Dark ? 1 : 0;
        if (handle != IntPtr.Zero) _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
    }
}
