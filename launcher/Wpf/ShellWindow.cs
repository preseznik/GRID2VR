namespace GRID2VR.Wpf;

using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

/// <summary>The window around the shell: size, title bar, theme changes and closing.</summary>
internal sealed class ShellWindow : Window
{
    private readonly SessionClient client;
    private readonly bool passive;
    private LauncherWindow saved;
    private bool restored, leaving;
    public Shell Shell { get; }

    // passive: opened by a check, beyond the monitors and without taking focus or asking anything.
    public ShellWindow(SessionClient value, Shell? shell = null, bool passive = false)
    {
        client = value; this.passive = passive; Shell = shell ?? new Shell(value);
        Title = "GRID2VR — " + BuildInfo.Channel;
        Icon = Shell.LoadImage("GRID2VR.png");
        SetResourceReference(BackgroundProperty, "Surface");
        Content = Shell;
        saved = client.LoadWindow();
        // The size Classic starts with is too narrow for the panel beside the page.
        var size = saved with { Maximized = false, AdvancedView = null, CollapsedSections = null } == new LauncherWindow() ? new Size(1180, 820) : new Size(saved.Width, saved.Height);
        Shell.Width = size.Width; Shell.Height = size.Height;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (passive) { WindowStartupLocation = WindowStartupLocation.Manual; ShowActivated = ShowInTaskbar = false; Left = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + 400; Top = 0; }
        Shell.SetAdvanced(client.UseAdvancedView(saved));
        saved = saved with { AdvancedView = Shell.Advanced };
        Shell.AdvancedChanged += advanced => { saved = saved with { AdvancedView = advanced }; SaveWindow(); };
        SourceInitialized += (_, _) => Theme.TitleBar(this);
        Loaded += (_, _) => Restore();
        SystemEvents.UserPreferenceChanged += PreferencesChanged;
        Closed += (_, _) => { SystemEvents.UserPreferenceChanged -= PreferencesChanged; Shell.Close(); };
        KeyDown += (_, e) => { if (e.Key == Key.F1) { e.Handled = true; Shell.ShowAbout(); } };
    }

    private void Restore()
    {
        SizeToContent = SizeToContent.Manual;
        Shell.Width = Shell.Height = double.NaN;
        MinWidth = 476; MinHeight = 560;
        if (!passive)
        {
            var scale = VisualTreeHelper.GetDpi(this); var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
            Rect work = new(area.X / scale.DpiScaleX, area.Y / scale.DpiScaleY, area.Width / scale.DpiScaleX, area.Height / scale.DpiScaleY);
            MinWidth = Math.Min(MinWidth, work.Width); MinHeight = Math.Min(MinHeight, work.Height);
            if (ActualWidth > work.Width) Width = work.Width;
            if (ActualHeight > work.Height) Height = work.Height;
            Left = Math.Clamp(Left, work.Left, Math.Max(work.Left, work.Right - Math.Min(ActualWidth, work.Width)));
            Top = Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - Math.Min(ActualHeight, work.Height)));
        }
        if (saved.Maximized) WindowState = WindowState.Maximized;
        restored = true;
    }

    private void SaveWindow()
    {
        try { client.SaveWindow(saved); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.WriteLine("Window size could not be saved: " + error.Message); }
    }

    // Closes without asking: Windows is shutting down, or an update takes over.
    public void Leave() { leaving = true; Close(); }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (!leaving && !passive && !Shell.MayLeave("Closing the launcher does not end a running session.")) { e.Cancel = true; return; }
        if (!restored) return;
        // Section and view preferences may have changed in Classic meanwhile.
        saved = client.LoadWindow() with { AdvancedView = Shell.Advanced, Maximized = WindowState == WindowState.Maximized };
        if (WindowState == WindowState.Normal) saved = saved with { Width = (int)Math.Round(Shell.ActualWidth), Height = (int)Math.Round(Shell.ActualHeight) };
        SaveWindow();
    }

    private void PreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Accessibility or UserPreferenceCategory.General)) return;
        Dispatcher.BeginInvoke(() => { Theme.Apply(Application.Current.Resources); Theme.TitleBar(this); });
    }

    /// <summary>Runs the launcher until its window closes. Checks supply their own window.</summary>
    public static void Run(SessionClient client, Func<ShellWindow>? create = null)
    {
        LauncherAppearance.Modern = true; // Dialogs shared with Classic use their red style.
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Theme.Apply(app.Resources);
        var window = create?.Invoke() ?? new ShellWindow(client);
        app.SessionEnding += (_, _) => window.leaving = true;
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; ModernLauncher.Log(client, e.Exception); window.Shell.Report(e.Exception); };
        // An update closes the launcher once its installer has started: first the dialog it was
        // started from, then this window.
        UpdatesPanel.ExitLauncher = () => { System.Windows.Forms.Application.Exit(); app.Dispatcher.BeginInvoke(window.Leave); };
        try
        {
            window.ContentRendered += Start;
            app.Run(window);
        }
        finally { UpdatesPanel.ExitLauncher = System.Windows.Forms.Application.Exit; }

        async void Start(object? sender, EventArgs e) { window.ContentRendered -= Start; await window.Shell.Start(); }
    }
}
