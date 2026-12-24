using Backlog.Modules.Capture.Contracts;
using Backlog.Modules.Capture.UI;
using Backlog.Modules.Inbox.UI;
using Backlog.SharedKernel.Handlers;
using Backlog.UI.Components.Feedback;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The Inbox's Capture, answered for one window: one run over the sources switched on in
/// Settings, reported as a sentence the Inbox can print, and Capture's sources panel for the
/// Inbox's Sources slot, both read through <see cref="InboxSurfaceWiring"/> so the Inbox
/// stays free of Capture's types. One per window, held outside the surface as
/// <see cref="InboxDesktopState"/> is: the surface re-mounts and would drop a run's result.
/// </summary>
/// <remarks>Decision: local ADR 0098 §7</remarks>
public sealed class ShellInboxCapture
{
    /// <summary>Where a failed re-read of the Inbox after a capture is reported.</summary>
    public const string InboxReloadErrorTestId = "inbox-reload-error";

    private readonly ICommandHandler<RunCapture.Command, Result<RunCapture.Response>> _runCapture;
    private readonly InboxDesktopState _inbox;
    private readonly IToastChannel? _toasts;

    public ShellInboxCapture(
        ICommandHandler<RunCapture.Command, Result<RunCapture.Response>> runCapture,
        InboxDesktopState inbox,
        IToastChannel? toasts)
    {
        ArgumentNullException.ThrowIfNull(runCapture);
        ArgumentNullException.ThrowIfNull(inbox);

        _runCapture = runCapture;
        _inbox = inbox;
        _toasts = toasts;
        Sources = builder =>
        {
            builder.OpenComponent<CaptureSourcesPanel>(0);
            builder.AddComponentParameter(
                1,
                nameof(CaptureSourcesPanel.OnImported),
                EventCallback.Factory.Create<RunCapture.Response>(this, ImportedAsync));
            builder.CloseComponent();
        };
    }

    /// <summary>Whether a capture run is in flight.</summary>
    public bool Running { get; private set; }

    /// <summary>What the last run said; null before the first.</summary>
    public string? Message { get; private set; }

    /// <summary>The Capture context's sources panel, made once.</summary>
    public RenderFragment Sources { get; }

    /// <summary>The window's wiring for the Inbox surface, over this capture.</summary>
    public InboxSurfaceWiring Wiring() => new()
    {
        Capture = RunAsync,
        CaptureRunning = () => Running,
        CaptureMessage = () => Message,
        Sources = Sources,
    };

    /// <summary>
    /// One run, and — when it delivered anything — the Inbox re-read so the new rows are
    /// on screen without a restart, the way a sync pull re-reads it. The run never
    /// fails for a source, so a failure or a throw here is the run itself failing to start,
    /// and that is reported in the same line. The re-read is kept out of that try: its failure is
    /// the Inbox's to report, not the run's.
    /// </summary>
    public async Task RunAsync()
    {
        if (Running) return;

        Running = true;
        Message = null;
        RunCapture.Response? run = null;

        try
        {
            run = await _runCapture.Handle(new RunCapture.Command()) switch
            {
                Ok<RunCapture.Response>(var ran) => ran,
                Failure { Error: var error } => throw new InvalidOperationException(error.Message),
            };
            Message = Describe(run);
        }
        catch (Exception ex)
        {
            Message = $"Capture could not run: {ex.Message}";
        }
        finally
        {
            Running = false;
        }

        if (run is { TotalNewItems: > 0 }) await ReloadInboxAsync();
    }

    /// <summary>The sources panel's Import file…, answered the way a run is.</summary>
    private async Task ImportedAsync(RunCapture.Response run)
    {
        if (run.TotalNewItems > 0) await ReloadInboxAsync();
    }

    /// <summary>Before the Inbox has loaded at all, its first load reads whatever the
    /// run delivered, so there is nothing to re-read.</summary>
    private async Task ReloadInboxAsync()
    {
        if (!_inbox.Loaded) return;

        try
        {
            await _inbox.ReloadAsync();
        }
        catch (Exception ex)
        {
            _toasts?.Publish(ToastMessage.Error($"The Inbox could not be refreshed after a capture: {ex.Message}", InboxReloadErrorTestId));
        }
    }

    /// <summary>A run's result in one line: nothing enabled points at the Sources
    /// button; otherwise each source's own sentence and, for more than one, the total.</summary>
    internal static string Describe(RunCapture.Response run)
    {
        if (run.NothingEnabled)
        {
            return "No capture sources are enabled. Press Sources in the Inbox header and switch one on.";
        }

        var sources = string.Join(" ", run.Sources.Select(source => source.Message));

        if (run.Sources.Count == 1) return sources;

        var total = run.TotalNewItems == 1 ? "1 new item in all." : $"{run.TotalNewItems} new items in all.";

        return $"{sources} {total}";
    }
}
