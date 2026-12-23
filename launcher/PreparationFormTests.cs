namespace GRID2VR;

// The window of the first start, drawn without showing it.
internal static class PreparationFormTests
{
    internal static void Run(string root, string fixture)
    {
        using var preparation = new PreparationForm(fixture);
        var content = preparation.Content; preparation.Controls.Remove(content);
        try
        {
            content.Dock = DockStyle.None; content.Visible = true; content.Size = preparation.ClientSize;
            preparation.DisplayProgress(new(54, "Preparing cockpit camera 23 of 51: Honda S2000"));
            content.PerformLayout();
            using var image = new Bitmap(content.Width, content.Height);
            content.DrawToBitmap(image, content.ClientRectangle);
            image.Save(Path.Combine(root, "build", "launcher-preparation.png"));
            if (preparation.Visible) throw new InvalidOperationException("Preparation fixture displayed a window.");
            if (content.Controls.OfType<ProgressBar>().Single().Bounds.Top < 55) throw new InvalidOperationException("Preparation progress overlaps the step label.");
        }
        finally { preparation.Controls.Add(content); }
    }
}
