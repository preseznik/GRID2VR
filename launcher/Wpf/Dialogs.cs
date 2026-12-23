namespace GRID2VR.Wpf;

using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

/// <summary>What a dialog shows. Its window is made only when it opens, so tests can draw and operate it.</summary>
internal abstract class DialogView : UserControl
{
    private readonly WrapPanel buttons = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
    protected StackPanel Body { get; } = new();
    public string Title { get; }
    // The button Enter presses until another gets the focus.
    protected Button? First { get; set; }
    public event Action? Finished;

    protected DialogView(string title)
    {
        Title = title; Focusable = false; MaxWidth = 560; MinWidth = 380;
        SetResourceReference(BackgroundProperty, "Surface"); SetResourceReference(ForegroundProperty, "Ink"); SetResourceReference(FontFamilyProperty, "Body"); FontSize = 14;
        Content = new StackPanel { Margin = new Thickness(26, 22, 26, 22), Children = { Body, buttons } };
    }

    protected TextBlock Text(string text, string style, double below = 0, string name = "")
    {
        var block = new TextBlock { Text = text, Name = name, Margin = new Thickness(0, 0, 0, below) };
        block.SetResourceReference(StyleProperty, style); Body.Children.Add(block); return block;
    }
    protected Button Button(string label, string name, Action press, bool cancels = false)
    {
        var button = new Button { Content = label, Name = name, IsCancel = cancels, MinWidth = 96, Margin = new Thickness(10, 0, 0, 0) };
        button.Click += (_, _) => press(); buttons.Children.Add(button); return button;
    }
    protected void Finish() => Finished?.Invoke();

    // The window is on screen.
    public virtual void Opened() => First?.Focus();
    // The player closes the window; false keeps it open.
    public virtual bool MayClose() => true;
    // The window got or lost the keyboard, or is gone.
    public virtual void Resumed() { }
    public virtual void Paused() { }
    public virtual void Closed() { }
    protected nint Handle => Window.GetWindow(this) is { } window ? new System.Windows.Interop.WindowInteropHelper(window).Handle : 0;

    public void Show(DependencyObject over)
    {
        var owner = Window.GetWindow(over);
        var window = new Window
        {
            Title = Title, Content = this, Owner = owner, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, UseLayoutRounding = true, MaxHeight = SystemParameters.WorkArea.Height,
        };
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Surface");
        window.SourceInitialized += (_, _) => Theme.TitleBar(window);
        window.ContentRendered += (_, _) => Opened();
        window.Activated += (_, _) => Resumed(); window.Deactivated += (_, _) => Paused(); window.Closed += (_, _) => Closed();
        var finished = false;
        Finished += () => { finished = true; window.Close(); };
        window.Closing += (_, e) => { if (!finished && !MayClose()) e.Cancel = true; };
        window.ShowDialog();
    }
}

/// <summary>A question with named answers. Answer stays -1 when the player cancels.</summary>
internal sealed class QuestionView : DialogView
{
    public int Answer { get; private set; } = -1;
    // first: the answer that has the focus; -1 for Cancel. Without answers it only informs.
    public QuestionView(string title, string heading, string text, string[] answers, int first = -1) : base(title)
    {
        Text(heading, "Section", 10, "Heading");
        if (text.Length > 0) Text(text, "Text", name: "Explanation");
        for (var i = 0; i < answers.Length; i++) { var answer = i; var button = Button(answers[i], "Answer" + i, () => { Answer = answer; Finish(); }); if (i == first) First = button; }
        var cancel = Button(answers.Length == 0 ? "OK" : "Cancel", "CancelDialog", Finish, cancels: true);
        First ??= cancel;
    }
}

/// <summary>Bound controllers are not connected: launch without them, or stop and connect them.</summary>
internal sealed class MissingDevicesView : DialogView
{
    private readonly CheckBox dontAsk = new() { Name = "DontAskAgain", Content = "Don't ask again", Margin = new Thickness(0, 18, 0, 0) };
    private bool launch;
    public (bool Launch, bool DontAskAgain) Choice => (launch, dontAsk.IsChecked == true);

    public MissingDevicesView(IReadOnlyList<string> names) : base("Controls")
    {
        var (heading, text) = LaunchDialogs.MissingDevices(names, "your bindings");
        Text(heading, "Section", 10, "Heading"); Text(text, "Text", name: "Explanation"); Body.Children.Add(dontAsk);
        Button("Launch anyway", "LaunchAnyway", () => { launch = true; Finish(); });
        First = Button("Cancel launch", "CancelDialog", Finish, cancels: true);
    }
}

/// <summary>An OpenXR layer stops VR: what stops working without it, and whether to retry that way.</summary>
internal sealed class LayerRecoveryView : DialogView
{
    private readonly CheckBox remember = new() { Name = "RememberLayerBypass", Content = "Remember for this GRID2VR installation", Margin = new Thickness(0, 18, 0, 6) };
    private readonly TextBox details = new() { Name = "LayerFailureDetails", FontSize = 12.5, Height = 150, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
    private bool retry;
    public VrLayerRecoveryChoice Choice => new(retry, remember.IsChecked == true);

    public LayerRecoveryView(VrLayerRecovery request) : base("VR compatibility")
    {
        Text("An OpenXR layer is preventing VR from starting", "Section", 12, "LayerFailureTitle");
        Text(string.Join("\n\n", request.Layers.Select(layer => layer.DisplayName + ": " + layer.Consequence)), "Text", 12, "LayerConsequences");
        Text("Retry with these layers disabled for GRID2VR? Other applications keep their current settings.", "Text");
        Body.Children.Add(remember);
        Text("Remembered choices can be removed under System › VR.", "Hint");
        details.Text = request.Message + "\n\n" + request.Report; details.SetResourceReference(StyleProperty, "Message"); AutomationProperties.SetName(details, "Details");
        Body.Children.Add(details);
        Button show = null!;
        show = Button("Show details", "ShowLayerDetails", () =>
        {
            var shown = details.Visibility != Visibility.Visible;
            details.Visibility = DrivePage.Shown(shown); show.Content = shown ? "Hide details" : "Show details";
        });
        Button("Disable and retry", "RetryWithoutLayers", () => { retry = true; Finish(); });
        First = Button("Cancel", "CancelLayerRecovery", Finish, cancels: true);
    }
}

/// <summary>Downloads and prepares the new cockpit textures.</summary>
internal sealed class CockpitTextureView : DialogView
{
    private readonly SessionClient client;
    private readonly CancellationTokenSource cancellation = new();
    private readonly TextBlock status;
    private readonly ProgressBar progress = new() { Name = "TextureProgress", Margin = new Thickness(0, 14, 0, 0), Width = 440 };
    private readonly Button cancel;
    private bool working = true;
    // Null once the textures are ready; empty when cancelled, otherwise what failed.
    public string? Problem { get; internal set; } = "";

    public CockpitTextureView(SessionClient value) : base("Cockpit textures")
    {
        client = value;
        Text("New cockpit textures", "Section", 10);
        status = Text("Preparing cockpit textures…", "Text", name: "TextureStatus"); status.MinHeight = 40; AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(progress, "Progress"); Body.Children.Add(progress);
        First = cancel = Button("Cancel", "CancelTextures", Cancel, cancels: false);
    }

    public override async void Opened()
    {
        base.Opened();
        using var http = Updates.CreateClient();
        try { await new CockpitTexturePack(client, http).Ensure(new Progress<TexturePackProgress>(Report), cancellation.Token); Problem = null; }
        catch (OperationCanceledException) { }
        catch (Exception error) { Problem = error.Message; }
        working = false; cancellation.Dispose(); Finish();
    }

    internal void Report(TexturePackProgress update)
    {
        if (!working || cancellation.IsCancellationRequested) return;
        status.Text = update.Message; progress.Value = update.Percent;
        // Only the download can be stopped; preparing the files finishes in one step.
        cancel.IsEnabled = update.CanCancel; progress.Visibility = update.CanCancel ? Visibility.Visible : Visibility.Hidden;
    }

    // Closing the window cancels the download, and the window closes once that is done.
    public override bool MayClose() { if (working && cancel.IsEnabled) Cancel(); return !working; }
    private void Cancel() { cancellation.Cancel(); cancel.IsEnabled = false; status.Text = "Cancelling download…"; }
}
