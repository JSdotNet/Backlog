using Backlog.Desktop.UI.PullRequests;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.UI.PullRequests;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The verdict of one pull request where the shell brings the screens together: the pull
/// requests pane, a session's card and a task's row (local ADR 0102). The pane's own tests are
/// in <c>Backlog.Modules.Repositories.UnitTests</c>.
/// </summary>
public sealed class PullRequestVerdictAcrossScreensTests : PullRequestsPaneFixture
{
    /// <summary>
    /// One pull request, one verdict, on all three screens (local ADR 0102, V2): the Pull
    /// requests pane, a task's row and a session's card place it by one rule
    /// (<see cref="PullRequestStacks.PlaceAmong"/>) over its repository's whole open
    /// list, so they agree on its label and on whether it waits on another —
    /// <list type="bullet">
    /// <item>a pinned pull request its repository's list does not hold, on a base no
    /// listed head explains: it waits on nothing, so all three give its verdict;</item>
    /// <item>a pin outside the pane's scope whose parent its repository's list holds: all
    /// three stack it on that parent, and none offers its merge;</item>
    /// <item>a pin whose repository's list could not be read, on a base other than the
    /// default branch: its place cannot be told, so none gives a verdict.</item>
    /// </list>
    /// </summary>
    [Theory]
    [InlineData("unlisted, no listed parent", "Ready to merge", false)]
    [InlineData("out-of-scope pin, listed parent", "Ready to merge", true)]
    [InlineData("list read failed", null, false)]
    [InlineData("capped list, parent beyond it", null, false)]
    [InlineData("capped list, listed parent", "Ready to merge", true)]
    public async Task All_three_screens_give_a_pull_request_one_verdict(string situation, string? label, bool stacked)
    {
        var client = new StubClient().Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3));
        GitHubOpenPullRequest pinned;
        string[]? scope = null;
        switch (situation)
        {
            case "unlisted, no listed parent":
                pinned = Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "plan/foo") with { DefaultBranch = "main" };
                client.Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
                break;
            case "out-of-scope pin, listed parent":
                pinned = Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "feature-6") with { DefaultBranch = "main" };
                client.Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 6), pinned);
                scope = ["almanac"];
                break;
            case "capped list, listed parent":
                // Fifty open pull requests fill the list, #6 and #9 among them.
                pinned = Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "feature-6") with { DefaultBranch = "main" };
                client.Lists("JSdotNet/Backlog", [.. Enumerable.Range(100, 48).Select(number => Pull("JSdotNet/Backlog", number)), Pull("JSdotNet/Backlog", 6), pinned]);
                break;
            case "capped list, parent beyond it":
                // Fifty open pull requests fill the list; #8, whose head #9 is based on,
                // is open but older than all of them.
                pinned = Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "feature-8") with { DefaultBranch = "main" };
                client.Lists("JSdotNet/Backlog", [.. Enumerable.Range(100, 50).Select(number => Pull("JSdotNet/Backlog", number))]);
                break;
            default:
                pinned = Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "plan/foo") with { DefaultBranch = "main" };
                client.Refuses("JSdotNet/Backlog", "GitHub refused the list.");
                break;
        }

        client.Finds(pinned);
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 9)));
        var pane = scope is null
            ? context.Render<PullRequestsPane>()
            : context.Render<PullRequestsPane>(parameters => parameters.Add(p => p.RepositoryScope, scope));
        var contract = context.Services.GetRequiredService<IPullRequests>();

        pane.WaitForAssertion(() => Assert.Equal(
            label ?? "Open",
            Row(pane, "JSdotNet/Backlog#9").QuerySelector("[data-testid='pull-request-verdict']")!.TextContent.Trim()));
        var row = (await new Backlog.Modules.Work.FileSystem.LinkedPullRequestStates(contract)
            .StatesOfAsync([new Backlog.Modules.Work.Contracts.Tasks.Services.LinkedPullRequestKey("JSdotNet/Backlog", 9)], cancellationToken: TestContext.Current.CancellationToken))
            .States.Single().Value;
        var card = await SessionPullRequestStatuses.ReadAsync(
            contract,
            new DeliveryRunReference(DeliveryRunReferenceKind.PullRequest, "PR #9", Title: null, Url: null, Repository: "JSdotNet/Backlog"));

        Assert.Equal(label, row.VerdictLabel);
        Assert.Equal(label, card?.Label);
        Assert.Equal(stacked, Row(pane, "JSdotNet/Backlog#9").QuerySelector("[data-testid='pull-request-waits-on']") is not null);
        Assert.Equal(stacked, card?.Reason?.Contains("waits on #6", StringComparison.Ordinal) == true);
        Assert.Equal(label is null || stacked, row.MergeOffer is null);
    }

    /// <summary>
    /// An open pull request whose place cannot be told — its repository's list was
    /// refused — is no closed one: its chip and banner wear the quiet tone, and the banner
    /// says why it has no verdict. An auto-merge GitHub holds for it can still be
    /// withdrawn, and that is the only act offered.
    /// </summary>
    [Fact]
    public async Task An_unplaced_pull_request_is_quiet_and_offers_only_the_withdrawal_of_its_auto_merge()
    {
        var client = new StubClient().Refuses("JSdotNet/Backlog", "GitHub refused the list.");
        client.Finds(Pull("JSdotNet/Backlog", 9, autoMerge: true, baseRef: "plan/foo") with { DefaultBranch = "main" });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 9)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Contains("badge--tone-quiet", Row(pane, "JSdotNet/Backlog#9").QuerySelector("[data-testid='pull-request-verdict']")!.ClassList));
        Select(pane, "JSdotNet/Backlog#9");

        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Contains("pull-request-banner--quiet", banner.ClassList);
            Assert.Contains("could not be read", banner.TextContent, StringComparison.Ordinal);
            Assert.Equal(["Cancel auto-merge"], banner.QuerySelectorAll("button").Select(button => button.TextContent.Trim()));
        });
        var row = (await new Backlog.Modules.Work.FileSystem.LinkedPullRequestStates(context.Services.GetRequiredService<IPullRequests>())
            .StatesOfAsync([new Backlog.Modules.Work.Contracts.Tasks.Services.LinkedPullRequestKey("JSdotNet/Backlog", 9)], cancellationToken: TestContext.Current.CancellationToken))
            .States.Single().Value;
        Assert.Equal(Backlog.Modules.Work.Contracts.Tasks.Services.LinkedPullRequestMerge.CancelAutoMerge, row.MergeOffer);
    }
}
