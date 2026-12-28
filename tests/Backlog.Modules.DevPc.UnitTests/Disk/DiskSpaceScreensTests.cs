using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Disk;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// The disk space screens (.devbook/domain/dev-pc-management/features.md#disk-space) over the service
/// the hosts compose, on the harness's simulated PC: D: at 60 GB free of 500 GB under its 15% limit,
/// four worktrees that can go, <c>amber-lynx-2f6d</c> in use, two kept by the script, and
/// <c>calm-birch-d35e</c>'s first removal failing.
/// </summary>
public sealed class DiskSpaceScreensTests : IDisposable
{
    private const long Gb = 1_000_000_000;

    private static readonly string[] CanGo = ["quiet-otter-41c2", "brave-finch-9a07", "calm-birch-d35e", "swift-heron-70b8"];

    private readonly TemporaryDirectory _temp = new("devpcs-disk-screens");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_low_drive_is_the_first_needs_you_row_and_is_counted_in_the_heading()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out var disk);
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var overview = context.Render<DevPcsOverviewScreen>();

        overview.WaitForAssertion(() =>
            Assert.Equal("One thing needs you", overview.Find("[data-testid=devpcs-overview-heading]").TextContent.Trim()));
        var row = overview.Find("[data-testid=devpcs-overview-drives] > .devpcs-row");
        Assert.Equal("devpcs-need-disk-d", row.GetAttribute("data-testid"));
        Assert.Equal("Drive D: is running out of space", row.QuerySelector(".devpcs-row__name")!.TextContent.Trim());
        Assert.Equal("60 GB free, 12%. You can free 38.4 GB.", row.QuerySelector(".devpcs-quiet")!.TextContent.Trim());
        Assert.Equal("Free up space", overview.Find("[data-testid=devpcs-need-disk-d-act]").TextContent.Trim());
    }

    [Fact]
    public async Task Without_a_low_drive_the_overview_has_no_disk_row()
    {
        var roomy = new SimulatedDisk([new DriveSpace("C:", 230 * Gb, 1_000 * Gb), new DriveSpace("D:", 200 * Gb, 500 * Gb)], [], _time, TimeSpan.Zero);
        using var context = Context(roomy, out var disk);
        await disk.CheckAsync(TestContext.Current.CancellationToken);

        var overview = context.Render<DevPcsOverviewScreen>();

        overview.WaitForAssertion(() =>
            Assert.Equal("Nothing needs you", overview.Find("[data-testid=devpcs-overview-heading]").TextContent.Trim()));
        Assert.Empty(overview.FindAll("[data-testid=devpcs-overview-drives]"));
    }

    [Fact]
    public void The_list_shows_each_drive_against_its_limit()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));

        Assert.Equal("Drive D: is running out of space", screen.Find("[data-testid=devpcs-disk-heading]").TextContent.Trim());
        Assert.Equal("You can free 38.4 GB by removing worktrees you no longer need.", screen.Find("[data-testid=devpcs-disk-lead]").TextContent.Trim());
        Assert.Equal("D: 60 GB free of 500 GB", screen.Find("[data-testid=devpcs-drive-d] .devpcs-drive__label").TextContent.Trim());
        Assert.Equal("12%, below your limit of 15%", screen.Find("[data-testid=devpcs-drive-d] .devpcs-drive__caption").TextContent.Trim());
        Assert.Equal("C: 230 GB free of 1,000 GB", screen.Find("[data-testid=devpcs-drive-c] .devpcs-drive__label").TextContent.Trim());
        Assert.Equal("23%", screen.Find("[data-testid=devpcs-drive-c] .devpcs-drive__caption").TextContent.Trim());
    }

    [Fact]
    public void The_lead_does_not_promise_space_on_a_low_drive_whose_worktrees_are_elsewhere()
    {
        var simulated = new SimulatedDisk(
            [new DriveSpace("C:", 50 * Gb, 1_000 * Gb), new DriveSpace("D:", 200 * Gb, 500 * Gb)],
            [new WorktreeCandidate(@"D:\worktrees\Backlog\fix", @"D:\Repos\Backlog", "fix", WorktreeVerdict.Removable, "Branch is merged", 2 * Gb, _time.GetUtcNow().AddDays(-3))],
            _time,
            TimeSpan.Zero);
        using var context = Context(simulated, out _);
        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() => Assert.Equal(
            "No worktree on C: can go now. You can free 2.0 GB on D:.",
            screen.Find("[data-testid=devpcs-disk-lead]").TextContent.Trim()));
    }

    [Fact]
    public void Every_worktree_that_can_go_starts_ticked_and_the_button_counts_the_ticked()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));

        Assert.Equal("Can be removed: 4", screen.Find("#devpcs-disk-go").TextContent.Trim());
        Assert.All(CanGo, name => Assert.True(screen.Find($"[data-testid=devpcs-disk-pick-{name}] input").HasAttribute("checked")));
        Assert.Equal("Remove 4 worktrees", screen.Find("[data-testid=devpcs-disk-remove]").TextContent.Trim());

        Tick(screen, "[data-testid=devpcs-disk-pick-brave-finch-9a07] input", false);

        screen.WaitForAssertion(() =>
            Assert.Equal("Remove 3 worktrees", screen.Find("[data-testid=devpcs-disk-remove]").TextContent.Trim()));
    }

    [Fact]
    public void A_worktree_in_use_stays_with_its_reason()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-kept]")));

        Assert.Equal("Stays on this PC: 3", screen.Find("#devpcs-disk-stay").TextContent.Trim());
        var inUse = screen.Find("[data-testid=devpcs-disk-kept-amber-lynx-2f6d]");
        Assert.Contains(WorktreeCandidate.InUseReason, inUse.TextContent, StringComparison.Ordinal);
        Assert.Contains("11.3 GB", inUse.TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid=devpcs-disk-pick-amber-lynx-2f6d]"));
    }

    [Fact]
    public void The_confirmation_lists_each_path_and_size_what_it_frees_and_the_three_notes()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = OpenConfirmation(context);

        Assert.Equal("Remove these 4 worktrees?", screen.Find("[data-testid=devpcs-disk-confirm-heading]").TextContent.Trim());
        Assert.Equal("This frees 38.4 GB on D: and cannot be undone.", screen.Find("[data-testid=devpcs-disk-confirm-lead]").TextContent.Trim());
        var items = screen.FindAll("[data-testid=devpcs-disk-confirm-list] .devpcs-item").Select(item => item.TextContent.Trim()).ToList();
        Assert.Equal(
            [
                @"D:\worktrees\Backlog\quiet-otter-41c2 12.1 GB",
                @"D:\worktrees\Backlog\brave-finch-9a07 10.4 GB",
                @"D:\worktrees\Backlog\calm-birch-d35e 9.0 GB",
                @"D:\worktrees\devbook\swift-heron-70b8 6.9 GB"
            ],
            items.Select(item => string.Join(' ', item.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal(3, screen.FindAll("[data-testid=devpcs-disk-confirm-notes] li").Count);
    }

    [Fact]
    public void Keep_them_goes_back_and_removes_nothing()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _, out var script);
        var screen = OpenConfirmation(context);

        Press(screen, "[data-testid=devpcs-disk-keep]");

        Assert.NotNull(screen.WaitForElement("[data-testid=devpcs-disk-removable]"));
        Assert.Empty(script.Removed);
    }

    [Fact]
    public void The_confirm_press_passes_exactly_the_ticked_worktrees()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _, out var script);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Tick(screen, "[data-testid=devpcs-disk-pick-brave-finch-9a07] input", false);
        Press(screen, "[data-testid=devpcs-disk-remove]");

        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-done]")));
        Assert.Equal(
            [@"D:\worktrees\Backlog\quiet-otter-41c2", @"D:\worktrees\Backlog\calm-birch-d35e", @"D:\worktrees\devbook\swift-heron-70b8"],
            script.Removed);
    }

    [Fact]
    public void The_done_screen_shows_the_space_freed_the_drive_before_and_after_and_what_was_not_removed()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = OpenConfirmation(context);

        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-done]")));
        Assert.Equal("29.4 GB is free again", screen.Find("[data-testid=devpcs-disk-done-heading]").TextContent.Trim());
        Assert.Equal("3 of 4 worktrees are removed. D: is above your limit.", screen.Find("[data-testid=devpcs-disk-done-lead]").TextContent.Trim());
        Assert.Equal("D: 89.4 GB free of 500 GB", screen.Find("[data-testid=devpcs-drive-d] .devpcs-drive__label").TextContent.Trim());
        Assert.Equal("18%, was 12%", screen.Find("[data-testid=devpcs-drive-d] .devpcs-drive__caption").TextContent.Trim());
        var left = screen.Find("[data-testid=devpcs-disk-left-calm-birch-d35e]");
        Assert.Contains(SimulatedDisk.FailureReason, left.TextContent, StringComparison.Ordinal);
        Assert.Equal("Try again", screen.Find("[data-testid=devpcs-disk-retry-calm-birch-d35e]").TextContent.Trim());
        Assert.Equal(3, screen.FindAll("[data-testid=devpcs-disk-removed] .devpcs-item").Count);
        Assert.Equal("Back to the overview", screen.Find("[data-testid=devpcs-disk-back]").TextContent.Trim());
    }

    [Fact]
    public void Try_again_removes_the_worktree_left_and_adds_it_to_what_came_free()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = OpenConfirmation(context);
        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");
        Press(screen, "[data-testid=devpcs-disk-retry-calm-birch-d35e]");

        screen.WaitForAssertion(() =>
            Assert.Equal("38.4 GB is free again", screen.Find("[data-testid=devpcs-disk-done-heading]").TextContent.Trim()));
        Assert.Equal("4 of 4 worktrees are removed. D: is above your limit.", screen.Find("[data-testid=devpcs-disk-done-lead]").TextContent.Trim());
        Assert.Empty(screen.FindAll("[data-testid=devpcs-disk-left-calm-birch-d35e]"));
    }

    [Fact]
    public void Back_to_the_overview_raises_open_overview()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var opened = 0;
        var screen = context.Render<DevPcsDiskScreen>(parameters => parameters.Add(p => p.OpenOverview, () => opened++));
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Press(screen, "[data-testid=devpcs-disk-remove]");
        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        Press(screen, "[data-testid=devpcs-disk-back]");

        screen.WaitForAssertion(() => Assert.Equal(1, opened));
    }

    [Fact]
    public async Task A_listing_that_ends_while_the_confirmation_is_open_keeps_the_persons_choice()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out var disk, out var script);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Tick(screen, "[data-testid=devpcs-disk-pick-brave-finch-9a07] input", false);
        screen.WaitForAssertion(() =>
            Assert.Equal("Remove 3 worktrees", screen.Find("[data-testid=devpcs-disk-remove]").TextContent.Trim()));
        Press(screen, "[data-testid=devpcs-disk-remove]");
        screen.WaitForElement("[data-testid=devpcs-disk-confirm]");

        script.Appeared = new WorktreeCandidate(
            @"D:\worktrees\Backlog\late-comer", @"D:\Repos\Backlog", "late-comer", WorktreeVerdict.Removable, "Branch is merged", 2 * Gb, _time.GetUtcNow().AddDays(-3));
        _time.Advance(TimeSpan.FromMinutes(5));
        var listed = await disk.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(5, listed.Removable.Count);

        // The screen takes the listing on its dispatcher; this returns once it has.
        await screen.InvokeAsync(() => { });

        Assert.Equal("Remove these 3 worktrees?", screen.Find("[data-testid=devpcs-disk-confirm-heading]").TextContent.Trim());
        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-done]")));
        Assert.Equal(
            [@"D:\worktrees\Backlog\quiet-otter-41c2", @"D:\worktrees\Backlog\calm-birch-d35e", @"D:\worktrees\devbook\swift-heron-70b8"],
            script.Removed);
    }

    [Fact]
    public async Task A_new_listing_keeps_an_untick_on_the_list()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out var disk);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Tick(screen, "[data-testid=devpcs-disk-pick-brave-finch-9a07] input", false);

        _time.Advance(TimeSpan.FromMinutes(5));
        await disk.ListAsync(TestContext.Current.CancellationToken);

        screen.WaitForAssertion(() =>
            Assert.Equal("Remove 3 worktrees", screen.Find("[data-testid=devpcs-disk-remove]").TextContent.Trim()));
        Assert.False(screen.Find("[data-testid=devpcs-disk-pick-brave-finch-9a07] input").HasAttribute("checked"));
    }

    [Fact]
    public void Two_worktrees_left_with_the_same_folder_name_are_labelled_by_their_own_headings()
    {
        WorktreeCandidate Fix(string repository) =>
            new($@"D:\worktrees\{repository}\fix", $@"D:\Repos\{repository}", "fix", WorktreeVerdict.Removable, "Branch is merged", 2 * Gb, _time.GetUtcNow().AddDays(-3));
        var simulated = new SimulatedDisk([new DriveSpace("D:", 60 * Gb, 500 * Gb)], [Fix("Backlog"), Fix("devbook")], _time, TimeSpan.Zero, [@"D:\worktrees\Backlog\fix", @"D:\worktrees\devbook\fix"]);
        using var context = Context(simulated, out _);
        var screen = OpenConfirmation(context);

        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        screen.WaitForAssertion(() => Assert.Equal(2, screen.FindAll(".devpcs-disk__left").Count));
        var labelledBy = screen.FindAll(".devpcs-disk__left").Select(section => section.GetAttribute("aria-labelledby")!).ToList();
        Assert.Equal(2, labelledBy.Distinct(StringComparer.Ordinal).Count());
        Assert.All(labelledBy, id => Assert.Single(screen.FindAll($"[id='{id}']")));
    }

    [Fact]
    public void Each_state_moves_focus_to_its_heading()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out _);
        var screen = OpenConfirmation(context);

        screen.WaitForAssertion(() => Assert.Equal(Reference(screen, "devpcs-disk-confirm-heading"), LastFocused(context)));

        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        screen.WaitForAssertion(() => Assert.Equal(Reference(screen, "devpcs-disk-done-heading"), LastFocused(context)));
        Assert.Equal("-1", screen.Find("[data-testid=devpcs-disk-done-heading]").GetAttribute("tabindex"));
    }

    [Fact]
    public void A_listing_that_throws_is_shown_as_the_problem()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), disk => new FailingDisk(disk, failListing: true));

        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() =>
            Assert.Contains(FailingDisk.Message, screen.Find("[data-testid=devpcs-disk-problem]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_screen_says_that_no_worktree_can_go_before_the_worktrees_were_listed()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out var disk, out var script);
        script.Problem = "The tool list names no worktree script.";
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var overview = context.Render<DevPcsOverviewScreen>();
        var screen = context.Render<DevPcsDiskScreen>();

        overview.WaitForAssertion(() =>
            Assert.Equal("60 GB free, 12%.", overview.Find("[data-testid=devpcs-need-disk-d] .devpcs-quiet").TextContent.Trim()));
        screen.WaitForAssertion(() =>
            Assert.Equal("The worktrees are not listed yet.", screen.Find("[data-testid=devpcs-disk-lead]").TextContent.Trim()));
        Assert.Contains(script.Problem, screen.Find("[data-testid=devpcs-disk-problem]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("No worktree", screen.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_low_drive_that_could_not_be_listed_is_not_said_to_have_no_worktree_that_can_go()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), out var disk, out var script);
        script.Problem = "The worktree script did not finish.";
        script.ProblemRoot = @"D:\";
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() =>
            Assert.Equal("The worktrees on D: are not listed yet.", screen.Find("[data-testid=devpcs-disk-lead]").TextContent.Trim()));
        Assert.DoesNotContain("No worktree", screen.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_listing_clears_the_problem_of_the_one_before()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), inner => new FailingDisk(inner, failListing: true), out var disk, out _);
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-problem]")));

        await disk.ListAsync(TestContext.Current.CancellationToken);

        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Assert.Empty(screen.FindAll("[data-testid=devpcs-disk-problem]"));
    }

    [Fact]
    public void A_listing_without_worktrees_does_not_lose_what_was_ticked_and_unticked()
    {
        WorktreeCandidate Merged(string name) =>
            new($@"D:\worktrees\Backlog\{name}", @"D:\Repos\Backlog", name, WorktreeVerdict.Removable, "Branch is merged", 2 * Gb, _time.GetUtcNow().AddDays(-3));
        DiskSpaceReading Listed(int minute, params WorktreeCandidate[] worktrees) =>
            DiskSpaceReading.None with { Worktrees = worktrees, ListedAt = _time.GetUtcNow().AddMinutes(minute) };
        var pushed = new PushedDisk(Listed(0, Merged("one"), Merged("two"), Merged("three")));
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), _ => pushed);
        var screen = context.Render<DevPcsDiskScreen>();
        Tick(screen, "[data-testid=devpcs-disk-pick-two] input", false);

        pushed.Push(Listed(5) with { ListProblem = "The script failed." });
        screen.WaitForAssertion(() => Assert.Empty(screen.FindAll("[data-testid=devpcs-disk-pick-one]")));
        pushed.Push(Listed(10, Merged("one"), Merged("two"), Merged("three")));

        screen.WaitForAssertion(() =>
            Assert.Equal("Remove 2 worktrees", screen.Find("[data-testid=devpcs-disk-remove]").TextContent.Trim()));
        Assert.False(screen.Find("[data-testid=devpcs-disk-pick-two] input").HasAttribute("checked"));
    }

    [Fact]
    public void A_removal_that_throws_returns_to_the_list_with_the_problem()
    {
        using var context = Context(SimulatedDisk.Sample(_time, TimeSpan.Zero), disk => new FailingDisk(disk, failListing: false));
        var screen = OpenConfirmation(context);

        Press(screen, "[data-testid=devpcs-disk-confirm-remove]");

        screen.WaitForAssertion(() =>
            Assert.Contains(FailingDisk.Message, screen.Find("[data-testid=devpcs-disk-problem]").TextContent, StringComparison.Ordinal));
        Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]"));
    }

    private static string? Reference(IRenderedComponent<DevPcsDiskScreen> screen, string testId) =>
        screen.Find($"[data-testid={testId}]").GetAttribute("blazor:elementreference");

    private static string? LastFocused(BunitContext context) =>
        context.JSInterop.Invocations
            .LastOrDefault(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal))
            .Arguments is [Microsoft.AspNetCore.Components.ElementReference reference, ..] ? reference.Id : null;

    /// <summary>Presses on the renderer's own dispatcher: a listing that ends between finding a button and
    /// pressing it would replace the button.</summary>
    private static void Press<TComponent>(IRenderedComponent<TComponent> screen, string selector)
        where TComponent : IComponent
    {
        screen.WaitForElement(selector);
        screen.InvokeAsync(() => screen.Find(selector).Click()).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="Press{TComponent}"/>
    private static void Tick<TComponent>(IRenderedComponent<TComponent> screen, string selector, bool ticked)
        where TComponent : IComponent
    {
        screen.WaitForElement(selector);
        screen.InvokeAsync(() => screen.Find(selector).Change(ticked)).GetAwaiter().GetResult();
    }

    private static IRenderedComponent<DevPcsDiskScreen> OpenConfirmation(BunitContext context)
    {
        var screen = context.Render<DevPcsDiskScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        Press(screen, "[data-testid=devpcs-disk-remove]");

        // The listing's last render may still hold the renderer, so the press can land after Click returns.
        screen.WaitForElement("[data-testid=devpcs-disk-confirm]");
        return screen;
    }

    private BunitContext Context(SimulatedDisk simulated, out DiskSpaceCoordinator disk) =>
        Context(simulated, out disk, out _);

    private BunitContext Context(SimulatedDisk simulated, out DiskSpaceCoordinator disk, out RecordingScript script) =>
        Context(simulated, coordinator => coordinator, out disk, out script);

    private BunitContext Context(SimulatedDisk simulated, Func<IDiskSpace, IDiskSpace> wrap) =>
        Context(simulated, wrap, out _, out _);

    private BunitContext Context(SimulatedDisk simulated, Func<IDiskSpace, IDiskSpace> wrap, out DiskSpaceCoordinator disk, out RecordingScript script)
    {
        var settings = new DevPcsSettingsStore(_temp.Combine("settings.json"));
        script = new RecordingScript(simulated);
        disk = new DiskSpaceCoordinator(settings, simulated, script, simulated, _time);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(wrap(disk));
        context.Services.AddSingleton<IDockerSpace>(new DockerSpaceCoordinator(SimulatedDocker.Sample(_time, TimeSpan.Zero), _time));
        context.Services.AddSingleton<IDevPcsSettingsStore>(settings);
        context.Services.AddSingleton<IDevToolService>(ToolsPaneTests.FakeDevToolService.With());
        context.Services.AddDevPcUseCases();
        context.Services.AddSingleton<IDevPcsToolList>(new NoToolList());
        return context;
    }

    /// <summary>The simulated script, recording every path it was asked to remove.</summary>
    internal sealed class RecordingScript(IWorktreeScript inner) : IWorktreeScript
    {
        public List<string> Removed { get; } = [];

        /// <summary>A worktree the next reports list beside the simulated ones; null for none.</summary>
        public WorktreeCandidate? Appeared { get; set; }

        /// <summary>Why a report fails; null while none does.</summary>
        public string? Problem { get; set; }

        /// <summary>The one root whose report fails with <see cref="Problem"/>; every root when null.</summary>
        public string? ProblemRoot { get; set; }

        public async Task<WorktreeReport> ReportAsync(string root, CancellationToken ct = default)
        {
            if (Problem is { } problem && (ProblemRoot is null || ProblemRoot == root)) return new WorktreeReport([], problem);

            var report = await inner.ReportAsync(root, ct);
            return Appeared is { } appeared && root.StartsWith(appeared.Drive, StringComparison.OrdinalIgnoreCase)
                ? report with { Worktrees = [.. report.Worktrees, appeared] }
                : report;
        }

        public Task<IReadOnlyList<WorktreeRemoval>> RemoveAsync(string root, IReadOnlyList<string> worktrees, DateTimeOffset inUseSince, CancellationToken ct = default)
        {
            Removed.AddRange(worktrees);
            return inner.RemoveAsync(root, worktrees, inUseSince, ct);
        }
    }

    /// <summary>The service with its listing, or else its removal, throwing as an unforeseen failure would.</summary>
    private sealed class FailingDisk(IDiskSpace inner, bool failListing) : IDiskSpace
    {
        public const string Message = "The drive went away.";

        public DiskSpaceReading Current => inner.Current;

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void Start() => inner.Start();

        public Task<DiskSpaceReading> CheckAsync(CancellationToken ct = default) => inner.CheckAsync(ct);

        public Task<DiskSpaceReading> ListAsync(CancellationToken ct = default) =>
            failListing ? throw new IOException(Message) : inner.ListAsync(ct);

        public Task<DiskCleanup> RemoveAsync(IReadOnlyCollection<string> worktrees, CancellationToken ct = default) =>
            throw new IOException(Message);
    }

    /// <summary>A service that only shows the readings pushed to it.</summary>
    private sealed class PushedDisk(DiskSpaceReading first) : IDiskSpace
    {
        public DiskSpaceReading Current { get; private set; } = first;

        public event Action? Changed;

        public void Push(DiskSpaceReading reading)
        {
            Current = reading;
            Changed?.Invoke();
        }

        public void Start()
        {
        }

        public Task<DiskSpaceReading> CheckAsync(CancellationToken ct = default) => Task.FromResult(Current);

        public Task<DiskSpaceReading> ListAsync(CancellationToken ct = default) => Task.FromResult(Current);

        public Task<DiskCleanup> RemoveAsync(IReadOnlyCollection<string> worktrees, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    /// <summary>A tool list never read; the overview asks it only for a line before the first listing.</summary>
    private sealed class NoToolList : IDevPcsToolList
    {
        public ToolListReading? Current => null;

        public event Action? Reloaded
        {
            add { }
            remove { }
        }

        public Task<ToolListReading> ReloadAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<DevToolCatalog> PeekAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}
