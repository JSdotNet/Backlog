using System.Text.RegularExpressions;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.UI;
using Backlog.SharedKernel.Results;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Triage mode's own screen (features.md#triage-mode, #ai-triage-cards): the
/// session's progress, the item, the AI cards and their numbering, the
/// repository picker, the four decisions, Up next and the last decision with
/// Undo — and, without an advisor, no AI surface at all (local ADR 0023).
/// </summary>
public sealed class InboxTriageModeTests
{
    // --- Goals -------------------------------------------------------------

    [Fact]
    public async Task The_header_counts_the_session_against_the_rows_triage_began_with_and_k_and_j_step()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("One", "Two", "Three");
        var pane = await harness.StartTriageAsync();

        Assert.Equal("Triage · Inbox", pane.Find(".inbox-triage__slice").TextContent.Trim());
        Assert.Equal("1 of 3 · 0 decided this session", Progress(pane));
        var bar = pane.Find("[data-testid='inbox-triage-bar']");
        Assert.Equal("progressbar", bar.GetAttribute("role"));
        Assert.Equal("Triage progress", bar.GetAttribute("aria-label"));
        Assert.Equal("0", bar.GetAttribute("aria-valuemin"));
        Assert.Equal("3", bar.GetAttribute("aria-valuemax"));
        Assert.Equal("0", bar.GetAttribute("aria-valuenow"));

        await pane.Find("[data-testid='inbox-triage-skip']").ClickAsync(new());
        Assert.Equal(items[1].Id, harness.State.SelectedItemId);
        Assert.Equal("2 of 3 · 0 decided this session", Progress(pane));

        await pane.Find("[data-testid='inbox-triage-previous']").ClickAsync(new());
        Assert.Equal(items[0].Id, harness.State.SelectedItemId);
        Assert.Equal("Previous item", pane.Find("[data-testid='inbox-triage-previous']").GetAttribute("aria-label"));

        await pane.Find("[data-testid='inbox-archive']").ClickAsync(new());
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("2 of 3 · 1 decided this session", Progress(pane));
            Assert.Equal("1", pane.Find("[data-testid='inbox-triage-bar']").GetAttribute("aria-valuenow"));
            Assert.Contains("width: 33.33%", pane.Find(".inbox-triage__bar-fill").GetAttribute("style"), StringComparison.Ordinal);
        });

        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-propose']"));
        Assert.DoesNotContain("Let AI propose the rest", pane.Markup, StringComparison.Ordinal);
    }

    /// <summary>The line's m counts the app session's decisions; the bar fills
    /// with progress through the rows triage began with, so a decision taken
    /// before triage does not start it part full, and an undo empties it again.</summary>
    [Fact]
    public async Task The_bar_fills_with_the_rows_decided_since_triage_began_not_the_session_count()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Before", "One", "Two");
        var pane = harness.Render();
        await pane.InvokeAsync(harness.State.InitializeAsync);
        await pane.Find($"[data-testid='inbox-item-{items[0].Id:D}']").ClickAsync(new());
        await PressAsync(pane, "a");
        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Archived, harness.Inbox.Find(items[0].Id)!.Status));

        await PressAsync(pane, "t");

        Assert.Equal("1 of 2 · 1 decided this session", Progress(pane));
        var bar = pane.Find("[data-testid='inbox-triage-bar']");
        Assert.Equal("2", bar.GetAttribute("aria-valuemax"));
        Assert.Equal("0", bar.GetAttribute("aria-valuenow"));

        await PressAsync(pane, "a");
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("2 of 2 · 2 decided this session", Progress(pane));
            Assert.Equal("1", pane.Find("[data-testid='inbox-triage-bar']").GetAttribute("aria-valuenow"));
            Assert.Contains("width: 50%", pane.Find(".inbox-triage__bar-fill").GetAttribute("style"), StringComparison.Ordinal);
        });

        await PressAsync(pane, "u");
        pane.WaitForAssertion(() => Assert.Equal("0", pane.Find("[data-testid='inbox-triage-bar']").GetAttribute("aria-valuenow")));
    }

    /// <summary>A capture that arrives during triage is numbered after the rows
    /// triage began with and grows the total — never "0 of N", never another
    /// item's number.</summary>
    [Fact]
    public async Task An_item_that_arrives_during_triage_is_numbered_after_the_started_rows()
    {
        using var harness = Harness.Create();
        harness.SeedNewestFirst("One", "Two");
        var pane = await harness.StartTriageAsync();
        Assert.Equal("1 of 2 · 0 decided this session", Progress(pane));

        // Newer than both, so it lands first in the rows.
        var arrival = harness.Inbox.Seed("Arrived", capturedAt: harness.Inbox.Now.AddMinutes(10));
        await pane.InvokeAsync(harness.State.ReloadAsync);
        pane.WaitForAssertion(() => Assert.Equal("1 of 3 · 0 decided this session", Progress(pane)));

        await PressAsync(pane, "k");

        Assert.Equal(arrival.Id, harness.State.SelectedItemId);
        Assert.Equal("3 of 3 · 0 decided this session", Progress(pane));
    }

    [Fact]
    public async Task Back_to_the_list_leaves_triage()
    {
        using var harness = Harness.Create();
        harness.SeedNewestFirst("One");
        var pane = await harness.StartTriageAsync();

        await pane.Find("[data-testid='inbox-triage-header'] [data-testid='inbox-triage-leave']").ClickAsync(new());

        Assert.False(harness.State.TriageMode);
        Assert.NotNull(pane.Find("[data-testid='inbox-pane-body']"));
    }

    // --- The item -----------------------------------------------------------

    [Fact]
    public async Task The_item_card_shows_its_kind_source_age_title_notes_and_tags()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed(
            "Tasks pane loses scroll",
            channel: "mobile",
            bodyMd: "Happens after a **sync**.",
            sourceUrl: "https://example.com/issue",
            tags: ["bug"]);
        var pane = await harness.StartTriageAsync();

        var card = pane.Find("[data-testid='inbox-triage-item']");
        Assert.Equal(InboxLabels.Kind(item.KindSlug), card.QuerySelector("[data-testid='inbox-triage-kind']")!.TextContent.Trim());
        Assert.Equal("Mobile", card.QuerySelector("[data-testid='inbox-triage-source']")!.TextContent.Trim());
        Assert.Equal($"captured {harness.State.Age(item.CapturedAt)}", card.QuerySelector("[data-testid='inbox-triage-age']")!.TextContent.Trim());
        Assert.Equal("Tasks pane loses scroll", pane.Find("h2#inbox-triage-title").TextContent.Trim());
        Assert.Contains("Happens after a", card.QuerySelector("[data-testid='inbox-triage-notes']")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("https://example.com/issue", card.QuerySelector("[data-testid='inbox-triage-link']")!.GetAttribute("href"));
        Assert.Contains("bug", card.QuerySelector("[data-testid='inbox-triage-tags']")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(InboxItemDetail.TagsInputId, pane.Find("[data-testid='inbox-triage-tags'] input").Id);
    }

    [Fact]
    public async Task An_item_with_no_notes_says_only_the_title_was_captured()
    {
        using var harness = Harness.Create();
        harness.Inbox.Seed("Just a title");
        var pane = await harness.StartTriageAsync();

        Assert.NotNull(pane.Find("[data-testid='inbox-triage-no-notes']"));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-notes']"));
    }

    // --- Without Foundry ------------------------------------------------------

    [Fact]
    public async Task Without_the_advisor_no_ai_surface_is_drawn_and_the_suggestions_number_from_one()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Sync drops edits");
        harness.Inbox.SeedSuggestion(item.Id, InboxSuggestionKind.Tag, "sync");
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-suggestion-tag-sync']")));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-ai']"));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-card-duplicate']"));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-card-plan']"));
        Assert.Empty(pane.FindAll(".inbox-triage__ai-mark"));
        Assert.Empty(harness.Inbox.AdviceRequests);
        Assert.Equal("1", pane.Find("[data-testid='inbox-suggestion-tag-sync'] kbd").TextContent.Trim());

        await PressDigitAsync(pane, "1");

        pane.WaitForAssertion(() => Assert.Contains(harness.Inbox.Find(item.Id)!.Tags, tag => tag.Name == "sync"));
    }

    // --- The duplicate card -------------------------------------------------

    [Fact]
    public async Task The_duplicate_card_merges_into_the_backlog_entry_and_moves_on()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Next one");
        var taskId = Guid.NewGuid();
        harness.Advise(items[0].Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, taskId, "Tasks list re-keys", "same pane, same symptom"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-duplicate']")));
        Assert.Contains("AI noticed", pane.Find("[data-testid='inbox-triage-ai']").TextContent, StringComparison.Ordinal);
        var card = pane.Find("[data-testid='inbox-triage-card-duplicate']");
        Assert.Equal("1", card.QuerySelector("kbd")!.TextContent.Trim());
        Assert.Contains("Probably a duplicate", card.TextContent, StringComparison.Ordinal);
        Assert.Contains("same pane, same symptom", card.TextContent, StringComparison.Ordinal);
        var target = card.QuerySelector("[data-testid='inbox-triage-duplicate-target']")!.TextContent;
        Assert.Contains("Backlog entry", target, StringComparison.Ordinal);
        Assert.Contains("Tasks list re-keys", target, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-merge-all']"));
        Assert.Equal("Merge into the entry", pane.Find("[data-testid='inbox-triage-merge']").TextContent.Trim());

        await pane.Find("[data-testid='inbox-triage-merge']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Contains((items[0].Id, taskId), harness.Inbox.Merges);
            Assert.Equal(items[1].Id, harness.State.SelectedItemId);
        });
    }

    [Fact]
    public async Task Merge_all_three_appears_with_a_related_undecided_item_and_merges_both_as_one_undo_step()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Scroll jumps on phone edit", "Unrelated");
        var taskId = Guid.NewGuid();
        harness.Advise(items[0].Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, taskId, "Tasks list re-keys", "same symptom"));
        harness.Inbox.SeedRelations(items[0].Id, items: [new InboxRelatedItemDto(items[1].Id, items[1].Title, InboxStatus.Unprocessed, InboxRelationKind.SameLink, "same link")]);
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-merge-all']")));
        var companion = pane.Find("[data-testid='inbox-triage-duplicate-companion']").TextContent;
        Assert.Contains("Scroll jumps on phone edit", companion, StringComparison.Ordinal);
        Assert.Contains("Also unprocessed", companion, StringComparison.Ordinal);

        await pane.Find("[data-testid='inbox-triage-merge-all']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(new[] { (items[1].Id, taskId), (items[0].Id, taskId) }, harness.Inbox.Merges);
            Assert.Equal(InboxStatus.Archived, harness.Inbox.Find(items[0].Id)!.Status);
            Assert.Equal(InboxStatus.Archived, harness.Inbox.Find(items[1].Id)!.Status);
            Assert.Equal(items[2].Id, harness.State.SelectedItemId);
        });

        var step = Assert.IsType<InboxGroupUndoStep>(harness.State.UndoHistory.Latest);
        Assert.Equal(2, step.Steps.Count);
        Assert.Equal(2, harness.State.DecisionCount(InboxDecisionKind.MergeIntoTask));
        Assert.Equal("2 items → Merge all into a task", JustDecided(pane));

        await pane.Find("[data-testid='inbox-triage-undo']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(items[0].Id)!.Status);
            Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(items[1].Id)!.Status);
        });
    }

    [Fact]
    public async Task Compare_opens_the_item_and_the_duplicate_side_by_side()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Scroll jumps again");
        harness.Advise(items[0].Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.InboxItem, items[1].Id, items[1].Title, "same words"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-compare']")));
        await pane.Find("[data-testid='inbox-triage-compare']").ClickAsync(new());

        var dialog = pane.Find("[data-testid='inbox-triage-compare-dialog']");
        Assert.Contains("Scroll jumps", dialog.QuerySelector("[data-testid='inbox-triage-compare-this']")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Scroll jumps again", dialog.QuerySelector("[data-testid='inbox-triage-compare-target']")!.TextContent, StringComparison.Ordinal);
    }

    /// <summary>A digit typed in a dialog triage opened is the dialog's, never a
    /// card's number: the shared Modal keeps it from the triage view's handler,
    /// so neither Compare nor Move to list needs a wrapper of its own. The same
    /// digit on the view itself still takes the card.</summary>
    [Fact]
    public async Task A_digit_typed_in_the_compare_or_move_dialog_does_not_triage_a_card()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Next one");
        var taskId = Guid.NewGuid();
        harness.Advise(items[0].Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, taskId, "Tasks list re-keys", "same symptom"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-compare']")));
        await pane.Find("[data-testid='inbox-triage-compare']").ClickAsync(new());
        await pane.Find("[data-testid='inbox-triage-compare-this']").KeyDownAsync(new KeyboardEventArgs { Key = "1" });

        Assert.Empty(harness.Inbox.Merges);
        Assert.NotEmpty(pane.FindAll("[data-testid='inbox-triage-compare-dialog']"));

        await pane.Find("[data-testid='inbox-triage-compare-dialog']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='inbox-triage-compare-dialog']")));

        await pane.Find("[data-testid='inbox-move-to-list']").ClickAsync(new());
        await pane.Find("[data-testid='inbox-move-list']").KeyDownAsync(new KeyboardEventArgs { Key = "1" });

        Assert.Empty(harness.Inbox.Merges);
        Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(items[0].Id)!.Status);
        Assert.Equal(items[0].Id, harness.State.SelectedItemId);

        await pane.Find("[data-testid='inbox-move-list-dialog']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='inbox-move-list-dialog']")));

        await PressDigitAsync(pane, "1");
        pane.WaitForAssertion(() => Assert.Contains((items[0].Id, taskId), harness.Inbox.Merges));
    }

    [Fact]
    public async Task Not_a_duplicate_hides_the_card_and_the_suggestions_renumber_from_one()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Scroll jumps");
        harness.Inbox.SeedSuggestion(item.Id, InboxSuggestionKind.Tag, "sync");
        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Tasks list re-keys", "same symptom"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.Equal("2", pane.Find("[data-testid='inbox-suggestion-tag-sync'] kbd").TextContent.Trim()));

        await pane.Find("[data-testid='inbox-triage-not-duplicate']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid^='inbox-triage-card-']"));
            Assert.Equal("1", pane.Find("[data-testid='inbox-suggestion-tag-sync'] kbd").TextContent.Trim());
        });
        Assert.Empty(harness.Inbox.Merges);
        Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(item.Id)!.Status);
    }

    [Fact]
    public async Task A_duplicate_of_another_inbox_item_is_archived_as_its_duplicate()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Scroll jumps again");
        harness.Advise(items[0].Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.InboxItem, items[1].Id, items[1].Title, "same words"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.Equal("Archive as a duplicate", pane.Find("[data-testid='inbox-triage-merge']").TextContent.Trim()));
        Assert.StartsWith("Inbox · ", pane.Find("[data-testid='inbox-triage-duplicate-target'] .inbox-triage__side-label").TextContent.Trim(), StringComparison.Ordinal);

        await pane.Find("[data-testid='inbox-triage-merge']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            var archived = harness.Inbox.Find(items[0].Id)!;
            Assert.Equal(InboxStatus.Archived, archived.Status);
            Assert.Equal(items[1].Id, archived.DuplicateOf);
        });
        Assert.Equal("Scroll jumps → Archived as a duplicate", JustDecided(pane));
    }

    /// <summary>An inbox item filed in a list is named by the list it is in, not
    /// "Inbox".</summary>
    [Fact]
    public async Task A_duplicate_filed_in_a_list_is_labelled_with_the_list()
    {
        using var harness = Harness.Create();
        var reading = harness.Inbox.SeedList("Reading");
        var item = harness.Inbox.Seed("Scroll jumps", capturedAt: harness.Inbox.Now.AddMinutes(3));
        var twin = harness.Inbox.Seed("Scroll jumps again", listId: reading.Id, capturedAt: harness.Inbox.Now.AddMinutes(2));
        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.InboxItem, twin.Id, twin.Title, "same words"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-duplicate-target']")));
        Assert.StartsWith("Reading · Text · ", pane.Find("[data-testid='inbox-triage-duplicate-target'] .inbox-triage__side-label").TextContent.Trim(), StringComparison.Ordinal);
    }

    /// <summary>The companion beside a backlog entry is named by its list too.</summary>
    [Fact]
    public async Task A_companion_filed_in_a_list_is_labelled_with_the_list()
    {
        using var harness = Harness.Create();
        var reading = harness.Inbox.SeedList("Reading");
        var item = harness.Inbox.Seed("Scroll jumps", capturedAt: harness.Inbox.Now.AddMinutes(3));
        var companion = harness.Inbox.Seed("Scroll jumps on phone", kind: ContentKind.YouTube, slug: "youtube", listId: reading.Id, capturedAt: harness.Inbox.Now.AddMinutes(1));
        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Tasks list re-keys", "same symptom"));
        harness.Inbox.SeedRelations(item.Id, items: [new InboxRelatedItemDto(companion.Id, companion.Title, InboxStatus.Unprocessed, InboxRelationKind.SameLink, "same link")]);
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-duplicate-companion']")));
        Assert.StartsWith(
            $"Reading · {InboxLabels.Kind("youtube")} · ",
            pane.Find("[data-testid='inbox-triage-duplicate-companion'] .inbox-triage__side-label").TextContent.Trim(),
            StringComparison.Ordinal);
    }

    // --- The plan card --------------------------------------------------------

    [Fact]
    public async Task The_plan_card_names_the_plan_and_its_members_and_makes_it_through_the_route_panel()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "MCP writes do not refresh", "Unrelated");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id, items[2].Id], "all about live updates"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));
        var card = pane.Find("[data-testid='inbox-triage-card-plan']");
        Assert.Equal("1", card.QuerySelector("kbd")!.TextContent.Trim());
        Assert.Equal("Tasks sync polish", card.QuerySelector("[data-testid='inbox-triage-plan-title']")!.TextContent.Trim());
        Assert.Contains("this and 2 others", card.TextContent, StringComparison.Ordinal);
        Assert.Equal(
            ["Saved after a failed save", "MCP writes do not refresh"],
            pane.FindAll("[data-testid='inbox-triage-plan-members'] li").Select(li => li.TextContent.Trim()));
        Assert.Equal("Make the plan · 3 items", pane.Find("[data-testid='inbox-triage-make-plan']").TextContent.Trim());

        // Add to an existing plan is offered beside it, enabled: no disabled-forever control.
        Assert.False(pane.Find("[data-testid='inbox-triage-add-to-plan']").HasAttribute("disabled"));

        await pane.Find("[data-testid='inbox-triage-make-plan']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-route-panel']")));
        Assert.Equal([items[0].Id, items[1].Id, items[2].Id], harness.Inbox.Proposals.Single().Ids);

        // Confirming the batch is a decision on the item shown: triage moves on,
        // past the members the batch routed with it, to the next item still open.
        await pane.InvokeAsync(() => harness.State.ConfirmRouteAsync());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(items[0].Id)!.Status);
            Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(items[1].Id)!.Status);
            Assert.Equal(items[3].Id, harness.State.SelectedItemId);
        });
    }

    /// <summary>The plan the card names is the plan the batch goes under: the
    /// tag "Before you route" shows is minted from the card's title, as the
    /// pass's plan Apply mints it, not from the selection's <c>inbox-batch</c>.</summary>
    [Fact]
    public async Task Make_the_plan_tags_the_batch_after_the_card_title()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "MCP writes do not refresh");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id, items[2].Id], "all about live updates"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-make-plan']")));
        await pane.Find("[data-testid='inbox-triage-make-plan']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-route-panel']")));
        Assert.Equal(["Tasks sync polish"], harness.Inbox.PlanTitles);
        Assert.Matches(new Regex(@"^\+tasks-sync-polish-[0-9a-f]{8}$"), pane.Find("[data-testid='inbox-route-panel-tag']").TextContent.Trim());

        await pane.InvokeAsync(() => harness.State.ConfirmRouteAsync());

        pane.WaitForAssertion(() => Assert.Matches(new Regex(@"^\+tasks-sync-polish-[0-9a-f]{8}$"), Assert.Single(harness.Inbox.BatchRoutes).PlanTag));
    }

    /// <summary>A plan whose other member was decided elsewhere since the pane
    /// last read leaves the module one item to route, which goes at once —
    /// under the card's title still.</summary>
    [Fact]
    public async Task Make_the_plan_that_routes_at_once_still_goes_under_the_card_title()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-make-plan']")));

        // Archived behind the pane's back: the card still shows two, the module
        // proposes one.
        await harness.Inbox.ArchiveAsync(items[1].Id, TestContext.Current.CancellationToken);

        await pane.InvokeAsync(() => harness.State.MakeTriagePlanAsync());

        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(items[0].Id)!.Status));
        Assert.Single(harness.Inbox.Proposals);
        Assert.Equal(["Tasks sync polish", "Tasks sync polish"], harness.Inbox.PlanTitles);
        Assert.Matches(new Regex(@"^\+tasks-sync-polish-[0-9a-f]{8}$"), Assert.Single(harness.Inbox.BatchRoutes).PlanTag);
    }

    /// <summary>The selection's own batch is no plan anybody named, so it keeps
    /// the <c>inbox-batch</c> stem.</summary>
    [Fact]
    public async Task The_bulk_bar_route_names_no_plan()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("One", "Two");
        await harness.State.ReloadAsync();

        harness.State.TogglePicked(items[0].Id, true, range: false);
        harness.State.TogglePicked(items[1].Id, true, range: false);
        await harness.State.BeginBulkRouteAsync();

        Assert.Equal([null], harness.Inbox.PlanTitles);
        Assert.StartsWith("+inbox-batch-", harness.State.RouteDraft!.PlanTag, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dismiss_hides_the_plan_card()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-dismiss-plan']")));
        await pane.Find("[data-testid='inbox-triage-dismiss-plan']").ClickAsync(new());

        Assert.Empty(pane.FindAll("[data-testid^='inbox-triage-card-']"));
        Assert.Empty(harness.Inbox.Proposals);
    }

    // --- Add to an existing plan ----------------------------------------------

    /// <summary>The plan card's "Add to an existing plan…" routes the item read and
    /// the captures the card groups with it into the chosen plan, one single route
    /// each carrying its tag — the others first — and moves triage on.</summary>
    [Fact]
    public async Task Adding_to_an_existing_plan_routes_each_member_with_the_plans_tag()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "Unrelated");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));

        var outcome = await pane.InvokeAsync(() => harness.State.AddTriagePlanToExistingAsync("+sync-polish"));

        Assert.Equal(2, outcome.Changed);
        Assert.Equal([(items[1].Id, "+sync-polish"), (items[0].Id, "+sync-polish")], harness.Inbox.PlanRoutes);
        Assert.Empty(harness.Inbox.SingleRoutes);
        Assert.Empty(harness.Inbox.BatchRoutes);
        Assert.NotNull(harness.Inbox.Find(items[0].Id)!.Routing);
        Assert.NotNull(harness.Inbox.Find(items[1].Id)!.Routing);
        Assert.Null(harness.Inbox.Find(items[2].Id)!.Routing);
        Assert.Equal(items[2].Id, harness.State.SelectedItemId);
    }

    /// <summary>One undo takes the whole group back: every member returns to the
    /// Inbox and its entries go.</summary>
    [Fact]
    public async Task One_undo_takes_back_everything_added_to_the_plan()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));
        await pane.InvokeAsync(() => harness.State.AddTriagePlanToExistingAsync("+sync-polish"));

        Assert.True(await pane.InvokeAsync(harness.State.UndoLatestAsync));

        Assert.Equal(
            [("return", items[0].Id), ("return", items[1].Id)],
            harness.Inbox.Undos.OrderBy(undo => undo.Id == items[0].Id ? 0 : 1));
        Assert.Null(harness.Inbox.Find(items[0].Id)!.Routing);
        Assert.Null(harness.Inbox.Find(items[1].Id)!.Routing);
        Assert.False(harness.State.CanUndo);
    }

    /// <summary>A refusal on another capture stops the gesture there, leaving the
    /// item being read in the Inbox, and says why.</summary>
    [Fact]
    public async Task A_refused_member_leaves_the_item_read_where_it_was()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        harness.Inbox.FailAct[("route-to-plan", items[1].Id)] = InboxErrors.ItemNotFound;
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));

        var outcome = await pane.InvokeAsync(() => harness.State.AddTriagePlanToExistingAsync("+sync-polish"));

        Assert.Equal(0, outcome.Changed);
        Assert.Single(outcome.Failures);
        Assert.Equal([(items[1].Id, "+sync-polish")], harness.Inbox.PlanRoutes);
        Assert.Null(harness.Inbox.Find(items[0].Id)!.Routing);
        Assert.False(harness.State.CanUndo);
    }

    /// <summary>The picker lists the open plans as the source gives them — by
    /// title, with the tag beside it — and choosing one adds the card's items.</summary>
    [Fact]
    public async Task The_picker_lists_the_plans_and_choosing_one_adds_the_cards_items()
    {
        using var harness = Harness.Create();
        harness.Context.Services.AddSingleton<IBacklogPlanSource>(new FixedPlanSource(
            new InboxBacklogPlanDto("+atlas-launch", "Atlas launch"),
            new InboxBacklogPlanDto("+sync-polish", "Sync polish")));
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-add-to-plan']")));

        var button = pane.Find("[data-testid='inbox-triage-add-to-plan']");
        Assert.False(button.HasAttribute("disabled"));
        await button.ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(
            ["Atlas launch · +atlas-launch", "Sync polish · +sync-polish"],
            pane.FindAll("[data-testid='inbox-plan-choices'] [role='menuitem']").Select(row => row.TextContent.Trim())));

        await pane.Find($"[data-testid='inbox-plan-choices-{InboxPlanPicker.ChoicePrefix}1']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(
            [(items[1].Id, "+sync-polish"), (items[0].Id, "+sync-polish")],
            harness.Inbox.PlanRoutes));
        Assert.Empty(pane.FindAll("[data-testid='inbox-plan-picker']"));
    }

    [Fact]
    public async Task With_no_plan_in_the_backlog_the_picker_says_so()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-add-to-plan']")));

        await pane.Find("[data-testid='inbox-triage-add-to-plan']").ClickAsync(new());

        pane.WaitForAssertion(() =>
            Assert.Contains("no plans yet", pane.Find("[data-testid='inbox-plan-none']").TextContent, StringComparison.Ordinal));
        Assert.Empty(pane.FindAll("[data-testid='inbox-plan-choices']"));
        Assert.Empty(harness.Inbox.PlanRoutes);
    }

    /// <summary>The advice is kept for the session, so the card can still name a
    /// capture decided since. Only the members still open are routed: one routed
    /// on its own meanwhile is neither sent again nor allowed to stop the item read.</summary>
    [Fact]
    public async Task A_member_decided_since_the_card_was_drawn_is_not_routed_again()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "MCP writes do not refresh");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id, items[2].Id], "same area"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));
        await harness.Inbox.RouteToBacklogAsync(items[1].Id, cancellationToken: TestContext.Current.CancellationToken);
        await pane.InvokeAsync(harness.State.ReloadAsync);
        await pane.InvokeAsync(() => harness.State.SelectItem(items[0].Id));

        var outcome = await pane.InvokeAsync(() => harness.State.AddTriagePlanToExistingAsync("+sync-polish"));

        Assert.Equal(2, outcome.Changed);
        Assert.Empty(outcome.Failures);
        Assert.Equal([(items[2].Id, "+sync-polish"), (items[0].Id, "+sync-polish")], harness.Inbox.PlanRoutes);
        Assert.NotNull(harness.Inbox.Find(items[0].Id)!.Routing);
    }

    /// <summary>A member whose route throws, rather than refusing, still leaves the
    /// members already routed undoable as one step, and the gesture says what failed.</summary>
    [Fact]
    public async Task A_member_that_throws_leaves_the_members_already_routed_undoable()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "MCP writes do not refresh");
        harness.Advise(items[0].Id, plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id, items[2].Id], "same area"));
        harness.Inbox.ThrowOnPlanRoute.Add(items[2].Id);
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-plan']")));

        var outcome = await pane.InvokeAsync(() => harness.State.AddTriagePlanToExistingAsync("+sync-polish"));

        Assert.Equal(1, outcome.Changed);
        Assert.Single(outcome.Failures);
        Assert.NotNull(harness.Inbox.Find(items[1].Id)!.Routing);
        Assert.Null(harness.Inbox.Find(items[0].Id)!.Routing);
        Assert.False(harness.State.RoutingInFlight);
        Assert.True(harness.State.CanUndo);

        Assert.True(await pane.InvokeAsync(harness.State.UndoLatestAsync));
        Assert.Null(harness.Inbox.Find(items[1].Id)!.Routing);
    }

    private sealed class FixedPlanSource(params InboxBacklogPlanDto[] plans) : IBacklogPlanSource
    {
        public Task<IReadOnlyList<InboxBacklogPlanDto>> ListPlansAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InboxBacklogPlanDto>>(plans);
    }

    // --- Ask again --------------------------------------------------------------

    [Fact]
    public async Task Ask_again_sends_the_item_once_more_and_draws_the_new_cards()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Scroll jumps");
        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Tasks list re-keys", "same symptom"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-duplicate']")));

        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Scroll restores late", "named since"));
        await pane.Find("[data-testid='inbox-triage-ask-again']").ClickAsync(new());

        pane.WaitForAssertion(() =>
            Assert.Contains("Scroll restores late", pane.Find("[data-testid='inbox-triage-duplicate-target']").TextContent, StringComparison.Ordinal));
        Assert.Equal(2, harness.Inbox.AdviceRequests.Count);
    }

    /// <summary>An answer with no card still draws the AI section, saying so, with
    /// Ask again in it, so the person can send the item once more.</summary>
    [Fact]
    public async Task An_answer_with_no_cards_still_offers_ask_again()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Scroll jumps");
        harness.Inbox.TriageAdvisorAvailable = true;
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() =>
        {
            var section = pane.Find("[data-testid='inbox-triage-ai']");
            Assert.Contains("No AI cards to show", section.TextContent, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid^='inbox-triage-card-']"));
            Assert.False(pane.Find("[data-testid='inbox-triage-ask-again']").HasAttribute("disabled"));
        });

        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Tasks list re-keys", "same symptom"));
        await pane.Find("[data-testid='inbox-triage-ask-again']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-card-duplicate']")));
    }

    [Fact]
    public async Task Ask_again_is_disabled_while_the_call_is_out()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Scroll jumps");
        harness.Advise(item.Id, duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, Guid.NewGuid(), "Tasks list re-keys", "same symptom"));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='inbox-triage-ask-again']")));
        var gate = new TaskCompletionSource();
        harness.Inbox.BeforeTriageAdvice = () => gate.Task;

        var asking = pane.InvokeAsync(harness.State.AskTriageAdviceAgainAsync);

        pane.WaitForAssertion(() => Assert.True(pane.Find("[data-testid='inbox-triage-ask-again']").HasAttribute("disabled")));
        Assert.Equal("Asking…", pane.Find("[data-testid='inbox-triage-ask-again']").TextContent.Trim());

        gate.SetResult();
        await asking;

        pane.WaitForAssertion(() => Assert.False(pane.Find("[data-testid='inbox-triage-ask-again']").HasAttribute("disabled")));
    }

    [Fact]
    public async Task Without_the_advisor_there_is_no_ask_again()
    {
        using var harness = Harness.Create();
        harness.Inbox.Seed("Scroll jumps");
        var pane = await harness.StartTriageAsync();

        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-ask-again']"));
    }

    // --- Numbering --------------------------------------------------------------

    [Fact]
    public async Task With_two_cards_the_suggestions_number_from_three_and_one_takes_the_duplicate()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("Scroll jumps", "Saved after a failed save", "Third");
        var taskId = Guid.NewGuid();
        harness.Advise(
            items[0].Id,
            duplicate: new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, taskId, "Tasks list re-keys", "same symptom"),
            plan: new InboxTriagePlanGroupingDto("Tasks sync polish", [items[0].Id, items[1].Id], "same area"));
        harness.Inbox.SeedSuggestion(items[0].Id, InboxSuggestionKind.Tag, "sync");
        harness.Inbox.SeedSuggestion(items[0].Id, InboxSuggestionKind.Tag, "ui");
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["1", "2"], pane.FindAll("[data-testid='inbox-triage-ai'] .inbox-triage__card-head kbd").Select(key => key.TextContent.Trim()));
            Assert.Equal("3", pane.Find("[data-testid='inbox-suggestion-tag-sync'] kbd").TextContent.Trim());
            Assert.Equal("4", pane.Find("[data-testid='inbox-suggestion-tag-ui'] kbd").TextContent.Trim());
        });

        await PressDigitAsync(pane, "3");
        pane.WaitForAssertion(() => Assert.Contains(harness.Inbox.Find(items[0].Id)!.Tags, tag => tag.Name == "sync"));
        Assert.Equal(items[0].Id, harness.State.SelectedItemId);

        await PressDigitAsync(pane, "1");
        pane.WaitForAssertion(() =>
        {
            Assert.Contains((items[0].Id, taskId), harness.Inbox.Merges);
            Assert.Equal(items[1].Id, harness.State.SelectedItemId);
        });
    }

    // --- The repository picker -------------------------------------------------

    [Fact]
    public async Task The_picker_has_a_box_per_repository_with_its_edge_preselected_from_the_advisor()
    {
        using var harness = Harness.Create(repositories: true, colours: true);
        var item = harness.Inbox.Seed("Sync drops edits", repoIds: ["acme/web"]);
        harness.Inbox.TriageAdvisorAvailable = true;
        harness.Inbox.TriageAdvice[item.Id] = Result.Success(new InboxTriageAdviceDto(item.Id, null, null, ["acme/sync"]));
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.True(Box(pane, "acme-sync").HasAttribute("checked")));
        Assert.Equal(2, pane.FindAll("[data-testid='inbox-triage-repos'] input[type='checkbox']").Count);
        Assert.Equal("group", pane.Find("[data-testid='inbox-triage-repos']").GetAttribute("role"));
        Assert.False(Box(pane, "acme-web").HasAttribute("checked"));
        foreach (var label in pane.FindAll("[data-testid='inbox-triage-repos'] label"))
        {
            Assert.Matches(new Regex(@"\brepo-mark repo-mark--[1-5]\b"), label.GetAttribute("class") ?? string.Empty);
        }

        Assert.NotNull(pane.Find("[data-testid='inbox-triage-repo-acme-sync'] .inbox-triage__ai-mark"));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-repo-acme-web'] .inbox-triage__ai-mark"));
        Assert.Equal("one entry", pane.Find("[data-testid='inbox-triage-route-hint']").TextContent.Trim());
    }

    [Fact]
    public async Task Without_advice_the_picker_shows_the_item_repositories_and_no_edge_while_colours_are_off()
    {
        using var harness = Harness.Create(repositories: true);
        harness.Inbox.Seed("Sync drops edits", repoIds: ["acme/web"]);
        var pane = await harness.StartTriageAsync();

        Assert.True(Box(pane, "acme-web").HasAttribute("checked"));
        Assert.False(Box(pane, "acme-sync").HasAttribute("checked"));
        Assert.DoesNotContain("repo-mark", pane.Find("[data-testid='inbox-triage-repos']").InnerHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ticking_writes_the_repositories_and_the_hint_counts_the_entries()
    {
        using var harness = Harness.Create(repositories: true);
        var item = harness.Inbox.Seed("Sync drops edits");
        var pane = await harness.StartTriageAsync();

        Assert.Equal("one entry, in the Brain", Hint(pane));

        await Box(pane, "acme-sync").ChangeAsync(new ChangeEventArgs { Value = true });
        pane.WaitForAssertion(() => Assert.Equal(["acme/sync"], harness.Inbox.Find(item.Id)!.RepoIds));
        Assert.Equal("one entry", Hint(pane));

        await Box(pane, "acme-web").ChangeAsync(new ChangeEventArgs { Value = true });
        pane.WaitForAssertion(() => Assert.Equal(["acme/web", "acme/sync"], harness.Inbox.Find(item.Id)!.RepoIds));
        Assert.Equal("2 linked entries", Hint(pane));
        Assert.Equal("2 linked entries", pane.Find("[data-testid='inbox-move-to-backlog'] .inbox-triage__decision-hint").TextContent.Trim());

        await Box(pane, "acme-web").ChangeAsync(new ChangeEventArgs { Value = false });
        pane.WaitForAssertion(() => Assert.Equal(["acme/sync"], harness.Inbox.Find(item.Id)!.RepoIds));
    }

    /// <summary>Triage offers the due date and Add to My Day beside Move to
    /// backlog, and r routes with what was chosen; the choice is per item, so
    /// the next item starts with neither.</summary>
    [Fact]
    public async Task R_routes_with_the_due_date_and_my_day_chosen_in_triage_and_the_next_item_starts_clear()
    {
        using var harness = Harness.Create();
        harness.SeedNewestFirst("One", "Two");
        var pane = await harness.StartTriageAsync();

        await pane.Find("[data-testid='inbox-triage-route-schedule-due'] select").ChangeAsync(new ChangeEventArgs { Value = "next-week" });
        await pane.Find("[data-testid='inbox-triage-route-schedule-my-day'] input").ChangeAsync(new ChangeEventArgs { Value = true });
        await PressAsync(pane, "r");

        pane.WaitForAssertion(() => Assert.Equal(
            new InboxRouteScheduleDto(harness.State.Today.AddDays(7), AddToMyDay: true),
            Assert.Single(harness.Inbox.SingleRouteSchedules)));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(string.Empty, pane.Find("[data-testid='inbox-triage-route-schedule-due'] select").GetAttribute("value") ?? string.Empty);
            Assert.False(pane.Find("[data-testid='inbox-triage-route-schedule-my-day'] input").HasAttribute("checked"));
        });
    }

    [Fact]
    public async Task Two_ticked_repositories_and_r_make_one_task_in_each()
    {
        using var harness = Harness.Create(repositories: true);
        var item = harness.Inbox.Seed("Sync drops edits");
        var pane = await harness.StartTriageAsync();

        await Box(pane, "acme-web").ChangeAsync(new ChangeEventArgs { Value = true });
        await Box(pane, "acme-sync").ChangeAsync(new ChangeEventArgs { Value = true });
        pane.WaitForAssertion(() => Assert.Equal(2, harness.Inbox.Find(item.Id)!.RepoIds.Count));

        await PressAsync(pane, "r");

        pane.WaitForAssertion(() =>
        {
            var routed = harness.Inbox.Find(item.Id)!;
            Assert.Equal(InboxStatus.Triaged, routed.Status);
            Assert.Equal(["acme/web", "acme/sync"], routed.Routing!.RepoIds);
            Assert.Equal(2, routed.Routing.TaskIds.Count);
        });
    }

    [Fact]
    public async Task R_after_the_advisor_preselection_routes_with_those_repositories()
    {
        using var harness = Harness.Create(repositories: true);
        var item = harness.Inbox.Seed("Sync drops edits");
        harness.Inbox.TriageAdvisorAvailable = true;
        harness.Inbox.TriageAdvice[item.Id] = Result.Success(new InboxTriageAdviceDto(item.Id, null, null, ["acme/web", "acme/sync"]));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.Equal("2 linked entries", Hint(pane)));
        Assert.Empty(harness.Inbox.Find(item.Id)!.RepoIds);

        await PressAsync(pane, "r");

        pane.WaitForAssertion(() =>
        {
            var routed = harness.Inbox.Find(item.Id)!;
            Assert.Equal(InboxStatus.Triaged, routed.Status);
            Assert.Equal(["acme/web", "acme/sync"], routed.Routing!.RepoIds);
        });
    }

    /// <summary>R writes the ticked repositories and routes; U takes both back.
    /// The repositories the item had before R's own write come back with it —
    /// none, or the ones it was captured with.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task U_after_R_over_the_advisor_preselection_gives_the_item_its_previous_repositories(bool hadOne)
    {
        using var harness = Harness.Create(repositories: true);
        IReadOnlyList<string> previous = hadOne ? ["acme/web"] : [];
        var item = harness.Inbox.Seed("Sync drops edits", repoIds: previous);
        harness.Inbox.TriageAdvisorAvailable = true;
        harness.Inbox.TriageAdvice[item.Id] = Result.Success(new InboxTriageAdviceDto(item.Id, null, null, ["acme/sync"]));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.Equal("one entry", Hint(pane)));

        await PressAsync(pane, "r");
        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(item.Id)!.Status));
        Assert.Equal(["acme/sync"], harness.Inbox.Find(item.Id)!.RepoIds);

        await PressAsync(pane, "u");

        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(item.Id)!.Status));
        Assert.Equal(previous, harness.Inbox.Find(item.Id)!.RepoIds);
    }

    /// <summary>R with the boxes as the item already has them writes nothing, so
    /// U has nothing of R's to take off the item's repositories.</summary>
    [Fact]
    public async Task U_after_R_with_the_items_own_repositories_writes_no_repositories()
    {
        using var harness = Harness.Create(repositories: true);
        var item = harness.Inbox.Seed("Sync drops edits", repoIds: ["acme/web"]);
        var pane = await harness.StartTriageAsync();

        await PressAsync(pane, "r");
        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(item.Id)!.Status));
        await PressAsync(pane, "u");

        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(item.Id)!.Status));
        Assert.Equal(["acme/web"], harness.Inbox.Find(item.Id)!.RepoIds);
        Assert.Empty(harness.Inbox.RepositoryAssignments);
    }

    /// <summary>The route is taken back first; repositories that will not go back
    /// are said, and the undo still counts as done — the way a deferral that will
    /// not go back on is.</summary>
    [Fact]
    public async Task A_repository_restore_that_fails_is_said_and_the_undo_still_counts()
    {
        using var harness = Harness.Create(repositories: true);
        var item = harness.Inbox.Seed("Sync drops edits");
        harness.Inbox.TriageAdvisorAvailable = true;
        harness.Inbox.TriageAdvice[item.Id] = Result.Success(new InboxTriageAdviceDto(item.Id, null, null, ["acme/sync"]));
        var pane = await harness.StartTriageAsync();
        pane.WaitForAssertion(() => Assert.Equal("one entry", Hint(pane)));

        await PressAsync(pane, "r");
        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Triaged, harness.Inbox.Find(item.Id)!.Status));
        harness.Inbox.FailAct[("repositories", item.Id)] = Error.Validation("inbox.locked", "The item is locked");

        await PressAsync(pane, "u");

        pane.WaitForAssertion(() => Assert.Equal(InboxStatus.Unprocessed, harness.Inbox.Find(item.Id)!.Status));
        Assert.Equal(["acme/sync"], harness.Inbox.Find(item.Id)!.RepoIds);
        var toasts = harness.Context.Services.GetRequiredService<Backlog.UI.Components.Feedback.ToastChannel>().Visible;
        Assert.Contains(toasts, toast => toast.Message == "The item is locked");
        Assert.Contains(toasts, toast => toast.TestId == InboxDesktopState.UndoResultTestId && toast.Message == "Undid move to backlog.");
        Assert.False(harness.State.CanUndo);
    }

    [Fact]
    public async Task With_no_configured_repository_the_picker_says_so()
    {
        using var harness = Harness.Create();
        harness.Inbox.Seed("Anything");
        var pane = await harness.StartTriageAsync();

        Assert.NotNull(pane.Find("[data-testid='inbox-triage-no-repos']"));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-repos']"));
    }

    // --- The decisions ------------------------------------------------------------

    [Fact]
    public async Task The_defer_button_offers_the_review_dates_as_d_does()
    {
        using var harness = Harness.Create();
        var item = harness.Inbox.Seed("Later");
        var pane = await harness.StartTriageAsync();

        await pane.Find("[data-testid='inbox-decide-defer']").ClickAsync(new());
        var choices = pane.FindAll("[data-testid='inbox-defer-choices'] [role='menuitem']");
        Assert.Equal(4, choices.Count);

        await choices[0].ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(harness.State.Today.AddDays(1), harness.Inbox.Find(item.Id)!.DeferredUntil));
    }

    // --- The aside ------------------------------------------------------------------

    [Fact]
    public async Task Up_next_lists_the_next_four_and_moves_on_after_a_decision()
    {
        using var harness = Harness.Create();
        var items = harness.SeedNewestFirst("A", "B", "C", "D", "E", "F");
        var pane = await harness.StartTriageAsync();

        Assert.Equal(["B", "C", "D", "E"], UpNext(pane));
        Assert.Contains(" · ", pane.Find(".inbox-triage__next-meta").TextContent, StringComparison.Ordinal);

        await PressAsync(pane, "a");

        pane.WaitForAssertion(() => Assert.Equal(["C", "D", "E", "F"], UpNext(pane)));
        Assert.Equal(items[1].Id, harness.State.SelectedItemId);
    }

    [Fact]
    public async Task On_the_last_row_up_next_lists_the_items_skipped_on_the_way()
    {
        using var harness = Harness.Create();
        harness.SeedNewestFirst("A", "B", "C");
        var pane = await harness.StartTriageAsync();

        await PressAsync(pane, "j");
        await PressAsync(pane, "j");

        Assert.Equal(["A", "B"], UpNext(pane));
    }

    [Fact]
    public async Task Just_decided_names_the_item_and_the_list_and_undo_takes_it_back()
    {
        using var harness = Harness.Create();
        var reading = harness.Inbox.SeedList("Reading");
        var items = harness.SeedNewestFirst(".NET 11 performance", "Next");
        var pane = await harness.StartTriageAsync();

        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-just-decided']"));

        await PressAsync(pane, "l");
        var target = pane.FindAll("[data-testid='inbox-move-list'] [role='menuitem']").Single(row => row.TextContent.Contains("Reading", StringComparison.Ordinal));
        await target.ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(reading.Id, harness.Inbox.Find(items[0].Id)!.ListId);
            Assert.Equal(".NET 11 performance → Reading", JustDecided(pane));
        });

        await pane.Find("[data-testid='inbox-triage-undo']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Null(harness.Inbox.Find(items[0].Id)!.ListId));
        Assert.Empty(pane.FindAll("[data-testid='inbox-triage-just-decided']"));
    }

    [Fact]
    public void The_route_hint_counts_the_entries_move_to_backlog_makes()
    {
        Assert.Equal("one entry, in the Brain", InboxDesktopState.RouteHint(0));
        Assert.Equal("one entry", InboxDesktopState.RouteHint(1));
        Assert.Equal("3 linked entries", InboxDesktopState.RouteHint(3));
    }

    // --- Helpers ------------------------------------------------------------------

    private static Task PressAsync(IRenderedComponent<InboxPane> pane, string key) =>
        pane.InvokeAsync(() => pane.Instance.OnShortcutAsync(key));

    private static Task PressDigitAsync(IRenderedComponent<InboxPane> pane, string digit) =>
        pane.Find("[data-testid='inbox-triage-view']").KeyDownAsync(new KeyboardEventArgs { Key = digit });

    private static string Progress(IRenderedComponent<InboxPane> pane) =>
        Squash(pane.Find("[data-testid='inbox-triage-progress']").TextContent);

    private static string JustDecided(IRenderedComponent<InboxPane> pane) =>
        Squash(pane.Find("[data-testid='inbox-triage-just-decided-line']").TextContent);

    private static string Hint(IRenderedComponent<InboxPane> pane) =>
        pane.Find("[data-testid='inbox-triage-route-hint']").TextContent.Trim();

    private static AngleSharp.Dom.IElement Box(IRenderedComponent<InboxPane> pane, string repository) =>
        pane.Find($"[data-testid='inbox-triage-repo-{repository}'] input");

    private static IReadOnlyList<string> UpNext(IRenderedComponent<InboxPane> pane) =>
        [.. pane.FindAll("[data-testid='inbox-triage-up-next'] .inbox-triage__next-title").Select(title => title.TextContent.Trim())];

    private static string Squash(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed class Harness : IDisposable
    {
        private readonly TemporaryDirectory _temp;

        private Harness(TemporaryDirectory temp, BunitContext context, FakeInboxItems inbox, GitHubSettingsStore settings)
        {
            _temp = temp;
            Context = context;
            Inbox = inbox;
            Settings = settings;
        }

        public BunitContext Context { get; }

        public FakeInboxItems Inbox { get; }

        public GitHubSettingsStore Settings { get; }

        public InboxDesktopState State => Context.Services.GetRequiredService<InboxDesktopState>();

        public static Harness Create(bool repositories = false, bool colours = false)
        {
            var temp = new TemporaryDirectory("backlog-inbox-triage-mode-tests");
            var context = new BunitContext();
            context.JSInterop.Mode = JSRuntimeMode.Loose;

            var settings = new GitHubSettingsStore(temp.Combine("github.json"));
            if (repositories)
            {
                Assert.Null(settings.SetRepositories([new GitHubRepositoryRef("web", "acme", "web"), new GitHubRepositoryRef("sync", "acme", "sync")]));
            }

            if (colours) Assert.Null(settings.SetShowRepositoryColours(true));

            context.Services.AddSingleton(settings);
            TasksTestHost.AddToastChannel(context.Services);
            var inbox = InboxTestHost.AddInboxState(context.Services);

            return new Harness(temp, context, inbox, settings);
        }

        public IReadOnlyList<InboxItemDto> SeedNewestFirst(params string[] titles) =>
            [.. titles.Select((title, index) => Inbox.Seed(title, capturedAt: Inbox.Now.AddMinutes(titles.Length - index)))];

        /// <summary>Turns the advisor on and gives the item its cards.</summary>
        public void Advise(Guid itemId, InboxTriageDuplicateDto? duplicate = null, InboxTriagePlanGroupingDto? plan = null)
        {
            Inbox.TriageAdvisorAvailable = true;
            Inbox.TriageAdvice[itemId] = Result.Success(new InboxTriageAdviceDto(itemId, duplicate, plan, []));
        }

        public IRenderedComponent<InboxPane> Render() => Context.Render<InboxPane>();

        /// <summary>Renders the pane, loads it and presses t.</summary>
        public async Task<IRenderedComponent<InboxPane>> StartTriageAsync()
        {
            var pane = Render();
            await pane.InvokeAsync(State.InitializeAsync);
            await pane.InvokeAsync(() => pane.Instance.OnShortcutAsync("t"));
            Assert.True(State.TriageMode);
            return pane;
        }

        public void Dispose()
        {
            Context.Dispose();
            _temp.Dispose();
        }
    }
}
