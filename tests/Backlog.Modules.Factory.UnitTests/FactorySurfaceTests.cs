using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory tab's screens (local ADR 0094 §23) over the real configuration use case,
/// an in-memory store and a fake of the repository's file: the map of the repository it is handed —
/// its committed <c>.devbook/factory.json</c>, or the built-in order — with where it was read
/// from, the plus that adds a gate, Review sliced with Implement drawn as one pair, the panel's
/// fields, the Grid's cells, New lane and the validity chip with its problems — and every edit
/// saved without a Save button, kept as a draft on this device beside the committed file.
/// </summary>
public sealed class FactorySurfaceTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly FakeConfigurationFiles _files = new();
    private readonly FactoryConfigurations _configurations;
    private readonly FactorySurfaceWiring _wiring = new() { Author = () => "Tester" };

    public FactorySurfaceTests()
    {
        _context.Services.AddFactoryUseCases();
        _configurations = new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)));
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(_configurations);
        _context.Services.AddSingleton(_wiring);
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<FactorySurface> RenderTab()
    {
        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        return cut;
    }

    private static void Pick(IRenderedComponent<FactorySurface> cut, string laneAndStep)
    {
        var selector = $"[data-testid='factory-pick-{laneAndStep}']";
        cut.WaitForElement(selector).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(selector).GetAttribute("aria-pressed")));
    }

    // A click's render can land after Click() returns while the load's continuation is still
    // on the dispatcher, so every element is waited for rather than found.
    private FactoryConfigurationDraft? Kept => _store.Read(Repository)?.Draft;

    /// <summary>The last edit saved, as this device keeps it.</summary>
    private FactoryMap Saved => FactoryMap.TryParse(Kept!.Configuration)!;

    [Fact]
    public void With_no_repository_selected_the_tab_asks_for_one()
    {
        var cut = _context.Render<FactorySurface>();

        Assert.NotNull(cut.WaitForElement("[data-testid='factory-no-repository']"));
        Assert.Null(_store.Read(Repository));
    }

    [Fact]
    public void While_the_file_is_read_the_tab_shows_loading_and_never_unreadable()
    {
        var opening = new OpeningConfigurations(_configurations);
        _context.Services.AddSingleton<IFactoryConfigurations>(opening);

        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));

        Assert.True(opening.WaitUntilEntered());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));

        opening.Release();

        cut.WaitForElement("[data-testid='factory-map']");
        Assert.Empty(cut.FindAll("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));
    }

    [Fact]
    public void A_committed_file_that_is_no_configuration_is_unreadable_only_once_the_read_returns()
    {
        _files.Commit(Repository, "this is not a factory configuration");
        var opening = new OpeningConfigurations(_configurations);
        _context.Services.AddSingleton<IFactoryConfigurations>(opening);

        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));

        Assert.True(opening.WaitUntilEntered());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));

        opening.Release();

        cut.WaitForElement("[data-testid='factory-unreadable']");
        Assert.Empty(cut.FindAll("[data-testid='factory-loading']"));
    }

    [Fact]
    public void A_repository_without_the_file_draws_the_built_in_order_valid()
    {
        var cut = RenderTab();

        Assert.Null(Kept);
        Assert.Equal("Valid", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim());
        Assert.Contains("No .devbook/factory.json: the built-in order", cut.WaitForElement("[data-testid='factory-source']").TextContent, StringComparison.Ordinal);
        Assert.Equal(Repository, cut.WaitForElement("[data-testid='factory-repository']").TextContent);
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-route']"));
        Assert.Equal("other kinds", cut.WaitForElement("[data-testid='factory-branch-feature']").TextContent);
        Assert.Equal("defect", cut.WaitForElement("[data-testid='factory-branch-bug']").TextContent);
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-step-feature-review']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-problems']"));
    }

    [Fact]
    public void The_committed_file_is_drawn_with_where_and_at_what_commit_it_was_read()
    {
        var map = FactoryMap.TryParse(Backlog.Modules.Factory.Checking.FactoryContractResources.DefaultLanes)!;
        _files.Commit(Repository, map.SetStepValue("bug", "implement", "agent", "csharp-coding:coding"), "0123456789abcdef", FactoryConfigurationSource.Clone, "feature/x");

        var cut = RenderTab();

        Assert.Equal(".devbook/factory.json at 0123456 in the clone on feature/x", cut.WaitForElement("[data-testid='factory-source']").TextContent.Trim());
        Assert.Contains("csharp-coding:coding", cut.WaitForElement("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_read_from_the_default_branch_says_so()
    {
        _files.Commit(Repository, Backlog.Modules.Factory.Checking.FactoryContractResources.DefaultLanes, "fedcba9876543210", FactoryConfigurationSource.DefaultBranch, "main");

        var cut = RenderTab();

        Assert.Equal(".devbook/factory.json at fedcba9 on main", cut.WaitForElement("[data-testid='factory-source']").TextContent.Trim());
    }

    [Fact]
    public void A_file_neither_source_could_read_is_said_and_draws_nothing()
    {
        _files.Answer(Repository, FactoryFileRead.Unreadable);

        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));

        Assert.NotNull(cut.WaitForElement("[data-testid='factory-file-unreadable']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-map']"));
    }

    [Fact]
    public void The_plus_after_a_step_adds_the_gate_picked_and_saves_it()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-add-feature-review']").Click();
        Assert.Contains("after Review", cut.WaitForElement("[data-testid='factory-add-panel']").TextContent, StringComparison.Ordinal);

        cut.WaitForElement("[data-testid='factory-gate-approval']").Click();
        cut.WaitForElement("[data-testid='factory-insert-gate']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(Kept));
        var ids = Saved.Lane("feature")!.Steps.Select(step => step.Id).ToList();
        Assert.Equal(ids.IndexOf("review") + 1, ids.IndexOf("approval"));
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-step-feature-approval']"));
        Assert.Contains("Approval", cut.WaitForElement("[data-testid='factory-step-panel']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pull_request_checks_gate_is_offered_only_after_Personal_Validation()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-add-feature-review']").Click();
        Assert.True(cut.WaitForElement("[data-testid='factory-gate-pr-checks']").HasAttribute("disabled"));

        cut.WaitForElement("[data-testid='factory-add-feature-personal-validation']").Click();
        cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid='factory-gate-pr-checks']").HasAttribute("disabled")));
    }

    [Fact]
    public void Review_sliced_with_Implement_is_drawn_in_one_box()
    {
        var cut = RenderTab();
        Assert.Empty(cut.FindAll("[data-testid='factory-pair-feature']"));

        Pick(cut, "feature-review");
        cut.WaitForElement("[data-testid='factory-pair-sliced']").Click();

        // The map draws the edit at once and the store takes it off the render thread, so the
        // saved edit is waited for on its own rather than read as soon as the box shows.
        cut.WaitForElement("[data-testid='factory-pair-feature']");
        cut.WaitForAssertion(() => Assert.Equal("sliced", Saved.Lane("feature")!.Step("review")!.WithPrevious));
        // No plus between the two: a gate there would split what works at once.
        Assert.Empty(cut.FindAll("[data-testid='factory-add-feature-implement']"));
    }

    [Fact]
    public void Verify_in_build_and_tests_session_is_saved_and_said_on_its_card()
    {
        var cut = RenderTab();

        Pick(cut, "feature-verify");
        cut.WaitForElement("[data-testid='factory-pair-continue']").Click();

        cut.WaitForAssertion(() => Assert.Equal("continue", Saved.Lane("feature")!.Step("verify")!.WithPrevious));
        Assert.Contains("same session", cut.Find("[data-testid='factory-step-feature-verify']").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid='factory-pair-feature']"));
    }

    [Fact]
    public void A_typed_agent_is_saved_when_the_field_is_left()
    {
        var cut = RenderTab();

        Pick(cut, "bug-implement");
        var agent = cut.WaitForElement("[data-testid='factory-field-agent'] input");
        agent.Input("csharp-coding:coding");
        agent.TriggerEvent("onfocusout", new FocusEventArgs());

        cut.WaitForAssertion(() => Assert.Equal("csharp-coding:coding", Saved.Lane("bug")!.Step("implement")!.Agent));
        Assert.Contains("csharp-coding:coding", cut.WaitForElement("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_limit_that_is_no_number_is_refused_beside_the_field_and_not_saved()
    {
        var cut = RenderTab();

        Pick(cut, "feature-review");
        var limit = cut.WaitForElement("[data-testid='factory-field-limit'] input");
        limit.Input("lots");
        limit.TriggerEvent("onfocusout", new FocusEventArgs());

        cut.WaitForAssertion(() => Assert.Contains("number of rounds", cut.WaitForElement("[data-testid='factory-field-limit']").TextContent, StringComparison.Ordinal));
        Assert.Null(Kept);
    }

    [Fact]
    public void The_Grid_edits_a_step_in_its_cell()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-grid']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-map']"));

        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        cut.WaitForElement("[data-testid='factory-cell-effort-bug-implement'] select").Change("high");

        cut.WaitForAssertion(() => Assert.Equal("high", Saved.Lane("bug")!.Step("implement")!.Effort));
        // A block that takes no agent offers no cell to type one in.
        Assert.True(cut.WaitForElement("[data-testid='factory-cell-agent-bug-personal-validation'] input").HasAttribute("disabled"));
    }

    [Fact]
    public void A_model_picked_from_the_panel_s_suggestions_is_saved_at_once()
    {
        var cut = RenderTab();

        Pick(cut, "bug-implement");
        cut.WaitForElement("[data-testid='factory-field-model'] input").Click();
        var options = cut.WaitForElements("[data-testid^='factory-field-model-option-']");
        Assert.Equal(FactoryMap.Models, options.Select(option => option.TextContent.Trim()));

        // No focusout: the pick alone saves, and the focus stays in the field.
        options.Single(option => option.TextContent.Trim() == "sonnet").Click();

        cut.WaitForAssertion(() => Assert.Equal("sonnet", Saved.Lane("bug")!.Step("implement")!.Model));
    }

    [Fact]
    public void An_agent_picked_in_a_Grid_cell_is_saved_at_once()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        var cell = "factory-cell-agent-bug-implement";
        cut.WaitForElement($"[data-testid='{cell}'] input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        var options = cut.WaitForElements($"[data-testid^='{cell}-option-']");
        Assert.Equal(FactoryMap.Agents, options.Select(option => option.TextContent.Trim()));

        options.Single(option => option.TextContent.Trim() == "csharp-coding:coding").Click();

        cut.WaitForAssertion(() => Assert.Equal("csharp-coding:coding", Saved.Lane("bug")!.Step("implement")!.Agent));
        Assert.Equal("session", cut.WaitForElement("[data-testid='factory-cell-model-bug-implement'] input").GetAttribute("placeholder"));
    }

    [Fact]
    public void A_block_that_takes_no_agent_opens_no_suggestions()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        cut.WaitForElement("[data-testid='factory-cell-agent-bug-personal-validation'] input").Click();

        Assert.Empty(cut.FindAll("[data-testid='factory-cell-agent-bug-personal-validation-list']"));
        Assert.False(cut.Find("[data-testid='factory-cell-agent-bug-personal-validation'] input").HasAttribute("placeholder"));
    }

    /// <summary>An edit that passes is proposed (local ADR 0094 §22): the save says the
    /// pull request, and the band under the header names it with its state and its link. One that
    /// fails stays a draft that never reaches GitHub, and the pull request stays as it was.</summary>
    [Fact]
    public void A_passing_edit_is_proposed_and_the_band_shows_the_pending_pull_request()
    {
        var proposals = new FakeProposals();
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)), proposals));
        var cut = RenderTab();
        Assert.Empty(cut.FindAll("[data-testid='factory-pending']"));

        cut.WaitForElement("[data-testid='factory-new-lane']").Click();
        cut.WaitForAssertion(() => Assert.Equal("1 problem", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim()));
        Assert.Empty(proposals.Opened);

        cut.WaitForElement("[data-testid='factory-kind-refactor'] input").Change(true);

        cut.WaitForAssertion(() => Assert.Single(proposals.Opened));
        cut.WaitForAssertion(() => Assert.Contains("Proposed in pull request #41", cut.WaitForElement("[data-testid='factory-save-note']").TextContent, StringComparison.Ordinal));
        var band = cut.WaitForElement("[data-testid='factory-pending']");
        Assert.Contains("#41", band.TextContent, StringComparison.Ordinal);
        Assert.Contains("open", band.TextContent, StringComparison.Ordinal);
        Assert.Equal("https://github.com/JSdotNet/Backlog/pull/41", cut.Find("[data-testid='factory-pending-link']").GetAttribute("href"));
        Assert.Null(Kept);
        Assert.Empty(proposals.Commits);
    }

    [Fact]
    public void A_pull_request_pending_from_before_draws_what_it_proposes_and_its_state()
    {
        var proposals = new FakeProposals { State = FactoryPendingState.Unknown };
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)), proposals));
        var (proposed, lane) = FactoryMap.TryParse(Checking.FactoryContractResources.DefaultLanes)!.AddLane();
        _store.Update(Repository, _ => new FactoryLocalState(Repository, null,
            new FactoryPendingPullRequest("JSdotNet/lets-bbq", 7, "https://github.com/JSdotNet/lets-bbq/pull/7", "factory/jsdotnet-lets-bbq", DateTimeOffset.UnixEpoch, proposed),
            null, null));

        var cut = RenderTab();

        Assert.Contains("state not read", cut.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.WaitForElement($"[data-testid='factory-lane-{lane}']"));
    }

    [Fact]
    public void A_new_lane_stays_a_draft_with_its_problem_listed_until_it_takes_a_kind()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-new-lane']").Click();

        cut.WaitForAssertion(() => Assert.Equal("1 problem", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim()));
        Assert.Contains("New lane takes no kind yet", cut.WaitForElement("[data-testid='factory-problems']").TextContent, StringComparison.Ordinal);
        cut.WaitForAssertion(() => Assert.NotEmpty(Kept!.Refusals));
        Assert.Contains("Draft: runs follow the built-in order", cut.WaitForElement("[data-testid='factory-problems']").TextContent, StringComparison.Ordinal);
        Assert.Contains("Draft on this device", cut.WaitForElement("[data-testid='factory-source']").TextContent, StringComparison.Ordinal);

        // The lane panel is open on the new lane; taking refactor from Feature makes it valid.
        cut.WaitForElement("[data-testid='factory-kind-refactor'] input").Change(true);

        cut.WaitForAssertion(() => Assert.Equal("Valid", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim()));
        // Valid, it waits on this device for a pull request to carry it, and the tab says so.
        cut.WaitForAssertion(() => Assert.Empty(Kept!.Refusals));
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-save-note']"));
    }

    [Fact]
    public void Which_lane_routes_a_kind_to_another_lane()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-route']").Click();
        cut.WaitForElement("[data-testid='factory-route-config'] select").Change("bug");

        cut.WaitForAssertion(() => Assert.Contains("config", Saved.Lane("bug")!.Kinds));
        Assert.DoesNotContain("config", Saved.Lane("feature")!.Kinds);
    }

    [Fact]
    public void A_gate_limited_to_the_default_branch_wears_its_condition_on_the_map()
    {
        var cut = RenderTab();

        Pick(cut, "bug-personal-validation");
        cut.WaitForElement("[data-testid='factory-field-when'] select").Change("default");

        cut.WaitForAssertion(() => Assert.Equal(FactoryMap.DefaultBranch, Saved.Lane("bug")!.Step("personal-validation")!.AppliesTarget));
        Assert.Contains("if target is the default branch", cut.WaitForElement("[data-testid='factory-step-bug-personal-validation']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_draft_left_on_another_visit_opens_with_its_problems()
    {
        var map = FactoryMap.TryParse(Backlog.Modules.Factory.Checking.FactoryContractResources.DefaultLanes)!;
        await _configurations.SaveAsync(Repository, map.SetBudget("bug", "review", null), "Tester", TestContext.Current.CancellationToken);

        var cut = RenderTab();

        Assert.Equal("1 problem", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim());
        Assert.Contains("Bug lane, Review goes back without a limit.", cut.WaitForElement("[data-testid='factory-problems']").TextContent, StringComparison.Ordinal);
    }

    // ------------------------------------------------ one-time export

    private FakeProposals Exporting()
    {
        var proposals = new FakeProposals();
        _store.StoredLive[FactoryConfigurationIds.AliasKey(Repository)] =
            new FactoryConfigurationVersion(2, Checking.FactoryContractResources.DefaultLanes, "Pat", DateTimeOffset.UnixEpoch);
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)), proposals));
        return proposals;
    }

    [Fact]
    public void A_stored_configuration_is_exported_once_and_the_button_gives_way_to_its_pull_request()
    {
        var proposals = Exporting();
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-export-button']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Exported in pull request #41", cut.Find("[data-testid='factory-export']").TextContent, StringComparison.Ordinal));
        Assert.Equal("https://github.com/JSdotNet/Backlog/pull/41", cut.WaitForElement("[data-testid='factory-export-link']").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid='factory-export-button']"));
        Assert.StartsWith("factory/export-", Assert.Single(proposals.Opened).Branch, StringComparison.Ordinal);
        // The export is the pending pull request later edits are committed onto.
        Assert.Contains("Pull request #41", cut.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);

        // Another visit still shows the pull request, never the button.
        var again = RenderTab();
        Assert.NotNull(again.WaitForElement("[data-testid='factory-export-link']"));
        Assert.Empty(again.FindAll("[data-testid='factory-export-button']"));
    }

    [Fact]
    public void While_a_map_edits_pull_request_is_pending_no_export_is_offered()
    {
        _ = Exporting();
        _store.Update(Repository, _ => new FactoryLocalState(Repository, null,
            new FactoryPendingPullRequest("JSdotNet/lets-bbq", 7, "https://github.com/JSdotNet/lets-bbq/pull/7", "factory/jsdotnet-lets-bbq-x", DateTimeOffset.UnixEpoch, Checking.FactoryContractResources.DefaultLanes),
            null, null));

        var cut = RenderTab();

        Assert.NotNull(cut.WaitForElement("[data-testid='factory-pending']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-export']"));
    }

    [Fact]
    public void While_this_device_keeps_a_draft_no_export_is_offered()
    {
        _ = Exporting();
        var (drafted, _) = FactoryMap.TryParse(Checking.FactoryContractResources.DefaultLanes)!.AddLane();
        _store.Update(Repository, _ => new FactoryLocalState(Repository,
            new FactoryConfigurationDraft(drafted, Checking.FactoryChecker.Check(drafted), "Tester", DateTimeOffset.UnixEpoch),
            null, null, null));

        var cut = RenderTab();

        Assert.Contains("Draft on this device", cut.WaitForElement("[data-testid='factory-source']").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid='factory-export']"));
    }

    [Fact]
    public void A_draft_made_on_the_map_takes_the_export_away_until_it_is_proposed()
    {
        var proposals = Exporting();
        var cut = RenderTab();
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-export-button']"));

        cut.WaitForElement("[data-testid='factory-new-lane']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(_store.Read(Repository)?.Draft));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='factory-export']")));
        Assert.Empty(proposals.Opened);
    }

    // ------------------------------------------------ the draft kept, and discarding it

    [Fact]
    public void A_refused_edit_reads_draft_kept_and_a_passing_one_reads_saved()
    {
        var proposals = new FakeProposals();
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)), proposals));
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-new-lane']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(Kept));
        cut.WaitForAssertion(() => Assert.Equal("Draft kept on this device", cut.WaitForElement("[data-testid='factory-save']").TextContent.Trim()));

        cut.WaitForElement("[data-testid='factory-kind-refactor'] input").Change(true);

        cut.WaitForAssertion(() => Assert.Single(proposals.Opened));
        cut.WaitForAssertion(() => Assert.Equal("Saved", cut.WaitForElement("[data-testid='factory-save']").TextContent.Trim()));
    }

    /// <summary>A draft this device keeps, refused for a lane with no kind, over a repository
    /// with a stored configuration to export, so its callout shows once the draft is gone.</summary>
    private void KeepRefusedDraft()
    {
        _ = Exporting();
        var (drafted, _) = FactoryMap.TryParse(Checking.FactoryContractResources.DefaultLanes)!.AddLane();
        _store.Update(Repository, _ => new FactoryLocalState(Repository,
            new FactoryConfigurationDraft(drafted, Checking.FactoryChecker.Check(drafted), "Tester", DateTimeOffset.UnixEpoch),
            null, null, null));
    }

    [Fact]
    public void A_draft_kept_from_an_earlier_visit_reads_draft_kept_when_the_tab_opens()
    {
        KeepRefusedDraft();

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal("Draft kept on this device", cut.WaitForElement("[data-testid='factory-save']").TextContent.Trim()));
    }

    [Fact]
    public void A_repository_with_no_draft_opens_with_no_save_label()
    {
        var cut = RenderTab();

        Assert.NotNull(cut.WaitForElement("[data-testid='factory-validity']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-save']"));
    }

    [Fact]
    public void Discard_draft_once_confirmed_removes_the_draft_its_problems_and_the_control()
    {
        KeepRefusedDraft();
        var cut = RenderTab();
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-problems']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-discard-draft-dialog']"));

        cut.WaitForElement("[data-testid='factory-discard-draft']").Click();
        cut.WaitForElement("[data-testid='factory-discard-draft-confirm']").Click();

        cut.WaitForAssertion(() => Assert.Null(Kept));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='factory-problems']")));
        Assert.Empty(cut.FindAll("[data-testid='factory-discard-draft']"));
        Assert.Equal("Valid", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim());
        Assert.DoesNotContain("Draft on this device", cut.WaitForElement("[data-testid='factory-source']").TextContent, StringComparison.Ordinal);
        // With the draft gone, the one-time export is offered again.
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-export-button']"));
    }

    [Fact]
    public void Cancelling_discard_draft_keeps_the_draft_its_problems_and_the_control()
    {
        KeepRefusedDraft();
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-discard-draft']").Click();
        cut.WaitForElement("[data-testid='factory-discard-draft-cancel']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='factory-discard-draft-dialog']")));
        Assert.NotNull(Kept);
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-problems']"));
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-discard-draft']"));
    }

    [Fact]
    public void A_repository_with_no_draft_offers_no_discard()
    {
        var cut = RenderTab();

        Assert.Empty(cut.FindAll("[data-testid='factory-discard-draft']"));
    }

    [Fact]
    public void An_edit_still_being_typed_is_never_flushed_into_a_pull_request_by_the_export()
    {
        var proposals = Exporting();
        var cut = RenderTab();

        Pick(cut, "bug-implement");
        cut.WaitForElement("[data-testid='factory-field-agent'] input").Input("csharp-coding:coding");
        cut.WaitForElement("[data-testid='factory-export-button']").Click();

        cut.WaitForAssertion(() => Assert.Contains("still being saved", cut.Find("[data-testid='factory-export-note']").TextContent, StringComparison.Ordinal));
        // The typing pause saves the edit into its own pull request; the export opened none.
        cut.WaitForAssertion(() => Assert.Equal("csharp-coding:coding", FactoryMap.TryParse(_store.Read(Repository)!.Pending!.Configuration!)!.Lane("bug")!.Step("implement")!.Agent));
        Assert.DoesNotContain(proposals.Opened, opened => opened.Branch.StartsWith("factory/export-", StringComparison.Ordinal));
        Assert.Null(_store.Read(Repository)!.Export);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='factory-export-button']")));
    }

    [Fact]
    public void A_repository_with_no_stored_configuration_offers_no_export()
    {
        var cut = RenderTab();

        Assert.Empty(cut.FindAll("[data-testid='factory-export']"));
    }

    [Fact]
    public void A_repository_that_commits_the_file_offers_no_export()
    {
        _ = Exporting();
        _files.Commit(Repository, Checking.FactoryContractResources.DefaultLanes);

        var cut = RenderTab();

        Assert.Empty(cut.FindAll("[data-testid='factory-export']"));
    }

    /// <summary>.devbook/domain/factory/features.md#in-the-devbook</summary>
    [Fact]
    public void The_page_says_the_source_picker_does_not_apply()
    {
        var cut = RenderTab();

        Assert.Equal("The Devbook's source picker does not change this.", cut.Find("[data-testid='factory-source-note']").TextContent);
    }

    /// <summary>The real use case, with <see cref="ReadAsync"/> held until the test releases it,
    /// so the tab can be looked at while the file is still being read.</summary>
    private sealed class OpeningConfigurations(IFactoryConfigurations inner) : IFactoryConfigurations
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool WaitUntilEntered() => _entered.Task.Wait(TimeSpan.FromSeconds(5));

        public void Release() => _release.TrySetResult();

        public async Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
        {
            _entered.TrySetResult();
            await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return await inner.ReadAsync(repositoryAlias, cancellationToken);
        }

        public Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default) =>
            inner.SaveAsync(repositoryAlias, configuration, by, cancellationToken);

        public Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default) =>
            inner.ExportAsync(repositoryAlias, by, cancellationToken);

        public Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            inner.DiscardDraftAsync(repositoryAlias, cancellationToken);
    }
}
