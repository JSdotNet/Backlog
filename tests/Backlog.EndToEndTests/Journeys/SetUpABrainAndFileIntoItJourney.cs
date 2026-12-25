using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/brain/scenarios.md#set-up-a-brain-and-file-into-it</c>:
/// a person with no Brain sets one up from the Brain chip, files an Inbox capture
/// into it, and follows a note's <c>repo:</c> link into <c>backlog</c>'s devbook and back.
///
/// <para>It brings its own Brain folder under the temp folder and puts the harness's
/// setting back afterwards, pass or fail (<see cref="BrainScenario"/>), so it runs in
/// the Brain tests' collection, never beside them.</para>
/// </summary>
[Journey(".devbook/domain/brain/scenarios.md#set-up-a-brain-and-file-into-it", "0a1ab3bf")]
[Collection(BrainCollection.Name)]
public sealed partial class SetUpABrainAndFileIntoItJourney
{
    private const string Adr = ".devbook/arc42/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md";

    /// <summary>A sentence of ADR 0092, so the pane is known to show that chapter.</summary>
    private const string AdrSentence = "The Brain is the person's own notes.";

    private static readonly string[] ParaFolders = ["_inbox", "projects", "areas", "resources", "someday", "archive"];

    /// <summary>The tabs of the areas Create conventions declares, in their order; tabs
    /// that are no area, such as the journal, follow them.</summary>
    private static readonly string[] Areas = ["Inbox", "Projects", "Areas", "Resources", "Someday", "Archive"];

    private static readonly string[] Templates = ["meeting-note.md", "book.md", "journal.md"];

    [Fact(Timeout = 15 * 60 * 1000)]
    public async Task Set_up_a_brain_and_file_into_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("journey", cancellationToken);
        var desktop = scenario.Desktop;
        var run = JourneyRun.Start<SetUpABrainAndFileIntoItJourney>(desktop.Page);
        var article = $"Event sourcing in practice {scenario.Token}";

        await run.PartAsync("the-brain-asks-for-a-folder-on-first-use", async () =>
        {
            await run.StepAsync("Given no Brain folder is set", async () =>
            {
                await desktop.OpenBrainCardAsync();
                await desktop.SetBrainFolderAsync("");
            });
            await run.StepAsync("When the person presses the chip reading Set up your Brain", async () =>
            {
                await desktop.ShowAllTasksAsync();
                await desktop.ClearScopeAsync();
                await Expect(desktop.BrainChip).ToHaveTextAsync("Set up your Brain");
                await desktop.PressScopeChipAsync(desktop.BrainChip);
            });
            await run.StepAsync("Then only the tasks with no repository are listed", () =>
                Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-pressed", "true"));
            await run.StepAsync("And the Brain window asks for a folder", async () =>
            {
                await desktop.ShowBrainAsync();
                await Expect(desktop.Page.GetByTestId("devbook-brain-first-use")).ToBeVisibleAsync();
            });
            await run.Shot("brain-asks-for-folder");
        });

        await run.PartAsync("create-conventions-scaffolds-the-folder", async () =>
        {
            await run.StepAsync("Given the person set an empty folder as the Brain", async () =>
            {
                await scenario.UseFolderAsync();
                Assert.Empty(Directory.EnumerateFileSystemEntries(scenario.Folder));
            });
            await run.StepAsync("When they press Create conventions", () => desktop.CreateConventionsAsync());
            await run.StepAsync("Then the folder holds `README.md`, `CONVENTIONS.md` and the folders `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive`", () =>
            {
                Assert.True(File.Exists(Path.Combine(scenario.Folder, "README.md")));
                Assert.True(File.Exists(Path.Combine(scenario.Folder, "CONVENTIONS.md")));
                Assert.All(ParaFolders, folder => Assert.True(Directory.Exists(Path.Combine(scenario.Folder, folder)), $"{folder} was not scaffolded"));
                return Task.CompletedTask;
            });
            await run.StepAsync("And `_templates/` holds `meeting-note.md`, `book.md` and `journal.md`", () =>
            {
                Assert.All(Templates, template => Assert.True(File.Exists(Path.Combine(scenario.Folder, "_templates", template)), $"{template} was not written"));
                return Task.CompletedTask;
            });
            await run.StepAsync("And the chip reads Brain", async () =>
            {
                await desktop.ShowAllTasksAsync();
                await Expect(desktop.BrainChip).ToHaveTextAsync("Brain");
                await desktop.ClearScopeAsync();
            });
            await run.StepAsync("And the Brain window shows a tab per area", async () =>
            {
                await desktop.ShowBrainAsync();
                await Expect(desktop.BrainBadge).ToHaveTextAsync("Brain");
                for (var area = 0; area < Areas.Length; area++) await Expect(desktop.BrainAreaTabs.Nth(area)).ToHaveTextAsync(Areas[area]);
            });
            await run.Shot("conventions-created");
        });

        await run.PartAsync("a-capture-filed-to-brain-is-a-note-in-the-inbox-area", async () =>
        {
            await run.StepAsync("Given the Inbox holds a captured article titled \"Event sourcing in practice\"", () =>
                desktop.CaptureIntoInboxAsync(article));
            await run.StepAsync("When the person routes it To Brain", async () =>
            {
                await desktop.OpenInboxItemAsync(article);
                var said = await desktop.RouteOpenItemToBrainAsync();
                Assert.Contains("_inbox/", said, StringComparison.Ordinal);
            });
            await run.StepAsync("Then the item leaves the queue as routed", () =>
                Expect(desktop.Page.Locator("#inbox-pane").GetByText(article).First).ToBeVisibleAsync());
            await run.StepAsync("And the `_inbox` area of the Brain window lists a note with that title", async () =>
            {
                var note = Assert.Single(scenario.NotesIn("_inbox"));
                Assert.StartsWith($"# {article}", await File.ReadAllTextAsync(note, cancellationToken), StringComparison.Ordinal);
                await desktop.ShowBrainAsync();
                await desktop.OpenAreaAsync(await InboxAreaAsync(desktop));
                var queue = desktop.DevbookPane.GetByRole(AriaRole.Region, new LocatorGetByRoleOptions { Name = "Inbox queue" });
                await Expect(queue.GetByRole(AriaRole.Button).Filter(new LocatorFilterOptions { HasText = article })).ToBeVisibleAsync(new() { Timeout = 30_000 });
            });
            await run.Shot("filed-to-brain");
        });

        await run.PartAsync("a-repo-link-opens-the-repository-chapter", async () =>
        {
            await run.StepAsync("Given a Brain note linking `repo:backlog/.devbook/arc42/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md`", async () =>
            {
                scenario.Write("projects/plan.md", $"# Plan\n\nSee [the Brain decision](repo:backlog/{Adr}).\n");
                await desktop.ShowAllTasksAsync();
                await desktop.ClearScopeAsync();
                await desktop.PressScopeChipAsync(desktop.BrainChip);
                await desktop.ShowDevbookInMainWindowAsync();
                var projects = (await desktop.BrainAreasAsync()).First(area => ProjectsArea().IsMatch(area));
                await Interactive.EventuallyAsync(
                    async () =>
                    {
                        await desktop.OpenAreaAsync(projects);
                        return await desktop.BrainNote("Plan").CountAsync() > 0;
                    },
                    TimeSpan.FromSeconds(60),
                    "the new note to show in its area");
                await Expect(desktop.Page.GetByTestId("brain-repo-link")).ToHaveAttributeAsync("data-resolved", "true");
            });
            await run.StepAsync("When the person follows the link's chip", () => desktop.FollowRepoLinkAsync());
            await run.StepAsync("Then the Devbook pane shows that chapter of `backlog`", async () =>
            {
                await Expect(desktop.DevbookPane).ToContainTextAsync(AdrSentence);
                await Expect(desktop.BrainBadge).ToHaveCountAsync(0);
            });
            await run.Shot("repo-link-opened");
        });

        await run.PartAsync("the-brain-chip-brings-the-brain-back", async () =>
        {
            await run.StepAsync("Given the person followed the note's link into `backlog`", () =>
                Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-pressed", "true"));
            await run.StepAsync("When they press the Brain chip", () => desktop.BrainChip.ClickAsync());
            await run.StepAsync("Then the Devbook pane shows the Brain again", async () =>
            {
                await Expect(desktop.BrainBadge).ToHaveTextAsync("Brain");
                await Expect(desktop.DevbookPane).Not.ToContainTextAsync(AdrSentence);
            });
            await run.Shot("brain-back");
        });

        await run.FinishAsync(cancellationToken);
    }

    /// <summary>The tab of the Brain's inbox area, whatever the conventions call it.</summary>
    private static async Task<string> InboxAreaAsync(DesktopHarness desktop) =>
        (await desktop.BrainAreasAsync()).First(area => InboxArea().IsMatch(area));

    [GeneratedRegex("inbox", RegexOptions.IgnoreCase)]
    private static partial Regex InboxArea();

    [GeneratedRegex("project", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectsArea();
}
