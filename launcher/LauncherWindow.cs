namespace GRID2VR;

// Window preferences have their own file: closing the UI must not save pending
// car/track/graphics edits. Dimensions are client-area pixels at 96 DPI.
// CollapsedSections holds the titles of folded groups joined by '|'; null keeps every group open.
internal sealed record LauncherWindow(int Width = 900, int Height = 720, bool Maximized = false, bool? AdvancedView = null,
    string? CollapsedSections = null)
{
    internal bool Valid => Width is >= 320 and <= 8192 && Height is >= 240 and <= 8192 && (CollapsedSections?.Length ?? 0) <= 2048;
    internal HashSet<string> Collapsed() => [.. (CollapsedSections ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries)];
    internal LauncherWindow WithCollapsed(IEnumerable<string> titles)
    {
        var joined = string.Join('|', titles.Order(StringComparer.Ordinal));
        return this with { CollapsedSections = joined.Length == 0 ? null : joined };
    }
}
