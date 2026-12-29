using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Feedback;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// The plan's queue icon on a roadmap item and the waiting chip in its dialog (local ADR
/// 0094 §2): beside a copy of the stored tag, a plan request for the item's tag in its
/// first repository with a clone folder, disabled with the reason when none has one,
/// the chip through the open states with Cancel while Requested, and no icon or chip
/// with the switch off — the copy stays.
/// </summary>
public sealed class RoadmapPlanSessionTests : RoadmapBandHarness
{
    private const string Queue = "[data-testid='roadmap-editor-queue-session']";

    private readonly FakePlanSessionRequests _queue = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ToastChannel _toasts = new();

    private IRenderedComponent<RoadmapBand> Band(BunitContext context, ClosingWindow? window = null)
    {
        context.Services.AddSingleton<IPlanSessionRequests>(_queue);
        context.Services.AddSingleton<TimeProvider>(_clock);
        context.Services.AddSingleton<IToastChannel>(_toasts);
        window?.Add<IToastChannel>(context.Services, _toasts);

        var band = context.Render<RoadmapBand>();
        band.WaitForElement("[data-testid='roadmap-timeline']");
        return band;
    }

    private async Task<(Guid Id, string Tag)> PlannedAsync(params string[] repositories)
    {
        Configure("JSdotNet/Backlog", "JSdotNet/Fincent");

        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Session dispatch",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: repositories,
            cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        return (added.Id, added.Tag);
    }

    /// <summary>The tag with its plan sigil, <c>+&lt;slug&gt;</c>: what the plan row copies and names.</summary>
    private static string Sigiled(string tag) => $"+{tag.Trim().TrimStart('+', '#')}";

    private static async Task OpenAsync(IRenderedComponent<RoadmapBand> band, Guid id)
    {
        var timeline = band.FindComponent<RoadmapTimeline>();
        await band.InvokeAsync(() => timeline.Instance.OnBarSelected.InvokeAsync(id.ToString()));
        band.WaitForElement("[data-testid='roadmap-editor']");
    }

    [Fact]
    public async Task The_queue_icon_sits_beside_the_plan_copy_and_names_the_plan_and_repository()
    {
        var (id, tag) = await PlannedAsync("fincent", "backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        var plan = band.Find("[data-testid='roadmap-editor-plan']");
        var copy = plan.QuerySelector("[data-testid='roadmap-editor-copy-plan']");
        var queue = plan.QuerySelector(Queue);
        Assert.NotNull(copy);
        Assert.NotNull(queue);
        Assert.Same(copy, queue.ParentElement!.PreviousElementSibling);
        Assert.NotNull(queue.QuerySelector("svg.list-end-icon"));

        var label = $"Queue a session for the {Sigiled(tag)} plan in JSdotNet/Backlog";
        Assert.Equal(label, queue.GetAttribute("aria-label"));
        Assert.Equal(label, queue.GetAttribute("title"));
        Assert.False(queue.HasAttribute("disabled"));
        Assert.False(queue.HasAttribute("aria-describedby"));
        Assert.Empty(band.FindAll("[data-testid='roadmap-editor-start-session']"));
    }

    [Fact]
    public async Task Queuing_asks_for_the_plan_in_the_first_repository_with_a_clone_folder()
    {
        var (id, tag) = await PlannedAsync("fincent", "backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        band.Find(Queue).Click();

        band.WaitForAssertion(() =>
        {
            Assert.Equal((tag.TrimStart('+'), "JSdotNet/Backlog", @"D:\Repos\Backlog"), Assert.Single(_queue.Asked));
            Assert.Contains("Waiting for a session", band.Find("[data-testid='roadmap-editor-session-chip']").TextContent, StringComparison.Ordinal);
            Assert.Empty(band.FindAll(Queue));
            Assert.NotEmpty(band.FindAll("[data-testid='roadmap-editor-copy-plan']"));
        });
    }

    [Fact]
    public async Task The_copy_copies_the_tag_with_its_plan_sigil()
    {
        var (id, tag) = await PlannedAsync("backlog");

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        var button = band.Find("[data-testid='roadmap-editor-copy-plan-button']");
        Assert.Equal($"Copy {Sigiled(tag)}", button.GetAttribute("aria-label"));
        button.Click();

        band.WaitForAssertion(() =>
            Assert.Equal(Sigiled(tag), Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]));
    }

    [Fact]
    public async Task While_the_press_is_on_its_way_the_icon_stays_focusable_and_says_it_is_busy()
    {
        var (id, _) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        _queue.Gate = new TaskCompletionSource();

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        band.Find(Queue).Click();

        band.WaitForAssertion(() =>
        {
            var queue = band.Find(Queue);
            Assert.Equal("true", queue.GetAttribute("aria-busy"));
            Assert.Equal("true", queue.GetAttribute("aria-disabled"));
            Assert.False(queue.HasAttribute("disabled"));
        });

        band.Find(Queue).Click();
        _queue.Gate.SetResult();

        band.WaitForAssertion(() =>
        {
            Assert.Single(_queue.Asked);
            Assert.Empty(band.FindAll(Queue));
        });
    }

    [Fact]
    public async Task With_no_clone_folder_it_is_disabled_and_names_the_folders_missing()
    {
        var (id, tag) = await PlannedAsync("backlog", "fincent");

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        var queue = band.Find(Queue);
        Assert.True(queue.HasAttribute("disabled"));
        Assert.Equal($"Queue a session for the {Sigiled(tag)} plan", queue.GetAttribute("aria-label"));

        var reason = "No clone folder is set for JSdotNet/Backlog or JSdotNet/Fincent. Set one in Settings › Repositories to start a session there.";
        Assert.Equal(reason, queue.GetAttribute("title"));
        Assert.Equal(reason, band.Find("[data-testid='roadmap-editor-queue-session-wrapper']").GetAttribute("title"));

        var described = band.Find("[data-testid='roadmap-editor-queue-session-reason']");
        Assert.Equal(reason, described.TextContent);
        Assert.Contains("sr-only", described.ClassList);
        Assert.Equal(described.Id, queue.GetAttribute("aria-describedby"));
    }

    [Fact]
    public async Task With_the_switch_off_only_the_copy_is_offered()
    {
        var (id, tag) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        _queue.IsOffered = false;
        _queue.Open[tag.TrimStart('+')] = new(Guid.NewGuid(), PlanSessionRequestState.Requested, "JSdotNet/Backlog", DateTimeOffset.UnixEpoch);

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        Assert.NotEmpty(band.FindAll("[data-testid='roadmap-editor-copy-plan']"));
        Assert.Empty(band.FindAll(Queue));
        Assert.Empty(band.FindAll("[data-testid='roadmap-editor-session-request']"));
    }

    [Theory]
    [InlineData(PlanSessionRequestState.Requested, true)]
    [InlineData(PlanSessionRequestState.Claimed, false)]
    [InlineData(PlanSessionRequestState.Started, false)]
    public async Task The_chip_shows_while_the_request_is_open_and_Cancel_only_while_Requested(PlanSessionRequestState state, bool cancellable)
    {
        var (id, tag) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        _queue.Open[tag.TrimStart('+')] = new(Guid.NewGuid(), state, "JSdotNet/Backlog", DateTimeOffset.UnixEpoch);

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        band.WaitForAssertion(() =>
        {
            Assert.Contains("Waiting for a session", band.Find("[data-testid='roadmap-editor-session-chip']").TextContent, StringComparison.Ordinal);
            Assert.Equal(cancellable, band.FindAll("[data-testid='roadmap-editor-session-cancel']").Count == 1);
            Assert.Empty(band.FindAll(Queue));
            Assert.Empty(band.FindAll("[data-testid='roadmap-editor-queue-session-reason']"));
        });
    }

    [Fact]
    public async Task Cancel_withdraws_the_request_and_the_chip_goes_when_the_session_links()
    {
        var (id, tag) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        var requestId = Guid.NewGuid();
        _queue.Open[tag.TrimStart('+')] = new(requestId, PlanSessionRequestState.Requested, "JSdotNet/Backlog", DateTimeOffset.UnixEpoch);

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        band.WaitForElement("[data-testid='roadmap-editor-session-cancel']").Click();

        band.WaitForAssertion(() =>
        {
            Assert.Equal([requestId], _queue.Cancelled);
            Assert.Empty(band.FindAll("[data-testid='roadmap-editor-session-request']"));
            Assert.NotEmpty(band.FindAll(Queue));
        });

        // Queued again, picked up, linked: the poll follows it to the end.
        band.Find(Queue).Click();
        band.WaitForElement("[data-testid='roadmap-editor-session-chip']");
        _queue.Open.Clear();
        _clock.Advance(RoadmapSessionRequests.PollInterval);

        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid='roadmap-editor-session-request']")));
    }

    [Fact]
    public async Task Queuing_says_so_in_a_toast_as_the_Tasks_pane_does()
    {
        var (id, _) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");

        using var context = Context();
        var band = Band(context);
        await OpenAsync(band, id);

        band.Find(Queue).Click();

        band.WaitForAssertion(() =>
        {
            var toast = Assert.Single(_toasts.Visible);
            Assert.Equal("Asked for a session in JSdotNet/Backlog.", toast.Message);
            Assert.Equal(ToastSeverity.Info, toast.Severity);
            Assert.Equal("plan-session-request-queued", toast.TestId);
        });
    }

    /// <summary>The window can close while the request is on its way. The toast is still published,
    /// and nothing fails.</summary>
    [Fact]
    public async Task A_request_accepted_after_the_window_closed_still_says_so()
    {
        var (id, _) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        _queue.Gate = new TaskCompletionSource();

        using var context = Context();
        var window = new ClosingWindow();
        var band = Band(context, window);
        await OpenAsync(band, id);
        band.Find(Queue).Click();
        band.WaitForAssertion(() => Assert.Single(_queue.Asked));

        window.Close();
        _queue.Gate.SetResult();
        // Polled: the band redraws before the toast is published, and need not after.
        await Polling.WaitUntilAsync(() => Task.FromResult(
            _toasts.Visible.Count > 0 || context.Renderer.UnhandledException.IsCompleted));

        await ClosingWindow.AssertNoRedrawFailedAsync(context);
        Assert.Equal("Asked for a session in JSdotNet/Backlog.", Assert.Single(_toasts.Visible).Message);
    }

    [Theory]
    [InlineData(PlanSessionRequestState.Requested, "no dispatcher has picked the request up yet")]
    [InlineData(PlanSessionRequestState.Claimed, "a dispatcher is starting it")]
    [InlineData(PlanSessionRequestState.Started, "started, not yet linked to the plan")]
    public async Task A_plan_waiting_for_a_session_marks_its_bar_and_says_which_state_it_is_in(PlanSessionRequestState state, string said)
    {
        var (id, tag) = await PlannedAsync("backlog");
        _queue.Open[tag.TrimStart('+')] = new(Guid.NewGuid(), state, "JSdotNet/Backlog", DateTimeOffset.UnixEpoch);

        using var context = Context();
        var band = Band(context);

        band.WaitForAssertion(() =>
        {
            var bar = band.Find($"[data-roadmap-bar='{id}']");
            Assert.NotNull(bar.QuerySelector(".roadmap-bar__waiting"));

            var line = $"Waiting for a session in JSdotNet/Backlog — {said}";
            var body = bar.QuerySelector(".roadmap-bar__body")!;
            Assert.Contains(line, body.GetAttribute("title"), StringComparison.Ordinal);
            Assert.Contains(line, body.QuerySelector(".sr-only")!.TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task The_mark_comes_with_the_press_and_goes_within_a_poll_of_the_session_linking()
    {
        var (id, tag) = await PlannedAsync("backlog");
        RepositorySettings.SetCloneDirectory("backlog", @"D:\Repos\Backlog");
        var waiting = $"[data-roadmap-bar='{id}'] .roadmap-bar__waiting";

        using var context = Context();
        var band = Band(context);
        Assert.Empty(band.FindAll(waiting));

        await OpenAsync(band, id);
        band.Find(Queue).Click();
        band.WaitForAssertion(() => Assert.NotEmpty(band.FindAll(waiting)));

        _queue.Open.Remove(tag.TrimStart('+'));
        _clock.Advance(RoadmapSessionRequests.PollInterval);

        band.WaitForAssertion(() => Assert.Empty(band.FindAll(waiting)));
    }

    [Fact]
    public async Task With_the_switch_off_no_bar_is_marked()
    {
        var (id, tag) = await PlannedAsync("backlog");
        _queue.IsOffered = false;
        _queue.Open[tag.TrimStart('+')] = new(Guid.NewGuid(), PlanSessionRequestState.Requested, "JSdotNet/Backlog", DateTimeOffset.UnixEpoch);

        using var context = Context();
        var band = Band(context);

        Assert.NotNull(band.Find($"[data-roadmap-bar='{id}']"));
        Assert.Empty(band.FindAll(".roadmap-bar__waiting"));
    }

    [Fact]
    public void An_absent_item_offers_nothing()
    {
        Assert.Null(PlanSessionOffer.For(null, _ => null));
    }

    [Fact]
    public void An_item_naming_no_repository_says_so()
    {
        var item = new RoadmapItemDto(Guid.NewGuid(), "Plan", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 9), PlanningPriority.Medium, [], null, null, [], Tag: "+plan");

        var offer = PlanSessionOffer.For(item, _ => null);

        Assert.Equal("plan", offer!.Tag);
        Assert.Equal(PlanSessionOffer.NoRepository, offer.DisabledReason);
    }

    /// <summary>The plan queue, in memory.</summary>
    private sealed class FakePlanSessionRequests : IPlanSessionRequests
    {
        public bool IsOffered { get; set; } = true;

        public Dictionary<string, PlanSessionRequest> Open { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<(string Tag, string Repository, string CloneFolder)> Asked { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        /// <summary>When set, a request waits on it, holding the press on its way.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public Task<IReadOnlyDictionary<string, PlanSessionRequest>> OpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, PlanSessionRequest>>(new Dictionary<string, PlanSessionRequest>(Open, StringComparer.OrdinalIgnoreCase));

        public async Task<PlanSessionRequest> RequestAsync(string planTag, string repository, string cloneFolder, CancellationToken cancellationToken = default)
        {
            Asked.Add((planTag, repository, cloneFolder));
            if (Gate is { } gate) await gate.Task;

            var request = new PlanSessionRequest(Guid.NewGuid(), PlanSessionRequestState.Requested, repository, DateTimeOffset.UnixEpoch);
            Open[planTag] = request;
            return request;
        }

        public Task<bool> CancelAsync(Guid requestId, CancellationToken cancellationToken = default)
        {
            var held = Open.FirstOrDefault(pair => pair.Value.Id == requestId);
            if (held.Value is not { State: PlanSessionRequestState.Requested }) return Task.FromResult(false);

            Cancelled.Add(requestId);
            Open.Remove(held.Key);
            return Task.FromResult(true);
        }
    }
}
