using System.Text.RegularExpressions;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.UI;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Triage mode's own screen (features.md#triage-mode): the session's progress,
/// the item, the suggestions and their numbering, the repository picker, the
/// decisions, Up next and the last decision with Undo — and no AI surface at all.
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

    // --- No AI ------------------------------------------------------------------

    [Fact]
    public async Task No_ai_surface_is_drawn_and_the_suggestions_number_from_one()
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
        Assert.Equal("1", pane.Find("[data-testid='inbox-suggestion-tag-sync'] kbd").TextContent.Trim());

        await PressDigitAsync(pane, "1");

        pane.WaitForAssertion(() => Assert.Contains(harness.Inbox.Find(item.Id)!.Tags, tag => tag.Name == "sync"));
    }

    // --- The bulk bar -------------------------------------------------------------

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

    // --- The repository picker -------------------------------------------------

    [Fact]
    public async Task The_picker_has_a_box_per_repository_with_its_edge_and_the_items_own_ticked()
    {
        using var harness = Harness.Create(repositories: true, colours: true);
        harness.Inbox.Seed("Sync drops edits", repoIds: ["acme/web"]);
        var pane = await harness.StartTriageAsync();

        pane.WaitForAssertion(() => Assert.True(Box(pane, "acme-web").HasAttribute("checked")));
        Assert.Equal(2, pane.FindAll("[data-testid='inbox-triage-repos'] input[type='checkbox']").Count);
        Assert.Equal("group", pane.Find("[data-testid='inbox-triage-repos']").GetAttribute("role"));
        Assert.False(Box(pane, "acme-sync").HasAttribute("checked"));
        foreach (var label in pane.FindAll("[data-testid='inbox-triage-repos'] label"))
        {
            Assert.Matches(new Regex(@"\brepo-mark repo-mark--[1-5]\b"), label.GetAttribute("class") ?? string.Empty);
        }

        Assert.Empty(pane.FindAll(".inbox-triage__ai-mark"));
        Assert.Equal("one entry", pane.Find("[data-testid='inbox-triage-route-hint']").TextContent.Trim());
    }

    [Fact]
    public async Task The_picker_shows_the_item_repositories_and_no_edge_while_colours_are_off()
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
                Assert.IsType<Ok>(settings.SetRepositories([new GitHubRepositoryRef("web", "acme", "web"), new GitHubRepositoryRef("sync", "acme", "sync")]).Value);
            }

            if (colours) Assert.IsType<Ok>(settings.SetShowRepositoryColours(true).Value);

            context.Services.AddSingleton(settings);
            TasksTestHost.AddToastChannel(context.Services);
            var inbox = InboxTestHost.AddInboxState(context.Services);

            return new Harness(temp, context, inbox, settings);
        }

        public IReadOnlyList<InboxItemDto> SeedNewestFirst(params string[] titles) =>
            [.. titles.Select((title, index) => Inbox.Seed(title, capturedAt: Inbox.Now.AddMinutes(titles.Length - index)))];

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
