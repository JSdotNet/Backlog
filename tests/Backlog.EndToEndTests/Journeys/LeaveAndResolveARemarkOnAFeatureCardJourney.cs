using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/devbook/scenarios.md#leave-and-resolve-a-remark-on-a-feature-card</c>:
/// a reader leaves a remark on the <i>Technology view</i> card of the devbook context's
/// Features page, finds it again in As written, and resolves it from the card.
///
/// <para>Remarks are the person's own data in the app's database (local ADR 0087), and
/// the database is the shared <c>Backlog.Debug</c> workspace. The journey starts from no
/// remark on the chapter, so it clears the chapter's default-branch remarks through the
/// harness's <c>/mcp</c> — resolve every open one, then remove the resolved — before
/// its first part and again when it ends, pass or fail. The note tools reach the
/// default branch only, so the walk assumes the Devbook reads <c>backlog</c> on it:
/// the card keeps a remark under the branch the pane was read from.</para>
/// </summary>
[Journey(".devbook/domain/devbook/scenarios.md#leave-and-resolve-a-remark-on-a-feature-card", "1907c3eb")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class LeaveAndResolveARemarkOnAFeatureCardJourney
{
    private const string Alias = "backlog";

    private const string FullName = "JSdotNet/Backlog";

    /// <summary>The chapter the card is drawn from, as the note tools address it.</summary>
    private const string Chapter = ".devbook/domain/devbook/features.md#technology-view";

    /// <summary>The card's key on the Features board: the chapter's anchor.</summary>
    private const string CardKey = "technology-view";

    private const string Body = "Still true?";

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Leave_and_resolve_a_remark_on_a_feature_card()
    {
        E2EBrowser.SkipUnlessEnabled();

        var cancellationToken = TestContext.Current.CancellationToken;
        var appHost = AspireAppHost.ForThisWorktree();
        await appHost.WaitHealthyAsync(DesktopHarness.Resource, TimeSpan.FromMinutes(10), cancellationToken);

        using var mcp = await HarnessMcp.ConnectAsync(appHost, cancellationToken);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await E2EBrowser.LaunchAsync(playwright);
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        var run = JourneyRun.Start<LeaveAndResolveARemarkOnAFeatureCardJourney>(desktop.Page);
        var item = CardItem(desktop);
        var mark = item.GetByTestId("domain-card-remark-mark");
        var thread = desktop.DevbookPane.GetByTestId("domain-feature-detail").GetByTestId("domain-card-remarks");
        string? id = null;

        // The Behaviour view, while on, folds a context's Features row into its
        // Behaviour row; the walk reads the Features page, and puts the flag back
        // as it found it.
        var behaviourWasOn = await desktop.DisableFeatureAsync(BehaviourViewFeature());
        try
        {
            await run.PartAsync("the-card-counts-the-remark-left-on-it", async () =>
            {
                await run.StepAsync("Given the chapter *Technology view* in the devbook context's `features.md` has no remark", async () =>
                {
                    await ClearRemarksAsync(mcp, cancellationToken);
                    var left = await mcp.CallAsync("devbook_list_notes", new JsonObject { ["repository"] = FullName, ["address"] = Chapter }, cancellationToken);
                    Assert.Empty(left["notes"]?.AsArray() ?? []);
                });
                await run.StepAsync("When the reader opens the devbook context's Features page in Unit view", async () =>
                {
                    await OpenFeaturesAsync(desktop);
                    await Interactive.ClickAsync(ModeToggle(desktop, "units"), item);
                });
                await run.StepAsync("And leaves the remark \"Still true?\" on the *Technology view* card", async () =>
                {
                    var card = item.GetByTestId("domain-feature-card");
                    await Interactive.ClickAsync(card, desktop.DevbookPane.Locator($"[data-testid='domain-feature-detail'][data-key='{CardKey}']"));
                    var add = desktop.DevbookPane.GetByTestId("domain-feature-detail").GetByTestId("domain-card-remark-add");
                    var draft = thread.Locator("[data-testid^='markdown-comment-body-']");
                    await Interactive.ClickAsync(add, draft);
                    id = (await draft.First.GetAttributeAsync("data-testid"))!["markdown-comment-body-".Length..];
                    var editor = Remark(thread, id).Locator("textarea");
                    await Interactive.FillAsync(editor, Body);
                    await editor.PressAsync("Enter");
                });
                await run.StepAsync("Then the card shows the remark", () =>
                    Expect(Remark(thread, id!).Locator(".md-comment__body")).ToHaveTextAsync(Body));
                await run.StepAsync("And the card's remark mark reads 1", async () =>
                {
                    await Expect(mark).ToHaveAttributeAsync("data-state", "open");
                    await Expect(mark.Locator(".devbook-remark-mark__pill")).ToHaveTextAsync("1");
                });
                await item.ScrollIntoViewIfNeededAsync();
                await run.Shot("card-remark-left");
            });

            await run.PartAsync("as-written-shows-the-remark-beside-the-chapters-heading", async () =>
            {
                var row = desktop.DevbookPane.GetByTestId("domain-chapter-file").Locator(".md-block-row")
                    .Filter(new LocatorFilterOptions { Has = desktop.Page.Locator($"[data-testid='markdown-comment-body-{id}']") });
                await run.StepAsync("When the reader opens `features.md` As written", () =>
                {
                    Assert.True(id is not null, "The first part left no remark to find.");
                    return Interactive.ClickAsync(ModeToggle(desktop, "written"), desktop.DevbookPane.GetByTestId("domain-chapter-file"));
                });
                await run.StepAsync("Then \"Still true?\" shows beside the *Technology view* heading", async () =>
                {
                    await Expect(row).ToHaveCountAsync(1, new() { Timeout = 30_000 });
                    await Expect(row.Locator(".md-block").First).ToContainTextAsync("Technology view");
                    await Expect(row.Locator($"[data-testid='markdown-comment-body-{id}'] .md-comment__body")).ToHaveTextAsync(Body);
                    await row.ScrollIntoViewIfNeededAsync();
                });
                await run.Shot("card-remark-as-written");
            });

            await run.PartAsync("resolving-it-from-the-card-leaves-the-resolved-ring", async () =>
            {
                await run.StepAsync("Given the reader is back on the Features page in Unit view", async () =>
                {
                    Assert.True(id is not null, "The first part left no remark to resolve.");
                    await Interactive.ClickAsync(ModeToggle(desktop, "units"), item);
                    await Interactive.ClickAsync(item.GetByTestId("domain-feature-card"), Remark(thread, id!));
                });
                await run.StepAsync("When the reader resolves \"Still true?\" on the *Technology view* card", () =>
                    Interactive.ClickAsync(thread.GetByTestId($"markdown-comment-resolve-{id}"), item.Locator("[data-testid='domain-card-remark-mark'][data-state='resolved']")));
                await run.StepAsync("Then the card's remark mark is a hollow ring with no count", async () =>
                {
                    await Expect(mark).ToHaveAttributeAsync("data-state", "resolved");
                    await Expect(mark.Locator(".devbook-remark-mark__ring")).ToHaveCountAsync(1);
                    await Expect(mark.Locator(".devbook-remark-mark__pill")).ToHaveCountAsync(0);
                });
                await item.ScrollIntoViewIfNeededAsync();
                await run.Shot("card-remark-resolved");
            });

            await run.FinishAsync(cancellationToken);
        }
        finally
        {
            // A token of its own: the test's is already cancelled when its timeout fires.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            try
            {
                // A draft nobody typed into is out of the note tools' reach; Escape
                // abandons it the way the reader would.
                if (id is not null && await Remark(thread, id).Locator("textarea").CountAsync() > 0)
                    await Remark(thread, id).Locator("textarea").PressAsync("Escape");
                await ClearRemarksAsync(mcp, cleanup.Token);
            }
            catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException or PlaywrightException)
            {
                TestContext.Current.SendDiagnosticMessage($"Could not clear the remarks on {Chapter}: {exception.Message}. Remove them on the card by hand.");
            }

            if (behaviourWasOn) await desktop.EnableFeatureAsync(BehaviourViewFeature());
        }
    }

    /// <summary>The <i>Technology view</i> card's item on the Features board: the card
    /// and, beside it, its remark mark.</summary>
    private static ILocator CardItem(DesktopHarness desktop) =>
        desktop.DevbookPane.GetByTestId("domain-features-board").Locator("li.domain-features__card-item")
            .Filter(new LocatorFilterOptions { Has = desktop.Page.Locator($"[data-testid='domain-feature-card'][data-key='{CardKey}']") });

    /// <summary>One remark in the card's thread, by its id.</summary>
    private static ILocator Remark(ILocator thread, string id) =>
        thread.Locator($"[data-testid='markdown-comment-body-{id}']");

    /// <summary>The Domain view's Unit view or As written toggle.</summary>
    private static ILocator ModeToggle(DesktopHarness desktop, string mode) =>
        desktop.DevbookPane.GetByTestId($"domain-view-mode-{mode}");

    /// <summary>Resolves every open remark on the chapter, then removes the resolved,
    /// through the note tools: none typed into is left on it on the default branch.</summary>
    private static async Task ClearRemarksAsync(HarnessMcp mcp, CancellationToken cancellationToken)
    {
        var listed = await mcp.CallAsync("devbook_list_notes", new JsonObject { ["repository"] = FullName, ["address"] = Chapter }, cancellationToken);
        foreach (var note in listed["notes"]?.AsArray() ?? [])
        {
            if (note?["status"]?.GetValue<string>() != "open") continue;
            await mcp.CallAsync("devbook_resolve_note", new JsonObject { ["repository"] = FullName, ["id"] = note["id"]!.GetValue<string>() }, cancellationToken);
        }

        await mcp.CallAsync("devbook_remove_resolved_notes", new JsonObject { ["repository"] = FullName, ["address"] = Chapter }, cancellationToken);
    }

    /// <summary>Opens the devbook context's Features page from <c>backlog</c>'s
    /// Domain area, the way a reader does: the context's menu row unfolded, then the
    /// file's row pressed.</summary>
    private static async Task OpenFeaturesAsync(DesktopHarness desktop)
    {
        await desktop.CloseDevbookAsync();
        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();
        await desktop.PressScopeChipAsync(desktop.RepositoryChip(Alias));
        await desktop.ShowDevbookAsync();
        await desktop.OpenAreaAsync("Domain");

        // A press toggles a folder, so it is pressed only while folded: a second
        // press while its rows are still on their way would fold it again.
        var context = desktop.DevbookPane.Locator(".devbook-menu__item").Filter(new LocatorFilterOptions { HasTextRegex = new Regex("^\\s*Devbook\\s*$") }).First;
        await Interactive.RepeatAsync(
            async () =>
            {
                if (await context.GetAttributeAsync("aria-expanded") != "true") await context.ClickAsync();
            },
            async () => await context.GetAttributeAsync("aria-expanded") == "true",
            "unfolding the devbook context");
        var row = desktop.DevbookMenuFile("Features").First;
        await Expect(row).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Interactive.ClickAsync(row, desktop.DevbookPane.GetByTestId("domain-features-board"));
    }

    [GeneratedRegex("^Behaviour view")]
    private static partial Regex BehaviourViewFeature();
}
