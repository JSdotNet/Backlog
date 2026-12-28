using Backlog.Modules.Sessions.UI;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// What the sessions pane shows while its first read is out, and what it offers
/// when a source could not be read (.devbook/design/interaction-guidelines.md,
/// Loading States and Error States).
/// <para>
/// The first read is a table on its way, so it is drawn as one — the library's
/// skeleton — rather than as a sentence in an alert. An unreadable source is a
/// failure of this section's read, so it is announced as an alert and carries the
/// way back: a Retry that asks both sources again. The two notices beside it are
/// news rather than failures and stay polite.
/// </para>
/// </summary>
public sealed class SessionsPaneLoadStatesTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_first_read_is_a_skeleton_of_the_table_rather_than_an_alert()
    {
        var sessions = new PendingSessionSource();
        using var context = Context(sessions, new CountingRunSource());

        var pane = context.Render<SessionsPane>();

        var placeholder = pane.Find("[data-testid='sessions-loading']");

        Assert.NotEmpty(placeholder.QuerySelectorAll(".skeleton"));
        Assert.Equal("true", placeholder.GetAttribute("aria-hidden"));
        Assert.Null(placeholder.GetAttribute("role"));
        Assert.DoesNotContain("app-error-message", placeholder.ClassList);
        Assert.DoesNotContain(pane.FindComponents<Alert>(), alert => alert.Instance.TestId == "sessions-loading");
        Assert.DoesNotContain("Reading the sessions", pane.Markup, StringComparison.Ordinal);

        sessions.Complete([Session()]);

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-loading']"));
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
        });
    }

    /// <summary>A window can close while its first read is out, when the window's services can no
    /// longer be asked for anything. The read is held at the loops, with the session requests and
    /// the questions still to come, and still lands.</summary>
    [Fact]
    public async Task The_first_read_finishes_once_the_windows_services_are_gone()
    {
        var loops = new InMemoryLoopRegister();
        await loops.CheckInAsync(
            new LoopCheckIn("5905cf2d", LoopKind.Dispatcher, LoopActivity.Listening, HeartbeatMinutes: 5, LoopHeldWork.None, Noon),
            TestContext.Current.CancellationToken);
        var processes = new GatedSessionSource();
        var gate = processes.HoldNextRead();
        var monitor = new LoopSessionMonitor(loops, processes);
        var requests = new InMemorySessionRequestStore();
        var questions = new HeldWaitingQuestions();
        var windowClosed = false;

        // Transient, so each ask reaches the closed window. A provider really disposed would also
        // stop bUnit creating the components the finished read draws.
        T WhileOpen<T>(T service) => Volatile.Read(ref windowClosed) ? throw new ObjectDisposedException(nameof(IServiceProvider)) : service;

        using var context = Context(new FlakySessionSource(unreadableReads: 0), new CountingRunSource());
        context.Services.AddTransient(_ => WhileOpen(monitor));
        context.Services.AddTransient<ISessionRequestStore>(_ => WhileOpen(requests));
        context.Services.AddTransient<IWaitingQuestionStore>(_ => WhileOpen(questions));

        var pane = context.Render<SessionsPane>();
        await Polling.WaitUntilAsync(() => Task.FromResult(processes.Reads == 1));

        Volatile.Write(ref windowClosed, true);
        gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-loading']"));
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
        });
    }

    [Fact]
    public void An_unreadable_source_is_an_alert_with_a_retry()
    {
        using var context = Context(new FlakySessionSource(unreadableReads: 1), new CountingRunSource());

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var notice = pane.Find("[data-testid='sessions-unreadable']");

            Assert.Equal("alert", notice.GetAttribute("role"));
            Assert.Equal("Retry", notice.QuerySelector("[data-testid='sessions-unreadable-retry']")!.TextContent.Trim());
        });
    }

    [Fact]
    public void Retry_asks_both_sources_again_and_a_clean_read_clears_the_alert()
    {
        var sessions = new FlakySessionSource(unreadableReads: 1);
        var runs = new CountingRunSource();
        using var context = Context(sessions, runs);

        var pane = context.Render<SessionsPane>();
        pane.WaitForElement("[data-testid='sessions-unreadable-retry']");

        Assert.Equal(1, sessions.Reads);
        Assert.Equal(1, runs.Reads);

        pane.Find("[data-testid='sessions-unreadable-retry']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, sessions.Reads);
            Assert.Equal(2, runs.Reads);
            Assert.Empty(pane.FindAll("[data-testid='sessions-unreadable']"));
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
        });
    }

    /// <summary>A session asked for and not found is news about the request, not
    /// a failure of the read, so it stays a polite status beside the alert.</summary>
    [Fact]
    public void The_focus_notice_stays_a_status()
    {
        using var context = Context(new FlakySessionSource(unreadableReads: 0), new CountingRunSource());

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.FocusSessionId, "not-here"));

        pane.WaitForAssertion(() =>
            Assert.Equal("status", pane.Find("[data-testid='sessions-focus-missing']").GetAttribute("role")));
    }

    /// <summary>A refresh of a populated list keeps its rows and marks the region busy,
    /// and Refresh is busy rather than disabled, so focus stays on it; a second press
    /// while the read is out sends no second read (Scoped Loading, Busy Actions).</summary>
    [Fact]
    public void A_refresh_keeps_the_rows_and_refresh_is_busy_until_the_read_lands()
    {
        var sessions = new GatedSessionSource();
        using var context = Context(sessions, new CountingRunSource());

        var pane = context.Render<SessionsPane>();
        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("[data-testid='sessions-row']")));

        var gate = sessions.HoldNextRead();
        pane.Find("[data-testid='sessions-refresh']").Click();

        pane.WaitForAssertion(() =>
        {
            var refresh = pane.Find("[data-testid='sessions-refresh']");
            Assert.Equal("true", refresh.GetAttribute("aria-busy"));
            Assert.Equal("true", refresh.GetAttribute("aria-disabled"));
            Assert.False(refresh.HasAttribute("disabled"));
            Assert.Contains("Refresh", refresh.TextContent, StringComparison.Ordinal);

            Assert.Equal("true", pane.Find("#sessions-content").GetAttribute("aria-busy"));
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-loading']"));
        });

        pane.Find("[data-testid='sessions-refresh']").Click();
        gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Null(pane.Find("[data-testid='sessions-refresh']").GetAttribute("aria-busy"));
            Assert.Null(pane.Find("#sessions-content").GetAttribute("aria-busy"));
        });
        Assert.Equal(2, sessions.Reads);
    }

    /// <summary>Update records pressed while a Refresh is out does not lose its own
    /// read: the Refresh may have started before the records were written, so one more
    /// read is queued behind it rather than dropped or raced.</summary>
    [Fact]
    public void Update_records_during_a_refresh_reads_again_after_it()
    {
        var sessions = new GatedSessionSource();
        var keeper = new ScriptedKeeper();
        using var context = Context(sessions, new CountingRunSource());
        context.Services.AddSingleton<ISessionRecordKeeper>(keeper);

        var pane = context.Render<SessionsPane>();
        pane.WaitForAssertion(() =>
        {
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
            Assert.Null(pane.Find("[data-testid='sessions-refresh']").GetAttribute("aria-busy"));
        });

        var gate = sessions.HoldNextRead();
        pane.Find("[data-testid='sessions-refresh']").Click();

        // The Refresh's read starts on the pool and is held at the gate, so no render
        // follows the source counting it — wait on the source, not on the pane, which
        // re-checks only when it renders.
        Assert.True(SpinWait.SpinUntil(() => sessions.Reads == 2, TimeSpan.FromSeconds(5)));

        pane.Find("[data-testid='sessions-update-records']").Click();

        // The keeper answers on the pool and the pane asks for its read back on the
        // dispatcher, which no render reports while the Refresh is held — so wait for
        // the keeper, then for its continuation to have queued a read behind the held
        // Refresh, which no markup shows either.
        Assert.True(SpinWait.SpinUntil(() => keeper.Everything > 0, TimeSpan.FromSeconds(5)));
        Assert.True(SpinWait.SpinUntil(() => ReadQueued(pane.Instance), TimeSpan.FromSeconds(5)));
        Assert.Equal(2, sessions.Reads);

        gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(3, sessions.Reads);
            Assert.Null(pane.Find("[data-testid='sessions-refresh']").GetAttribute("aria-busy"));
            Assert.Null(pane.Find("[data-testid='sessions-update-records']").GetAttribute("aria-busy"));
            Assert.Equal("status", pane.Find("[data-testid='sessions-records-updated']").GetAttribute("role"));
        });
    }

    /// <summary>A record folder that cannot be written is said as a failure and the
    /// button comes back, rather than the page's error boundary taking the screen
    /// (Busy Actions, Failure).</summary>
    [Fact]
    public void An_update_that_cannot_write_the_records_says_so_and_restores_the_button()
    {
        var keeper = new ScriptedKeeper { Fails = new IOException("The folder is read-only.") };
        using var context = Context(new GatedSessionSource(), new CountingRunSource());
        context.Services.AddSingleton<ISessionRecordKeeper>(keeper);

        var pane = context.Render<SessionsPane>();
        pane.WaitForAssertion(() => Assert.Null(pane.Find("[data-testid='sessions-refresh']").GetAttribute("aria-busy")));

        pane.Find("[data-testid='sessions-update-records']").Click();

        pane.WaitForAssertion(() =>
        {
            var notice = pane.Find("[data-testid='sessions-records-updated']");
            Assert.Equal("alert", notice.GetAttribute("role"));
            Assert.Contains("The folder is read-only.", notice.TextContent, StringComparison.Ordinal);

            var update = pane.Find("[data-testid='sessions-update-records']");
            Assert.Null(update.GetAttribute("aria-busy"));
            Assert.Null(update.GetAttribute("aria-disabled"));
        });
    }

    /// <summary>Whether the pane has a read queued behind the one in flight — its
    /// private <c>_readAgain</c>, the one trace the queued read leaves before it runs.</summary>
    private static bool ReadQueued(SessionsPane pane) =>
        (bool)(typeof(SessionsPane).GetField("_readAgain", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("SessionsPane no longer has a _readAgain field; this wait needs the queued-read flag it renamed."))
            .GetValue(pane)!;

    private static BunitContext Context(IAgentSessionSource sessions, IDeliveryRunSource runs)
    {
        var context = new BunitContext();
        context.Services.AddSingleton(sessions);
        context.Services.AddSingleton(runs);
        return context;
    }

    private static AgentSession Session() =>
        new(
            Id: "5905cf2d",
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: "keen-bose-667825",
            WorkingFolder: @"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825",
            Repository: null,
            Branch: "claude/desktop-session-area",
            StartedAt: Noon.AddHours(-2),
            LastActivityAt: Noon.AddMinutes(-3),
            State: AgentSessionState.Running,
            TurnCount: 12,
            Origin: AgentSessionOrigin.Local);

    /// <summary>A source whose first read has not come back.</summary>
    // Differs from StubSessionSource: its first reading answers only when the test completes it.
    private sealed class PendingSessionSource : IAgentSessionSource
    {
        private readonly TaskCompletionSource<AgentSessionCatalog> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            GetSessionsAsync(cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) => _answer.Task;

        public void Complete(IReadOnlyList<AgentSession> sessions) =>
            _answer.SetResult(new AgentSessionCatalog(sessions, [], sessions.Count));
    }

    /// <summary>A source that cannot read Copilot's folder for its first
    /// <c>unreadableReads</c> reads, and reads it cleanly after.</summary>
    // Differs from StubSessionSource: cannot read Copilot's folder for its first few readings.
    private sealed class FlakySessionSource(int unreadableReads) : IAgentSessionSource
    {
        public int Reads { get; private set; }

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            GetSessionsAsync(cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default)
        {
            Reads++;

            IReadOnlyList<string> unreadable = Reads <= unreadableReads ? ["Copilot"] : [];
            return Task.FromResult(new AgentSessionCatalog([Session()], unreadable, 1));
        }
    }

    /// <summary>A source that answers at once until told to hold its next read.</summary>
    // Differs from StubSessionSource: can hold its next reading until the test releases it.
    private sealed class GatedSessionSource : IAgentSessionSource
    {
        private TaskCompletionSource? _gate;
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public TaskCompletionSource HoldNextRead() =>
            _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            GetSessionsAsync(cancellationToken);

        public async Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _reads);

            if (_gate is { } gate) await gate.Task;

            return new AgentSessionCatalog([Session()], [], 1);
        }
    }

    /// <summary>A keeper that answers the opening's small update at once, counts the
    /// button's, and fails the button's when told to.</summary>
    private sealed class ScriptedKeeper : ISessionRecordKeeper
    {
        private int _everything;

        public int Everything => Volatile.Read(ref _everything);

        public Exception? Fails { get; init; }

        public Task<SessionRecordUpdate> UpdateAsync(bool everything, CancellationToken cancellationToken = default)
        {
            if (!everything) return Task.FromResult(SessionRecordUpdate.None);

            Interlocked.Increment(ref _everything);

            return Fails is { } failure
                ? Task.FromException<SessionRecordUpdate>(failure)
                : Task.FromResult(new SessionRecordUpdate(0, 1));
        }
    }

    private sealed class CountingRunSource : IDeliveryRunSource
    {
        public int Reads { get; private set; }

        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(new DeliveryRunCatalog([], []));
        }
    }
}
