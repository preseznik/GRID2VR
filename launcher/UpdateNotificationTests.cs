namespace GRID2VR;

// Looking for a new version and what stands in the way of installing it. The window's own tests
// show that its notice and buttons follow.
internal static class UpdateNotificationTests
{
    internal static void Run(string fixture)
    {
        var path = Path.Combine(fixture, "update-notification"); Directory.CreateDirectory(path);
        var offer = new AppRelease("v9.0.0", ReleaseVersion.Parse("9.0.0")!, new Uri(Updates.Repository + "/releases/tag/v9.0.0"),
            new("GRID2VR-9.0.0-Setup.exe", new Uri(Updates.Repository + "/releases/download/v9.0.0/GRID2VR-9.0.0-Setup.exe"), 3, new string('a', 64)));
        var calls = new List<bool>(); AppRelease? next = offer; var reported = new List<AppRelease?>();
        UpdateFlow Flow(Func<bool, CancellationToken, Task<AppRelease?>>? check = null)
        {
            calls.Clear(); reported.Clear();
            var flow = new UpdateFlow(path, check ?? ((preview, _) => { calls.Add(preview); return Task.FromResult<AppRelease?>(next); })); flow.UpdateAvailable += reported.Add; return flow;
        }

        // The check at startup, and the one after a change of channel.
        new UpdatePreferences().Save(path);
        using (var flow = Flow())
        {
            Check(calls.Count == 0 && flow.Release is null && !flow.CanInstall);
            Complete(flow.Start()); Check(calls.SequenceEqual([false]) && flow.Release == offer && reported.SequenceEqual([offer]));
            next = null; Complete(flow.Start(forceCheck: true)); Check(flow.Release is null && reported[^1] is null && flow.Status == "You have the latest available release.");
            next = offer; Complete(flow.SetExperimental(true)); Check(calls[^1] && flow.Release == offer && UpdatePreferences.Load(path).Experimental);
            next = null; Complete(flow.SetExperimental(false)); Check(!calls[^1] && flow.Release is null && !UpdatePreferences.Load(path).Experimental && calls.Count == 4);
            Complete(flow.SetExperimental(false)); Check(calls.Count == 4);
        }
        next = offer; new UpdatePreferences(false, true).Save(path);
        using (var flow = Flow())
        {
            Complete(flow.Start()); Check(calls.Count == 0); // Turned off.
            Complete(flow.Start(forceCheck: true)); Check(calls.SequenceEqual([true]) && flow.Release == offer);
            // The offer says why it cannot be installed yet.
            Check(!flow.CanInstall && !flow.CanReturnStable && flow.Status.Contains("Waiting for session status", StringComparison.Ordinal));
            var idle = new LauncherState { Known = true };
            foreach (var (state, reason) in new[] { (idle with { Busy = true }, "Waiting for the launcher"), (idle with { Active = true, Pending = true }, "End the GRID 2 session"), (idle with { Pending = true }, "Restore original files"), (idle, "") })
            {
                flow.SetInstallBlock(state.UpdateBlock);
                Check(flow.CanInstall == (reason.Length == 0) && flow.CanReturnStable == flow.CanInstall && flow.Status.Contains(reason.Length == 0 ? "Ready to download" : reason, StringComparison.Ordinal));
            }
            flow.SetRelease(offer with { Installer = null }); Check(!flow.CanInstall && flow.Status.Contains("No verified installer", StringComparison.Ordinal) && calls.Count == 1);
        }

        // Offline, an answer for a channel that is no longer chosen, and closing during the check.
        new UpdatePreferences().Save(path);
        using (var flow = Flow((_, _) => Task.FromException<AppRelease?>(new IOException("Offline fixture"))))
        { Complete(flow.Start()); Check(flow.Release is null && flow.Status.Contains("Offline fixture", StringComparison.Ordinal) && !flow.Working); }
        var pending = new TaskCompletionSource<AppRelease?>();
        using (var flow = Flow((_, _) => pending.Task))
        {
            var check = flow.Start(); Check(flow.Working); new UpdatePreferences(true, true).Save(path);
            pending.SetResult(offer); Complete(check); Check(reported.Count == 0 && flow.Release is null);
        }
        var cancellation = CancellationToken.None;
        var closing = Flow((_, token) => { cancellation = token; return Task.Delay(Timeout.Infinite, token).ContinueWith<AppRelease?>(_ => { token.ThrowIfCancellationRequested(); return offer; }, TaskScheduler.Default); });
        var last = closing.Start(); closing.Dispose(); Complete(last); Check(cancellation.IsCancellationRequested && reported.Count == 0);
    }

    // The flow continues on the thread that started it.
    private static void Complete(Task task)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && elapsed.Elapsed < TimeSpan.FromSeconds(5)) { Application.DoEvents(); Thread.Sleep(1); }
        Check(task.IsCompleted); task.GetAwaiter().GetResult();
    }
    private static void Check(bool value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new InvalidOperationException("Update notification regression: " + expression); }
}
