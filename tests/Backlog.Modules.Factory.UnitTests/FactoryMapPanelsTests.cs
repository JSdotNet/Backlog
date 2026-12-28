using Backlog.Modules.Factory.Extensions;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Factory.UI;
using Backlog.SharedKernel;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory map's panels of local ADR 0094 §23 and §24, over the real configuration and
/// autonomy use cases: the Autonomy button and panel — levels previewed on the map, what each
/// hands over, the preconditions, the switches and limits, Raise with Windows Hello and Lower —
/// the Show for target preview that marks skipped gates, the ship flow band at Dark, the map at
/// the top of the pane, and the four figures against their limits.
/// </summary>
public sealed class FactoryMapPanelsTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";

    private static readonly AutonomyRepositoryFacts AllMet = new(AutonomyLevel.Dark, RequiredPullRequestChecks: true, BranchProtection: true);

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly FactoryConfigurations _configurations;
    private readonly InMemoryAutonomyStore _autonomyStore = new();
    private readonly FakeProposals _proposals = new();
    private readonly FakeFacts _facts = new();
    private readonly FakeConsent _consent = new();
    private readonly FactoryAutonomy _autonomy;
    private readonly FactorySurfaceWiring _wiring = new() { Author = () => "Tester" };
    private readonly RootedTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    public FactoryMapPanelsTests()
    {
        _context.Services.AddFactoryUseCases();
        var time = _time;
        _configurations = new FactoryConfigurations(_store, new FakeConfigurationFiles(), time, _proposals);
        _autonomy = new FactoryAutonomy(_autonomyStore, _facts, _consent, time, _store, _configurations);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(_configurations);
        _context.Services.AddSingleton<IFactoryAutonomy>(_autonomy);
        _context.Services.AddSingleton<IAutonomyLevelChanges>(_autonomy);
        _context.Services.AddSingleton(_wiring);
        _context.Services.AddSingleton<TimeProvider>(_time);
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<FactorySurface> RenderTab()
    {
        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        return cut;
    }

    private static IRenderedComponent<FactorySurface> OpenAutonomy(IRenderedComponent<FactorySurface> cut)
    {
        cut.WaitForElement("[data-testid='factory-autonomy']").Click();
        cut.WaitForElement("[data-testid='factory-autonomy-panel']");
        return cut;
    }

    private static void PickLevel(IRenderedComponent<FactorySurface> cut, string level)
    {
        cut.WaitForElement($"[data-testid='factory-level-{level}']").Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find($"[data-testid='factory-level-{level}']").GetAttribute("aria-checked")));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#map-keys</summary>
    [Fact]
    public void Every_field_of_the_autonomy_panel_stops_its_keys()
    {
        var cut = OpenAutonomy(RenderTab());
        PickLevel(cut, "factory");
        cut.WaitForElement("[data-testid='factory-auto-merge']");

        var fields = cut.Find("[data-testid='factory-autonomy-panel']").QuerySelectorAll("input, select, textarea");

        Assert.NotEmpty(fields);
        Assert.All(fields, field => Assert.True(StopsKeys(field), field.OuterHtml));

        static bool StopsKeys(AngleSharp.Dom.IElement? element) =>
            element is not null && (element.HasAttribute("blazor:onkeydown:stoppropagation") || StopsKeys(element.ParentElement));
    }

    private static string Who(IRenderedComponent<FactorySurface> cut, string laneAndStep) =>
        cut.WaitForElement($"[data-testid='factory-who-{laneAndStep}']").TextContent.Trim();

    private void ReadyForFactory()
    {
        _autonomyStore.Update(Repository, held => (held ?? AutonomyRecord.Default(Repository)) with { Limits = new AutonomyLimits(DailyBudget: "2M tokens") });
        _autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Tester");
    }

    [Fact]
    public void The_autonomy_button_names_the_level_and_opens_its_panel()
    {
        var cut = RenderTab();

        Assert.Contains("Assisted", cut.WaitForElement("[data-testid='factory-autonomy']").TextContent, StringComparison.Ordinal);
        OpenAutonomy(cut);

        Assert.Contains("You, on every draft", cut.WaitForElement("[data-testid='factory-handover']").TextContent, StringComparison.Ordinal);
        Assert.Equal("Current level", cut.WaitForElement("[data-testid='factory-apply-level']").TextContent.Trim());
        Assert.True(cut.Find("[data-testid='factory-apply-level']").HasAttribute("disabled"));
    }

    [Fact]
    public void Previewing_factory_swaps_the_person_for_the_reviewer_except_on_devbook_changes()
    {
        var cut = OpenAutonomy(RenderTab());
        Assert.Equal("You", Who(cut, "feature-personal-validation"));

        PickLevel(cut, "factory");

        cut.WaitForAssertion(() => Assert.Equal("Reviewer + checks", Who(cut, "feature-personal-validation")));
        Assert.Equal("Reviewer + checks", Who(cut, "bug-personal-validation"));
        Assert.Equal("You", Who(cut, "spec-personal-validation"));
        Assert.Contains("Map previews Factory", cut.WaitForElement("[data-testid='factory-preview']").TextContent, StringComparison.Ordinal);
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public void A_missing_precondition_is_marked_and_keeps_the_raise_off()
    {
        var cut = OpenAutonomy(RenderTab());

        PickLevel(cut, "factory");

        cut.WaitForAssertion(() => Assert.Contains("Daily budget set, missing", cut.Find("[data-testid='factory-preconditions']").TextContent, StringComparison.Ordinal));
        Assert.Equal("Not ready to raise", cut.Find("[data-testid='factory-apply-level']").TextContent.Trim());
        Assert.True(cut.Find("[data-testid='factory-apply-level']").HasAttribute("disabled"));
        Assert.Empty(_consent.Asked);
    }

    [Fact]
    public void Raise_asks_windows_hello_and_takes_the_next_level()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        var cut = OpenAutonomy(RenderTab());

        PickLevel(cut, "factory");
        cut.WaitForAssertion(() => Assert.Equal("Raise to Factory with Windows Hello", cut.Find("[data-testid='factory-apply-level']").TextContent.Trim()));
        cut.Find("[data-testid='factory-apply-level']").Click();

        cut.WaitForAssertion(() => Assert.Equal(AutonomyLevel.Factory, _autonomy.Get(Repository).Level));
        Assert.Single(_consent.Asked);
        cut.WaitForAssertion(() => Assert.Contains("Factory", cut.Find("[data-testid='factory-autonomy']").TextContent, StringComparison.Ordinal));
        Assert.Contains("Raised to Factory", cut.Find("[data-testid='factory-autonomy-message']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_declined_windows_hello_keeps_the_level()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _consent.Answer = UserConsentOutcome.Declined;
        var cut = OpenAutonomy(RenderTab());

        PickLevel(cut, "factory");
        cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid='factory-apply-level']").HasAttribute("disabled")));
        cut.Find("[data-testid='factory-apply-level']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Windows Hello was cancelled", cut.Find("[data-testid='factory-autonomy-message']").TextContent, StringComparison.Ordinal));
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
    }

    /// <summary>A higher level another device holds is shown on one line and never applied
    /// here (local ADR 0094 §22 and §24).</summary>
    [Fact]
    public void A_higher_level_on_another_device_is_shown_and_not_applied()
    {
        _autonomyStore.Update(Repository, _ => AutonomyRecord.Default(Repository) with { OtherDeviceLevel = AutonomyLevel.Dark, By = "Laptop" });

        var cut = OpenAutonomy(RenderTab());

        Assert.Equal(
            "Dark on another device. This desktop stays at Assisted until you raise it here.",
            cut.WaitForElement("[data-testid='factory-other-device-level']").TextContent.Trim());
        Assert.Contains("Assisted", cut.Find("[data-testid='factory-autonomy']").TextContent, StringComparison.Ordinal);
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public void A_level_this_desktop_already_holds_is_not_shown_as_another_devices()
    {
        _autonomyStore.Update(Repository, _ => AutonomyRecord.Default(Repository) with { Level = AutonomyLevel.Manual, OtherDeviceLevel = AutonomyLevel.Manual, By = "Laptop" });

        var cut = OpenAutonomy(RenderTab());

        Assert.Empty(cut.FindAll("[data-testid='factory-other-device-level']"));
    }

    [Fact]
    public void Lower_takes_effect_without_windows_hello()
    {
        var cut = OpenAutonomy(RenderTab());

        PickLevel(cut, "manual");
        Assert.Equal("Lower to Manual", cut.WaitForElement("[data-testid='factory-apply-level']").TextContent.Trim());
        cut.Find("[data-testid='factory-apply-level']").Click();

        cut.WaitForAssertion(() => Assert.Equal(AutonomyLevel.Manual, _autonomy.Get(Repository).Level));
        Assert.Empty(_consent.Asked);
        Assert.Equal("You start each", cut.WaitForElement("[data-testid='factory-queue-who']").TextContent.Trim());
    }

    [Fact]
    public void Two_levels_up_is_refused_and_dark_draws_the_ship_flow_instead_of_the_merge()
    {
        var cut = OpenAutonomy(RenderTab());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-merge']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-ship']"));

        PickLevel(cut, "dark");

        Assert.Equal("Raise one level at a time", cut.WaitForElement("[data-testid='factory-apply-level']").TextContent.Trim());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-ship']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-merge']"));
        Assert.Equal("You or the scout", cut.WaitForElement("[data-testid='factory-queue-who']").TextContent.Trim());
        Assert.Contains("5 a day", cut.WaitForElement("[data-testid='factory-ship-merge-queue']").TextContent, StringComparison.Ordinal);
        Assert.Contains("3 rounds", cut.WaitForElement("[data-testid='factory-ship-checks']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>A pause after failures in a row shows on the map with Resume, which lifts it in
    /// one click — no Windows Hello, as resuming changes no level.</summary>
    [Fact]
    public void A_failures_pause_shows_with_Resume_and_one_click_lifts_it()
    {
        var pauses = new Sequencing.InMemoryPauses();
        pauses.Pause(new RepositoryPause("JSdotnet/lets-bbq", "main", 0, "Its last 3 runs stopped blocked.", DateTimeOffset.UnixEpoch, PauseCause.FailuresInARow));
        _context.Services.AddSingleton<IFactoryPauses>(new FactoryPauses(pauses, new Sequencing.FakePauseNotices(), alias => alias));

        var cut = RenderTab();
        Assert.Contains("Its last 3 runs stopped blocked.", cut.WaitForElement("[data-testid='factory-paused']").TextContent, StringComparison.Ordinal);

        cut.Find("[data-testid='factory-resume']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='factory-paused']")));
        Assert.Null(pauses.Find(Repository));
        Assert.Empty(_consent.Asked);
    }

    /// <summary>A Resume that lifts nothing says why in one status line: the pause had already
    /// lifted, or what is left is a red target's.</summary>
    [Fact]
    public void A_resume_that_lifts_nothing_says_why()
    {
        var pauses = new Sequencing.InMemoryPauses();
        pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", DateTimeOffset.UnixEpoch, PauseCause.FailuresInARow));
        _context.Services.AddSingleton<IFactoryPauses>(new FactoryPauses(pauses, new Sequencing.FakePauseNotices(), alias => alias));

        var cut = RenderTab();
        cut.WaitForElement("[data-testid='factory-resume']");
        pauses.Resume(Repository, PauseCause.FailuresInARow, DateTimeOffset.UnixEpoch);
        cut.Find("[data-testid='factory-resume']").Click();

        Assert.Contains("already lifted", cut.WaitForElement("[data-testid='factory-resume-note']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>A Resume that lifts the failures pause over a red target's says the red
    /// target's pause stays.</summary>
    [Fact]
    public void A_resume_over_a_red_targets_pause_says_that_pause_stays()
    {
        var pauses = new Sequencing.InMemoryPauses();
        pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", DateTimeOffset.UnixEpoch, PauseCause.FailuresInARow));
        pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", DateTimeOffset.UnixEpoch));
        _context.Services.AddSingleton<IFactoryPauses>(new FactoryPauses(pauses, new Sequencing.FakePauseNotices(), alias => alias));

        var cut = RenderTab();
        cut.WaitForElement("[data-testid='factory-resume']").Click();

        Assert.Contains("green again", cut.WaitForElement("[data-testid='factory-resume-note']").TextContent, StringComparison.Ordinal);
        Assert.Contains("main turned red.", cut.Find("[data-testid='factory-paused']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_red_targets_pause_shows_without_Resume()
    {
        var pauses = new Sequencing.InMemoryPauses();
        pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", DateTimeOffset.UnixEpoch));
        _context.Services.AddSingleton<IFactoryPauses>(new FactoryPauses(pauses, new Sequencing.FakePauseNotices(), alias => alias));

        var paused = RenderTab().WaitForElement("[data-testid='factory-paused']");

        Assert.Contains("green again", paused.TextContent, StringComparison.Ordinal);
        Assert.Empty(paused.QuerySelectorAll("[data-testid='factory-resume']"));
    }

    /// <summary>At Factory with auto-merge on the Merge band names the queue as the merger and
    /// says what still comes back to the person: the ship flow that fixes it is Dark's.</summary>
    [Fact]
    public void At_factory_with_auto_merge_the_merge_band_names_the_queue_and_what_comes_back()
    {
        _autonomyStore.Update(Repository, _ => AutonomyRecord.Default(Repository) with { Level = AutonomyLevel.Factory, AutoMerge = true });

        var merge = RenderTab().WaitForElement("[data-testid='factory-merge']").TextContent;

        Assert.Contains("Merge queue", merge, StringComparison.Ordinal);
        Assert.Contains("comes back to you", merge, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ship_reaction_limit_is_saved_into_the_configuration()
    {
        var cut = OpenAutonomy(RenderTab());
        PickLevel(cut, "dark");

        cut.WaitForElement("[data-testid='factory-ship-pick-checks']").Click();
        var limit = cut.WaitForElement("[data-testid='factory-ship-limit'] input");
        limit.Input("2");
        limit.TriggerEvent("onfocusout", new FocusEventArgs());

        // It passes, so it is proposed: the pull request carries it, and no draft is kept.
        cut.WaitForAssertion(() => Assert.Equal(2, FactoryMap.TryParse(_store.Read(Repository)!.Pending!.Configuration!)!.ShipBudget("checks")));
        Assert.Null(_store.Read(Repository)!.Draft);
    }

    /// <summary>The policy is the repository's (local ADR 0094 §22): a switch is proposed
    /// as a pull request to <c>.devbook/factory.json</c>, a limit after it is committed onto that
    /// pull request, the record is never written, and the panel shows what was proposed.</summary>
    [Fact]
    public void A_switch_and_a_limit_are_proposed_in_the_file_and_never_saved_in_the_record()
    {
        var cut = OpenAutonomy(RenderTab());
        PickLevel(cut, "factory");

        cut.WaitForElement("[data-testid='factory-switch-spec'] input").Change(false);
        cut.WaitForAssertion(() => Assert.Single(_proposals.Opened));
        Assert.False(JsonNode.Parse(_proposals.Opened[0].Configuration)!["autonomy"]!["switches"]!["specApproval"]!.GetValue<bool>());
        cut.WaitForAssertion(() => Assert.Contains("Proposed in pull request #41", cut.WaitForElement("[data-testid='factory-policy-note']").TextContent, StringComparison.Ordinal));
        Assert.Contains("#41", cut.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find("[data-testid='factory-switch-spec'] input").HasAttribute("checked"));

        var budget = cut.WaitForElement("[data-testid='factory-limit-daily-budget'] input");
        budget.Input("2M tokens");
        budget.TriggerEvent("onfocusout", new FocusEventArgs());
        cut.WaitForAssertion(() => Assert.Single(_proposals.Commits));
        var committed = JsonNode.Parse(_proposals.Commits[0].Configuration)!["autonomy"]!;
        Assert.Equal("2M tokens", committed["limits"]!["dailyBudget"]!.GetValue<string>());
        Assert.False(committed["switches"]!["specApproval"]!.GetValue<bool>());
        Assert.Null(committed["level"]);
        cut.WaitForAssertion(() => Assert.Contains("Committed onto pull request #41", cut.WaitForElement("[data-testid='factory-policy-note']").TextContent, StringComparison.Ordinal));

        Assert.Null(_autonomyStore.Read(Repository));
        Assert.Null(_autonomy.Get(Repository).Limits.DailyBudget);

        var agents = cut.WaitForElement("[data-testid='factory-limit-agents'] input");
        agents.Input("none");
        agents.TriggerEvent("onfocusout", new FocusEventArgs());
        cut.WaitForAssertion(() => Assert.Contains("from 1 to 1000",cut.Find("[data-testid='factory-limit-agents']").TextContent, StringComparison.Ordinal));
        Assert.Single(_proposals.Commits);
    }

    [Fact]
    public void Protected_paths_save_in_the_record_and_never_reach_the_file()
    {
        var cut = OpenAutonomy(RenderTab());

        var paths = cut.WaitForElement("[data-testid='factory-protected-paths'] input");
        paths.Input("infra/**, src/payments/**");
        paths.TriggerEvent("onfocusout", new FocusEventArgs());

        cut.WaitForAssertion(() => Assert.Equal(["infra/**", "src/payments/**"], _autonomyStore.Read(Repository)?.ProtectedPaths ?? []));
        Assert.Empty(_proposals.Opened);
        Assert.Empty(_proposals.Commits);
    }

    [Fact]
    public async Task Show_for_target_marks_a_default_branch_gate_skipped_on_a_sub_branch()
    {
        var map = FactoryMap.TryParse(FactoryContractDefaults())!;
        await _configurations.SaveAsync(Repository, map.SetAppliesWhen("feature", "personal-validation", FactoryMap.DefaultBranch, null), "Tester", TestContext.Current.CancellationToken);
        var cut = RenderTab();
        Assert.Equal("You", Who(cut, "feature-personal-validation"));

        cut.WaitForElement("[data-testid='factory-target'] input").Input("plan/summer-menu");

        cut.WaitForAssertion(() => Assert.Equal("Skipped", Who(cut, "feature-personal-validation")));
        Assert.Contains("validated when this branch goes to the default branch", cut.Find("[data-testid='factory-step-feature-personal-validation']").TextContent, StringComparison.Ordinal);
        Assert.Equal("You", Who(cut, "bug-personal-validation"));

        cut.Find("[data-testid='factory-target'] input").Input("main");
        cut.WaitForAssertion(() => Assert.Equal("You", Who(cut, "feature-personal-validation")));
    }

    [Fact]
    public void The_map_opens_the_pane_with_no_strip_above_it()
    {
        var cut = RenderTab();

        var main = cut.WaitForElement(".factory-pane__main");
        Assert.Equal("factory-map", main.FirstElementChild?.GetAttribute("data-testid"));
        Assert.Empty(cut.FindAll("[data-testid='factory-needs']"));
    }

    [Fact]
    public void The_four_figures_read_against_their_limits_and_an_unread_one_is_unknown()
    {
        ReadyForFactory();
        _wiring.Figures = (_, _) => Task.FromResult(new FactoryFigures(310_000, 4, null, 1));

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Contains("310k of 2M", cut.Find("[data-testid='factory-figure-spend']").TextContent, StringComparison.Ordinal));
        Assert.Contains("4 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal);
        Assert.Contains("– of 5", cut.Find("[data-testid='factory-figure-pull-requests']").TextContent, StringComparison.Ordinal);
        Assert.Contains("1 of 3", cut.Find("[data-testid='factory-figure-failures']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_figures_are_read_again_every_thirty_seconds_while_the_tab_is_open()
    {
        ReadyForFactory();
        var agents = 4;
        _wiring.Figures = (_, _) => Task.FromResult(new FactoryFigures(310_000, agents, null, 1));
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Contains("4 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal));

        agents = 2;
        _time.Advance(TimeSpan.FromSeconds(29));
        Assert.Contains("4 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal);

        _time.Advance(TimeSpan.FromSeconds(1));
        cut.WaitForAssertion(() => Assert.Contains("2 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void A_figures_read_still_running_is_not_started_again()
    {
        ReadyForFactory();
        _wiring.Figures = (_, _) => Task.FromResult(new FactoryFigures(310_000, 4, null, 1));
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Contains("4 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal));

        var started = 0;
        var held = new TaskCompletionSource<FactoryFigures>(TaskCreationOptions.RunContinuationsAsynchronously);
        _wiring.Figures = (_, _) =>
        {
            Interlocked.Increment(ref started);
            return held.Task;
        };
        _time.Advance(TimeSpan.FromSeconds(30));
        cut.WaitForAssertion(() => Assert.Equal(1, Volatile.Read(ref started)));

        _time.Advance(TimeSpan.FromSeconds(30));
        _time.Advance(TimeSpan.FromSeconds(30));
        held.SetResult(new FactoryFigures(310_000, 2, null, 1));

        cut.WaitForAssertion(() => Assert.Contains("2 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal));
        Assert.Equal(1, Volatile.Read(ref started));
    }

    [Fact]
    public void A_re_render_during_the_first_read_still_reads_the_figures_once_per_interval()
    {
        ReadyForFactory();
        var reads = 0;
        _wiring.Figures = (_, _) =>
        {
            Interlocked.Increment(ref reads);
            return Task.FromResult(new FactoryFigures(310_000, 4, null, 1));
        };
        var held = new HeldConfigurations(_configurations);
        _context.Services.AddSingleton<IFactoryConfigurations>(held);

        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.Render();
        held.Release();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        // Each of the two passes reads the figures once on its way in.
        cut.WaitForAssertion(() => Assert.Equal(2, Volatile.Read(ref reads)));
        // The second read shows before its pass swaps the timers; an advance between the
        // dispose and the create would find no timer and be lost.
        cut.WaitForAssertion(() => Assert.Equal(2, _time.Made));

        _time.Advance(TimeSpan.FromSeconds(30));

        cut.WaitForAssertion(() => Assert.Equal(3, Volatile.Read(ref reads)));
        _time.Advance(TimeSpan.FromSeconds(30));
        cut.WaitForAssertion(() => Assert.Equal(4, Volatile.Read(ref reads)));
    }

    [Fact]
    public async Task No_figures_are_read_once_the_tab_is_closed()
    {
        ReadyForFactory();
        _wiring.Figures = (_, _) => Task.FromResult(new FactoryFigures(310_000, 4, null, 1));
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Contains("4 of 5", cut.Find("[data-testid='factory-figure-agents']").TextContent, StringComparison.Ordinal));

        var after = 0;
        _wiring.Figures = (_, _) =>
        {
            Interlocked.Increment(ref after);
            return Task.FromResult(FactoryFigures.Unknown);
        };
        await _context.DisposeComponentsAsync();
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(0, Volatile.Read(ref after));
    }

    [Theory]
    [InlineData("2M tokens", 2_000_000L)]
    [InlineData("300k", 300_000L)]
    [InlineData("1.5M", 1_500_000L)]
    [InlineData("2000000", 2_000_000L)]
    [InlineData("lots", null)]
    [InlineData("", null)]
    public void A_budget_reads_as_tokens(string budget, long? tokens) =>
        Assert.Equal(tokens, FactoryAutonomyText.Tokens(budget));

    [Theory]
    [InlineData("main, release/*", "release/1.2", false)]
    [InlineData("main, release/*", "plan/summer", true)]
    [InlineData("plan/**", "plan/a/b", false)]
    [InlineData(FactoryMap.DefaultBranch, "main", false)]
    [InlineData(FactoryMap.DefaultBranch, "", false)]
    [InlineData(FactoryMap.DefaultBranch, "plan/summer", true)]
    public void A_target_condition_skips_the_gate_for_a_branch_it_does_not_name(string condition, string target, bool skipped)
    {
        var map = FactoryMap.TryParse(FactoryMap.TryParse(FactoryContractDefaults())!.SetAppliesWhen("bug", "personal-validation", condition, null))!;
        var step = map.Lane("bug")!.Step("personal-validation")!;

        Assert.Equal(skipped, FactoryTargetPreview.Skips(step, target));
    }

    [Fact]
    public void Clearing_a_ship_budget_removes_the_reaction_and_the_empty_ship()
    {
        var map = FactoryMap.TryParse(FactoryContractDefaults())!;

        var set = FactoryMap.TryParse(map.SetShipBudget(FactoryShipFlow.Comments, 4))!;
        Assert.Equal(4, set.ShipBudget(FactoryShipFlow.Comments));

        var cleared = FactoryMap.TryParse(set.SetShipBudget(FactoryShipFlow.Comments, null))!;
        Assert.Null(cleared.ShipBudget(FactoryShipFlow.Comments));
        Assert.DoesNotContain("\"ship\"", cleared.ToJson(), StringComparison.Ordinal);
    }

    private static string FactoryContractDefaults() => Backlog.Modules.Factory.Checking.FactoryContractResources.DefaultLanes;

    /// <summary>A fake clock that keeps every timer it made reachable. A fake timer nobody holds
    /// is collected within the test and stops firing, which would hide a timer the tab lost
    /// without disposing; a real one keeps firing until it is collected.</summary>
    private sealed class RootedTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private readonly List<ITimer> _made = [];

        /// <summary>Number of timers made so far, disposed ones included.</summary>
        public int Made
        {
            get { lock (_made) return _made.Count; }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            lock (_made) _made.Add(timer);
            return timer;
        }
    }

    /// <summary>The real use case, with every configuration read held until <see cref="Release"/>,
    /// so a test can re-render the tab while its first pass is still reading.</summary>
    private sealed class HeldConfigurations(IFactoryConfigurations inner) : IFactoryConfigurations
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate.SetResult();

        public async Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
        {
            await _gate.Task;
            return await inner.ReadAsync(repositoryAlias, cancellationToken);
        }

        public Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default) =>
            inner.SaveAsync(repositoryAlias, configuration, by, cancellationToken);

        public Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default) =>
            inner.ExportAsync(repositoryAlias, by, cancellationToken);

        public Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            inner.DiscardDraftAsync(repositoryAlias, cancellationToken);
    }

    private sealed class InMemoryAutonomyStore : IFactoryAutonomyStore
    {
        private readonly Dictionary<string, AutonomyRecord> _records = new(StringComparer.Ordinal);

        public AutonomyRecord? Read(string repositoryAlias) =>
            _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));

        public AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _records[key] = next;
            return next;
        }

        public IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark) => [];
    }

    private sealed class FakeFacts : IAutonomyRepositoryFactsSource
    {
        public AutonomyRepositoryFacts Answer { get; set; } = AutonomyRepositoryFacts.Unknown;

        public Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer);
    }

    private sealed class FakeConsent : IUserConsent
    {
        public UserConsentOutcome Answer { get; set; } = UserConsentOutcome.Verified;

        public List<string> Asked { get; } = [];

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer);

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default)
        {
            Asked.Add(message);
            return Task.FromResult(Answer);
        }
    }
}
