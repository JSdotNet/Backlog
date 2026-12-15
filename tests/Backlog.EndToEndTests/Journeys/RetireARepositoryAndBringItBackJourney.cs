using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/repositories/scenarios.md#retire-a-repository-and-bring-it-back</c>:
/// a person archives a repository in Settings and unarchives it again.
///
/// <para>The repository is one of this walk's own, <c>retire-e2e</c> for
/// <c>JSdotNet/backlog-retire-e2e</c>, registered the way a person registers one, with
/// a clone under <c>%TEMP%\backlog-e2e-retire-*</c> holding one Architecture chapter.
/// GitHub does not know it, which the row says beside its state. Show archived is the
/// device's; the walk puts it back as it found it and removes the repository, pass or
/// fail.</para>
/// </summary>
[Journey(".devbook/domain/repositories/scenarios.md#retire-a-repository-and-bring-it-back", "a90730b5")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class RetireARepositoryAndBringItBackJourney
{
    private const string Alias = "retire-e2e";

    private const string FullName = "JSdotNet/backlog-retire-e2e";

    private const string Chapter = """
        # Introduction and Goals

        ```meta
        ```

        The shop sells tea to people who like tea.

        ## Quality Goals

        ```meta
        ```

        Orders are placed in under a minute.
        """;

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Retire_a_repository_and_bring_it_back()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("BACKLOG_E2E") == "1",
            "Browser end-to-end tests run against a running AppHost; set BACKLOG_E2E=1 to run them (tests/Backlog.EndToEndTests/README.md).");

        var cancellationToken = TestContext.Current.CancellationToken;
        var appHost = AspireAppHost.ForThisWorktree();
        await appHost.WaitHealthyAsync(DesktopHarness.Resource, TimeSpan.FromMinutes(10), cancellationToken);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("BACKLOG_E2E_HEADED") != "1",
            Channel = Environment.GetEnvironmentVariable("BACKLOG_E2E_BROWSER_CHANNEL") is { Length: > 0 } channel ? channel : null,
        });
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        var run = JourneyRun.Start<RetireARepositoryAndBringItBackJourney>(desktop.Page);
        var page = desktop.Page;

        using var clone = new TemporaryDirectory($"backlog-e2e-retire-{DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture)}");
        bool? showArchivedBefore = null;
        var card = page.GetByTestId("github-repo-card");
        var archivedChip = page.Locator("[data-testid='repository-filter-option'][data-archived='true']").Filter(new LocatorFilterOptions { HasText = Alias });
        var anyChip = page.GetByTestId("repository-filter-option").Filter(new LocatorFilterOptions { HasText = Alias });
        var remarkControls = desktop.ArchitectureChapter.Locator("[data-testid^='markdown-comment-']");

        try
        {
            await run.PartAsync("the-repository-reads-archived", async () =>
            {
                await run.StepAsync("Given a registered repository with a local clone holding a devbook", async () =>
                {
                    await WriteCloneAsync(clone.Path, cancellationToken);
                    await desktop.RemoveRepositoryAsync(Alias);
                    await desktop.AddRepositoryAsync(Alias, FullName, clone.Path);
                    showArchivedBefore = await ShowArchivedAsync(desktop);
                });
                await run.StepAsync("When the person opens its row in Settings › Repositories and chooses Archive", async () =>
                {
                    await desktop.OpenSettingsAsync("repositories");
                    await OpenCardAsync(desktop);
                    await Interactive.ClickAsync(card.GetByTestId("archive-repository-button"), card.GetByTestId("unarchive-repository-button"));
                });
                await run.StepAsync("Then the row stays in the list, marked Archived", () =>
                    Expect(desktop.RepositoryRow(Alias).GetByTestId("repo-table-archived")).ToHaveTextAsync("Archived"));
                await run.StepAsync("And its card offers Unarchive", () =>
                    Expect(card.GetByTestId("unarchive-repository-button")).ToBeVisibleAsync());
                await desktop.RepositoryRow(Alias).ScrollIntoViewIfNeededAsync();
                await run.Shot("row-archived");
            });

            await run.PartAsync("its-chip-leaves-the-scope", async () =>
            {
                await run.StepAsync("Given show archived is off", () => SetShowArchivedAsync(desktop, false));
                await run.StepAsync("When the desktop shell opens", () => desktop.ShowAllTasksAsync());
                await run.StepAsync("Then the scope offers no chip for the repository", async () =>
                {
                    await Expect(page.GetByTestId("repository-filter-option").First).ToBeVisibleAsync();
                    await Expect(anyChip).ToHaveCountAsync(0);
                });
                await run.Shot("chip-gone");
            });

            await run.PartAsync("show-archived-offers-it-marked-archived", async () =>
            {
                await run.StepAsync("When the person turns show archived on", () => SetShowArchivedAsync(desktop, true));
                await run.StepAsync("Then the scope offers the repository's chip, marked archived", async () =>
                {
                    await Expect(archivedChip).ToBeVisibleAsync();
                    await Expect(archivedChip).ToContainTextAsync("(archived)");
                });
                await run.Shot("chip-archived");
            });

            await run.PartAsync("its-devbook-reads-without-remarks", async () =>
            {
                await run.StepAsync("When the person scopes to the repository and opens a chapter of its devbook", () =>
                    OpenChapterAsync(desktop, archivedChip));
                await run.StepAsync("Then the chapter reads", () =>
                    Expect(desktop.ArchitectureChapter).ToContainTextAsync("The shop sells tea to people who like tea."));
                await run.StepAsync("And no remark control is offered", () =>
                    Expect(remarkControls).ToHaveCountAsync(0));
                await run.Shot("devbook-read-only");
            });

            await run.PartAsync("unarchived-its-devbook-takes-remarks-again", async () =>
            {
                await run.StepAsync("When the person chooses Unarchive on the repository's row", async () =>
                {
                    await desktop.OpenSettingsAsync("repositories");
                    await OpenCardAsync(desktop);
                    await Interactive.ClickAsync(card.GetByTestId("unarchive-repository-button"), card.GetByTestId("archive-repository-button"));
                });
                await run.StepAsync("And opens the same chapter of its devbook", () =>
                    OpenChapterAsync(desktop, desktop.RepositoryChip(Alias)));
                await run.StepAsync("Then the chapter offers a remark control on each passage", async () =>
                {
                    await Expect(desktop.ArchitectureChapter).ToContainTextAsync("The shop sells tea to people who like tea.");
                    await Expect(remarkControls.First).ToBeAttachedAsync(new() { Timeout = 30_000 });
                    Assert.True(await remarkControls.CountAsync() >= 2, "Each passage of the chapter offers a remark control.");
                });
                // A passage's remark control shows while the passage is hovered.
                await desktop.ArchitectureChapter.Locator(".md-block-row").Nth(1).HoverAsync();
                await run.Shot("devbook-remarks-back");
            });
        }
        finally
        {
            await RestoreAsync(desktop, showArchivedBefore);
        }

        await run.FinishAsync(cancellationToken);
    }

    /// <summary>A clone the way <c>git clone</c> leaves one: a repository with one
    /// commit holding one Architecture chapter.</summary>
    private static async Task WriteCloneAsync(string folder, CancellationToken cancellationToken)
    {
        var arc42 = Path.Combine(folder, ".devbook", "arc42");
        Directory.CreateDirectory(arc42);
        await File.WriteAllTextAsync(Path.Combine(arc42, "01-introduction-and-goals.md"), Chapter + "\n", cancellationToken);
        foreach (var arguments in new[]
                 {
                     new[] { "-C", folder, "init", "-q" },
                     ["-C", folder, "add", "-A"],
                     ["-C", folder, "-c", "user.email=e2e@example.invalid", "-c", "user.name=e2e", "commit", "-q", "-m", "A devbook to read"]
                 })
        {
            var (exit, output) = await JourneyRun.RunAsync("git", arguments, cancellationToken);
            Assert.True(exit == 0, $"git {string.Join(' ', arguments)}: {output}");
        }
    }

    private static Task OpenCardAsync(DesktopHarness desktop) =>
        Interactive.RepeatAsync(
            async () =>
            {
                var edit = desktop.RepositoryRow(Alias).GetByTestId("repo-edit");
                if (await edit.GetAttributeAsync("aria-expanded") != "true") await edit.ClickAsync();
            },
            async () => await desktop.RepositoryRow(Alias).GetByTestId("repo-edit").GetAttributeAsync("aria-expanded") == "true"
                        && await desktop.Page.GetByTestId("github-repo-card").CountAsync() > 0,
            $"opening {Alias}'s card");

    /// <summary>Presses the repository's chip alone and opens its Architecture
    /// chapter in the Devbook.</summary>
    private static async Task OpenChapterAsync(DesktopHarness desktop, ILocator chip)
    {
        await desktop.CloseDevbookAsync();
        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();
        await desktop.PressScopeChipAsync(chip);
        await desktop.ShowDevbookAsync();
        await desktop.OpenArchitectureChapterAsync(IntroductionAndGoals());
    }

    private static ILocator ShowArchivedSwitch(DesktopHarness desktop) => desktop.Page.Locator("#show-archived-switch");

    /// <summary>Show archived as the footer's settings menu reads it.</summary>
    private static async Task<bool> ShowArchivedAsync(DesktopHarness desktop)
    {
        await OpenSettingsMenuAsync(desktop);
        var on = await ShowArchivedSwitch(desktop).GetAttributeAsync("aria-checked") == "true";
        await desktop.Page.Keyboard.PressAsync("Escape");
        return on;
    }

    /// <summary>Sets show archived from the footer's settings menu, then closes it.</summary>
    private static async Task SetShowArchivedAsync(DesktopHarness desktop, bool on)
    {
        await OpenSettingsMenuAsync(desktop);
        var toggle = ShowArchivedSwitch(desktop);
        var wanted = on ? "true" : "false";
        await Interactive.RepeatAsync(
            async () =>
            {
                if (await toggle.GetAttributeAsync("aria-checked") != wanted) await toggle.ClickAsync();
            },
            async () => await toggle.GetAttributeAsync("aria-checked") == wanted,
            $"turning show archived {(on ? "on" : "off")}");
        await desktop.Page.Keyboard.PressAsync("Escape");
    }

    private static async Task OpenSettingsMenuAsync(DesktopHarness desktop)
    {
        // The footer's menu is the shell's; Settings has a footer of its own.
        if (desktop.Page.Url.Contains("/settings", StringComparison.Ordinal)) await desktop.ShowTasksAsync();

        var button = desktop.Page.GetByTestId("app-settings-menu-button");
        await Interactive.RepeatAsync(
            async () =>
            {
                if (!await ShowArchivedSwitch(desktop).IsVisibleAsync()) await button.ClickAsync();
            },
            () => ShowArchivedSwitch(desktop).IsVisibleAsync(),
            "opening the footer's settings menu");
    }

    /// <summary>Puts show archived back as the walk found it — while the repository is
    /// still archived, since the switch is offered only when one is — and removes the
    /// repository.</summary>
    private static async Task RestoreAsync(DesktopHarness desktop, bool? showArchivedBefore)
    {
        try
        {
            if (showArchivedBefore is { } before && await ShowArchivedAsync(desktop) != before)
            {
                await desktop.OpenSettingsAsync("repositories");
                if (await desktop.RepositoryRow(Alias).CountAsync() > 0)
                {
                    await OpenCardAsync(desktop);
                    var archive = desktop.Page.GetByTestId("github-repo-card").GetByTestId("archive-repository-button");
                    if (await archive.CountAsync() > 0) await Interactive.ClickAsync(archive, desktop.Page.GetByTestId("github-repo-card").GetByTestId("unarchive-repository-button"));
                    await SetShowArchivedAsync(desktop, before);
                }
            }
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            TestContext.Current.SendDiagnosticMessage($"Could not put show archived back to {showArchivedBefore}: {exception.Message}");
        }

        try
        {
            await desktop.RemoveRepositoryAsync(Alias);
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            TestContext.Current.SendDiagnosticMessage($"Could not remove {Alias} ({FullName}): {exception.Message}. Remove it in Settings › Repositories by hand.");
        }
    }

    [GeneratedRegex("Introduction and Goals")]
    private static partial Regex IntroductionAndGoals();
}
