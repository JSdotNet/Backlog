using Backlog.Desktop.Composition;
using Backlog.Desktop.UI.PullRequests;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Extensions;
using Backlog.Modules.Sessions.Contracts;
using Backlog.UI.Components.Feedback;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The pull requests pane reads every registered repository through Repository
/// Management's contract and triages it: lane tiles, a list grouped by lane, and the
/// detail of the pull request the reader picked. What is asserted here is the pane's
/// own part: that it opens on the reader's own pull requests and Everyone's widens it,
/// that the header's scope and a pressed lane narrow it, that the detail offers exactly
/// the acts its verdict names and each reaches GitHub, that a repository GitHub would
/// not answer for is named without taking the others with it, and that the detail
/// leads back to the task and the session a pull request came from.
/// <para>
/// The contract is the real module over the real <see cref="GitHubIntegration"/> and a
/// client double, so the per-repository failure handling and the refusal wording under
/// test are the ones the app runs. bUnit swallows an exception thrown from a click handler, so
/// every act is asserted by its effect — what the client was asked, what the toast
/// said, what the list shows after the re-read — never by the absence of a throw.
/// </para>
/// </summary>
public sealed class PullRequestsPaneTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-pull-requests-pane-tests");

    public void Dispose() => _temp.Dispose();

    /// <summary>No close of its own (interaction-guidelines.md#shell-header, "A surface
    /// draws no close of its own"): the Pull requests option, Escape, or the OS close of
    /// a window of its own is the way out.</summary>
    [Fact]
    public void The_pane_draws_no_close_of_its_own()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("[data-testid='pull-request-row']")));
        Assert.Empty(pane.FindAll("[aria-label='Close pull requests pane']"));
        Assert.DoesNotContain(pane.FindAll(".pull-requests-panel__header-actions button"), button => button.TextContent.Trim() == "✕");
    }

    [Fact]
    public void Every_repositorys_open_pull_requests_are_rows_newest_update_first()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, updated: Noon.AddHours(-2)))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2, updated: Noon.AddHours(-1)));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var rows = pane.FindAll("[data-testid='pull-request-row']");
            Assert.Equal(2, rows.Count);
            Assert.Equal(["JSdotNet/Almanac#2", "JSdotNet/Backlog#1"], rows.Select(row => row.GetAttribute("data-pull-request")));

            // The repository by its alias, the head branch, and the title.
            Assert.Equal("almanac", rows[0].QuerySelector("[data-testid='pull-request-repository']")!.TextContent.Trim());
            Assert.Contains("feature-2", rows[0].TextContent, StringComparison.Ordinal);
            Assert.Contains("Pull request 2", rows[0].TextContent, StringComparison.Ordinal);

            // The detail of the first: the pull request as an anchor to GitHub, and the
            // branch it would merge where.
            var detail = Detail(pane);
            Assert.Equal("JSdotNet/Almanac#2", detail.GetAttribute("data-pull-request"));
            Assert.Equal("https://github.com/JSdotNet/Almanac/pull/2", detail.QuerySelector("a[data-testid='pull-request-link']")!.GetAttribute("href"));
            Assert.Contains("feature-2 → main", detail.TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The goal control the host cascades sits in the picked pull request's
    /// head line, for that pull request: the rows are whole toggles, and a button cannot
    /// sit inside one. With no slot cascaded the head line is what it was.</summary>
    [Fact]
    public void The_detail_head_line_draws_the_goal_for_the_picked_pull_request()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, updated: Noon.AddHours(-2)))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2, updated: Noon.AddHours(-1)));
        using var context = Context(client);
        var drawn = new List<Backlog.UI.Components.Goals.GoalSubject>();
        var slot = new Backlog.UI.Components.Goals.GoalControlSlot(subject => builder =>
        {
            drawn.Add(subject);
            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "data-testid", "goal-slot");
            builder.CloseElement();
        });

        var pane = context.Render<PullRequestsPane>(parameters => parameters.AddCascadingValue(slot));

        pane.WaitForAssertion(() => Assert.NotNull(Detail(pane).QuerySelector(".pull-request-detail__line [data-testid='goal-slot']")));
        Assert.Equal([Backlog.UI.Components.Goals.GoalSubject.ForPullRequest("JSdotNet/Almanac", 2)], drawn.Distinct());
        Assert.Empty(pane.FindAll("[data-testid='pull-request-row'] [data-testid='goal-slot']"));

        using var bare = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));
        var unslotted = bare.Render<PullRequestsPane>();
        unslotted.WaitForAssertion(() => Detail(unslotted));
        Assert.Empty(unslotted.FindAll("[data-testid='goal-slot']"));
    }

    /// <summary>Mine on every open, because the list a person opens this for is their
    /// own; Everyone's widens it, and the badge names both numbers while it does
    /// not.</summary>
    [Fact]
    public void Mine_is_the_default_and_everyones_shows_the_rest()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, mine: true),
            Pull("JSdotNet/Backlog", 2, mine: false));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-filter-mine']").GetAttribute("aria-pressed"));
            Assert.Equal("1 of 2 pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
        });

        pane.Find("[data-testid='pull-requests-filter-everyone']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane));
            Assert.Equal("2 pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
        });

        pane.Find("[data-testid='pull-requests-filter-mine']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));
    }

    [Fact]
    public void Nothing_of_the_readers_own_says_where_the_rest_are()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mine: false)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-request-row']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-detail']"));
            var empty = pane.Find("[data-testid='pull-requests-empty']");
            Assert.Contains("None of the open pull requests is yours.", empty.TextContent, StringComparison.Ordinal);
            Assert.Contains("Choose Everyone's", empty.TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_header_scope_narrows_the_rows_to_its_repositories()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, ["almanac"]));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#2"], RowKeys(pane));
            Assert.Contains("Narrowed to almanac.", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// Every pull request belongs to a repository, so the list reads the scope without
    /// the Brain (local ADR 0092 §9): the Brain alone reads as nothing pressed, and
    /// every repository's pull requests are listed.
    /// </summary>
    [Fact]
    public void The_brain_alone_lists_every_pull_request()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, [BrainScope.Value]));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#2", "JSdotNet/Backlog#1"], RowKeys(pane).Order());
            Assert.DoesNotContain("Narrowed to", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>Beside a repository the Brain adds nothing: the list holds that
    /// repository's pull requests, as if the repository were pressed alone.</summary>
    [Fact]
    public void The_brain_beside_a_repository_lists_that_repositorys_pull_requests()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, [BrainScope.Value, "almanac"]));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#2"], RowKeys(pane));
            Assert.Contains("Narrowed to almanac.", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>An archived repository is not read from GitHub (local ADR 0102), so the
    /// retired repository GitHub refuses puts no "Couldn't read" line on the pane.</summary>
    [Fact]
    public void An_archived_repository_is_not_read_and_names_no_failure()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Refuses("octo/broken", "Could not resolve to a Repository with the name 'octo/broken'.");
        using var context = Context(client);
        Assert.IsType<Ok>(SettingsOf(context).SetRepositoryArchived("broken", archived: true).Value);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));
        Assert.Empty(pane.FindAll("[data-testid='pull-requests-unreadable']"));
    }

    /// <summary>A repository GitHub would not answer for is named, in its words, with
    /// a Retry — and every other repository is listed as if it were not there.</summary>
    [Fact]
    public void A_repository_that_could_not_be_read_is_named_and_the_others_still_render()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Refuses("octo/broken", "Could not resolve to a Repository with the name 'octo/broken'.");
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane));

            var failure = pane.Find("[data-testid='pull-requests-unreadable']");
            Assert.Equal("alert", failure.GetAttribute("role"));
            Assert.Contains("Couldn't read octo/broken: Could not resolve", failure.TextContent, StringComparison.Ordinal);
            Assert.NotEmpty(pane.FindAll("[data-testid='pull-requests-unreadable-retry']"));
        });
    }

    [Fact]
    public void With_no_repository_registered_the_pane_says_where_to_register_one()
    {
        var client = new StubClient();
        using var context = Context(client, repositories: string.Empty);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.NotEmpty(pane.FindAll("[data-testid='pull-requests-not-configured']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-requests-lanes']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-requests-empty']"));
        });

        Assert.Equal(0, client.ListCalls);
    }

    [Fact]
    public void A_host_without_the_github_adapter_is_the_not_configured_state()
    {
        using var context = new BunitContext();
        context.Services.AddShellStorePorts();
        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-requests-not-configured']")));
    }

    /// <summary>Each act is offered in exactly the state it fits: Update branch on a
    /// branch GitHub reports behind, Ready for review on a draft, and one merge act
    /// that matches what GitHub would accept — or none on a draft, which GitHub
    /// merges no way, and none on a branch in conflict, which no passing check
    /// will ever let merge. An auto-merge GitHub already holds can always be
    /// withdrawn.</summary>
    [Theory]
    [InlineData(false, false, false, false, false, null, "Merge when ready")]
    [InlineData(false, true, false, false, false, null, "Merge now")]
    [InlineData(false, false, true, false, false, null, "Cancel auto-merge")]
    [InlineData(true, false, false, false, false, "ready", null)]
    [InlineData(true, false, true, false, false, "ready", "Cancel auto-merge")]
    [InlineData(false, false, false, true, false, "update-branch", "Merge when ready")]
    [InlineData(false, false, false, false, true, null, null)]
    [InlineData(false, false, true, false, true, null, "Cancel auto-merge")]
    public void Each_act_is_offered_only_in_its_state(
        bool draft, bool mergeReady, bool autoMerge, bool behind, bool conflicts, string? extra, string? merge)
    {
        var pull = Pull("JSdotNet/Backlog", 1, draft: draft, mergeReady: mergeReady, autoMerge: autoMerge, behind: behind, conflicts: conflicts);
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(extra == "update-branch", pane.FindAll("[data-testid='pull-request-update-branch']").Count == 1);
            Assert.Equal(extra == "ready", pane.FindAll("[data-testid='pull-request-ready']").Count == 1);

            var mergeButtons = pane.FindAll("[data-testid='pull-request-merge']");
            if (merge is null)
            {
                Assert.Empty(mergeButtons);
            }
            else
            {
                Assert.Equal(merge, Assert.Single(mergeButtons).TextContent.Trim());
            }
        });
    }

    /// <summary>
    /// The banner offers the acts its verdict names and no others, the secondary
    /// before the primary, each as the control it is: the two that only go and look
    /// are links to GitHub, the rest are the pane's own acts.
    /// </summary>
    [Theory]
    [InlineData("conflicts", "Conflicts", new[] { "pull-request-open-on-github" }, null)]
    [InlineData("failing-actions-run", "FailingChecks", new[] { "pull-request-open-on-github", "pull-request-rerun-failed" }, null)]
    [InlineData("failing-other-check", "FailingChecks", new[] { "pull-request-open-on-github" }, null)]
    [InlineData("changes-requested", "ChangesRequested", new[] { "pull-request-open-review" }, null)]
    [InlineData("behind", "Behind", new[] { "pull-request-merge", "pull-request-update-branch" }, "Merge when ready")]
    [InlineData("behind-by", "Ready", new[] { "pull-request-update-branch", "pull-request-merge" }, "Merge when ready")]
    [InlineData("draft", "Draft", new[] { "pull-request-ready" }, null)]
    [InlineData("checks-running", "ChecksRunning", new[] { "pull-request-merge" }, "Merge when ready")]
    [InlineData("review-required", "ReviewRequired", new[] { "pull-request-merge" }, "Merge when ready")]
    [InlineData("ready-merge-ready", "Ready", new[] { "pull-request-merge" }, "Merge now")]
    [InlineData("ready", "Ready", new[] { "pull-request-merge" }, "Merge when ready")]
    [InlineData("ready-auto-merge-on", "Ready", new[] { "pull-request-merge" }, "Cancel auto-merge")]
    public void The_banner_offers_exactly_the_acts_of_its_verdict(string state, string verdict, string[] acts, string? merge)
    {
        var pull = PullIn(state);
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Equal(verdict, banner.GetAttribute("data-verdict"));

            var controls = banner.QuerySelectorAll(".pull-request-banner__acts > *");
            Assert.Equal(acts, controls.Select(control => control.GetAttribute("data-testid")));

            // The primary is the last, and the only one in the primary style.
            Assert.Contains("btn--primary", controls[^1].ClassList);
            Assert.All(controls.SkipLast(1), control => Assert.DoesNotContain("btn--primary", control.ClassList));

            if (merge is not null)
            {
                Assert.Equal(merge, banner.QuerySelector("[data-testid='pull-request-merge']")!.TextContent.Trim());
            }

            if (banner.QuerySelector("[data-testid='pull-request-open-on-github']") is { } open)
            {
                Assert.Equal("A", open.TagName);
                Assert.Equal("https://github.com/JSdotNet/Backlog/pull/1", open.GetAttribute("href"));
                Assert.Equal("_blank", open.GetAttribute("target"));
            }

            if (banner.QuerySelector("[data-testid='pull-request-open-review']") is { } review)
            {
                Assert.Equal("https://github.com/JSdotNet/Backlog/pull/1/files", review.GetAttribute("href"));
            }
        });
    }

    /// <summary>Behind its base where the repository does not require it, a pull
    /// request is still Ready, but the banner says how far behind — the same count the
    /// Up to date line gives — never that it is up to date.</summary>
    [Fact]
    public void Three_commits_behind()
    {
        // Given
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", PullIn("behind-by")));

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Equal("Ready", banner.GetAttribute("data-verdict"));
            Assert.Contains("3 commits behind main, which this repository does not require it to catch up on.", banner.TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("up to date with main", banner.TextContent, StringComparison.Ordinal);

            var (_, state, words) = Assert.Single(ReadinessLines(pane), entry => entry.Line == "up-to-date");
            Assert.Equal("waiting", state);
            Assert.Equal("3 commits behind main", words);
        });
    }

    /// <summary>A pull request above the bottom of its stack is offered no merge —
    /// merged now it would land on its parent's branch — but an auto-merge GitHub
    /// already holds on it is still the reader's to withdraw.</summary>
    [Fact]
    public void A_stacked_pull_request_offers_no_merge_but_still_cancels_auto_merge()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", mergeReady: true),
            Pull("JSdotNet/Backlog", 12, baseRef: "feature-11", autoMerge: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(3, RowKeys(pane).Count));

        Select(pane, "JSdotNet/Backlog#11");
        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Empty(banner.QuerySelectorAll(".pull-request-banner__acts > *"));
            Assert.Contains("it waits on #10, which has to merge first.", banner.TextContent, StringComparison.Ordinal);
        });

        Select(pane, "JSdotNet/Backlog#12");
        pane.WaitForAssertion(() =>
            Assert.Equal("Cancel auto-merge", Assert.Single(pane.FindAll("[data-testid='pull-request-banner'] [data-testid='pull-request-merge']")).TextContent.Trim()));
    }

    [Fact]
    public void Update_branch_sends_the_head_the_list_read_and_reads_that_repository_again()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, behind: true))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        // The re-read finds the branch up to date.
        client.Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, behind: false));

        pane.Find("[data-testid='pull-request-update-branch']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["update JSdotNet/Backlog#1 sha-1"], client.Acts);
            Assert.Empty(pane.FindAll("[data-testid='pull-request-update-branch']"));

            // One more read, of the repository acted on and no other.
            Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);
            Assert.Equal(2, RowKeys(pane).Count);

            Assert.Contains(Toasts(context), toast => toast.Message == "Asked GitHub to update the branch of JSdotNet/Backlog#1.");
        });
    }

    /// <summary>A merge from the pane is Repositories' command, which reads
    /// the repository again itself; the rows the pane then takes, and the merged pull
    /// request's answer by number, come from that one re-read and send nothing of their
    /// own (local ADR 0102, V10).</summary>
    [Fact]
    public async Task A_merge_from_the_pane_reads_its_repository_once_and_the_pane_takes_its_rows_from_that_read()
    {
        var merged = Pull("JSdotNet/Backlog", 1, mergeReady: true) with { IsMerged = true, MergedAt = Noon };
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: true))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        client.Lists("JSdotNet/Backlog").Finds(merged);
        Select(pane, "JSdotNet/Backlog#1");
        pane.Find("[data-testid='pull-request-merge']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["merge PR_1 Squash"], client.Acts);
            Assert.Equal(["JSdotNet/Almanac#2"], RowKeys(pane));
        });

        var read = await context.Services.GetRequiredService<IPullRequests>()
            .ReadAsync([new PullRequestReference("JSdotNet/Backlog", 1)], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(PullRequestState.Merged, Assert.Single(read.PullRequests).State);
        Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);
        lock (client.PinnedListed) Assert.Equal(["JSdotNet/Backlog 1"], client.PinnedListed);
    }

    /// <summary>A merge from somewhere else — a task's row — is said through the
    /// contract's Changed, and the pane takes that repository's rows again from the
    /// command's re-read, with no read of its own.</summary>
    [Fact]
    public async Task A_merge_from_a_tasks_row_takes_the_row_out_of_the_pane_with_no_read_of_its_own()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: true))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        client.Lists("JSdotNet/Backlog").Finds(Pull("JSdotNet/Backlog", 1) with { IsMerged = true, MergedAt = Noon });
        var result = await context.Services.GetRequiredService<IPullRequests>()
            .MergeAsync(new PullRequestReference("JSdotNet/Backlog", 1), TestContext.Current.CancellationToken);

        Assert.IsNotType<Failure>(result.Value);
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#2"], RowKeys(pane));
            Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);
        });
    }

    /// <summary>Re-run failed only where a failed check is a GitHub Actions run: a
    /// failed check another service set, or an Actions run that passed, offers
    /// nothing.</summary>
    [Theory]
    [InlineData(GitHubCheckState.Failing, 41L, true)]
    [InlineData(GitHubCheckState.Failing, null, false)]
    [InlineData(GitHubCheckState.Passing, 41L, false)]
    [InlineData(GitHubCheckState.Pending, 41L, false)]
    public void Re_run_failed_is_offered_only_for_a_failed_github_actions_run(GitHubCheckState state, long? run, bool offered)
    {
        var pull = Pull("JSdotNet/Backlog", 1) with { Checks = state, HeadChecks = [new GitHubCheck("build", state, null, null, run)] };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(RowKeys(pane));
            Assert.Equal(offered, pane.FindAll("[data-testid='pull-request-rerun-failed']").Count == 1);
        });
    }

    [Fact]
    public void Re_run_failed_reruns_each_failed_actions_run_and_reads_that_repository_again()
    {
        var failing = Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            HeadChecks =
            [
                new GitHubCheck("build", GitHubCheckState.Failing, TimeSpan.FromMinutes(2), null, 41),
                new GitHubCheck("lint", GitHubCheckState.Failing, TimeSpan.FromMinutes(1), null, 41),
                new GitHubCheck("e2e", GitHubCheckState.Failing, TimeSpan.FromMinutes(8), null, 42),
                new GitHubCheck("ci/external", GitHubCheckState.Failing, null, null, null)
            ]
        };
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", failing)
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-rerun-failed']")));

        // The re-read finds the runs going again.
        client.Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Pending,
            HeadChecks = [new GitHubCheck("build", GitHubCheckState.Pending, null, null, 41)]
        });

        pane.Find("[data-testid='pull-request-rerun-failed']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["rerun JSdotNet/Backlog run 41", "rerun JSdotNet/Backlog run 42"], client.Acts);
            Assert.Empty(pane.FindAll("[data-testid='pull-request-rerun-failed']"));

            // One more read, of the repository acted on and no other.
            Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);
            Assert.Equal(2, RowKeys(pane).Count);

            Assert.Contains(Toasts(context), toast => toast.Message == "Asked GitHub to re-run the failed checks of JSdotNet/Backlog#1.");
        });
    }

    [Fact]
    public void A_refused_re_run_is_said_and_the_repository_is_still_read_again()
    {
        var failing = Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            HeadChecks = [new GitHubCheck("build", GitHubCheckState.Failing, null, null, 41)]
        };
        var client = new StubClient().Lists("JSdotNet/Backlog", failing).RefusesActs("Something new GitHub started saying");
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-rerun-failed']")));

        pane.Find("[data-testid='pull-request-rerun-failed']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);
            Assert.Contains(Toasts(context), toast =>
                toast.Message == "Couldn't re-run the failed checks of JSdotNet/Backlog#1: Something new GitHub started saying");
        });
    }

    [Fact]
    public void Ready_for_review_takes_the_draft_out_of_draft()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, draft: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-ready']")));

        client.Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, draft: false));
        pane.Find("[data-testid='pull-request-ready']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["ready PR_1"], client.Acts);
            Assert.Empty(pane.FindAll("[data-testid='pull-request-ready']"));
            Assert.Equal("Merge when ready", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim());
        });
    }

    [Theory]
    [InlineData(true, false, "merge PR_1 Squash")]
    [InlineData(false, false, "auto-merge PR_1 Squash")]
    [InlineData(false, true, "cancel auto-merge PR_1")]
    public void Merge_does_the_act_its_label_names(bool mergeReady, bool autoMerge, string expected)
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: mergeReady, autoMerge: autoMerge));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-merge']")));

        pane.Find("[data-testid='pull-request-merge']").Click();

        pane.WaitForAssertion(() => Assert.Equal([expected], client.Acts));
    }

    /// <summary>A merged pull request is no longer open, so the re-read after the
    /// merge takes its row away — the act's own answer.</summary>
    [Fact]
    public void Merging_takes_the_pull_request_off_the_list()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        client.Lists("JSdotNet/Backlog");
        pane.Find("[data-testid='pull-request-merge']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(RowKeys(pane));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-detail']"));
            Assert.Contains(Toasts(context), toast => toast.Message == "Merged JSdotNet/Backlog#1.");
        });
    }

    /// <summary>A refusal reaches the reader as the adapter worded it — the act and
    /// the pull request named — and the row is read again, so a state that moved on
    /// since it was drawn is corrected.</summary>
    [Fact]
    public void A_refused_act_is_a_toast_naming_the_pull_request_and_the_row_is_read_again()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, behind: true))
            .RefusesActs("Something new GitHub started saying");
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-update-branch']")));

        pane.Find("[data-testid='pull-request-update-branch']").Click();

        pane.WaitForAssertion(() =>
        {
            var toast = Assert.Single(Toasts(context));
            Assert.Equal(ToastSeverity.Error, toast.Severity);
            Assert.Equal("Couldn't update the branch of JSdotNet/Backlog#1: Something new GitHub started saying", toast.Message);
            Assert.Equal(["JSdotNet/Backlog"], client.ListedAfterFirstRead);

            // Enabled again once the act and its read are over.
            Assert.False(pane.Find("[data-testid='pull-request-update-branch']").HasAttribute("disabled"));
        });
    }

    /// <summary>With no toast channel composed, the outcome is the pane's own line —
    /// an act whose result reaches nobody would be an act the reader has to go and
    /// check on GitHub.</summary>
    [Fact]
    public void Without_a_toast_channel_the_outcome_is_a_line_in_the_pane()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, draft: true));
        using var context = Context(client, toasts: false);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-ready']")));

        pane.Find("[data-testid='pull-request-ready']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("JSdotNet/Backlog#1 is ready for review.", pane.Find("[data-testid='pull-requests-outcome']").TextContent.Trim()));
    }

    [Fact]
    public void A_pull_request_a_task_recorded_opens_that_task()
    {
        var task = new DeliveryRunReference(DeliveryRunReferenceKind.Task, "Pull requests page", null, null, null, EntryId: Guid.NewGuid());
        var asked = new List<(string, int)>();
        DeliveryRunReference? opened = null;

        using var context = Context(new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1),
            Pull("JSdotNet/Backlog", 2, updated: Noon.AddHours(-5))));

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.PullRequestTask, (pull, mineOnly) =>
            {
                asked.Add((pull.RepositoryFullName, pull.Number));
                return pull.Number == 1 ? task : null;
            })
            .Add(p => p.OnOpenTask, (DeliveryRunReference reference) => opened = reference));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Pull requests page", Detail(pane).QuerySelector("[data-testid='pull-request-task']")!.TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='pull-request-no-task']"));
        });

        Assert.Contains(("JSdotNet/Backlog", 1), asked);

        pane.Find("[data-testid='pull-request-task']").Click();

        pane.WaitForAssertion(() => Assert.Same(task, opened));

        // The other one names no task, and says so in a sentence.
        Select(pane, "JSdotNet/Backlog#2");

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-request-task']"));
            Assert.Equal("No task names this pull request.", pane.Find("[data-testid='pull-request-no-task']").TextContent.Trim());
        });
    }

    /// <summary>The session whose transcript recorded the pull request's address wins
    /// over one that merely ran on the same branch: the address is the session saying
    /// so, the branch is two facts that happen to agree.</summary>
    [Fact]
    public void The_session_that_recorded_the_pull_request_is_its_session()
    {
        var recorded = Session("recorded-1", branch: "other-branch", lastActivity: Noon.AddHours(-3)) with
        {
            PullRequests = [new AgentPullRequest("JSdotNet/Backlog", 1, "https://GITHUB.com/JSdotNet/Backlog/pull/1", null)]
        };
        var onBranch = Session("on-branch-1", branch: "feature-1", repository: "JSdotNet/Backlog", lastActivity: Noon);
        string? opened = null;

        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)), sessions: [onBranch, recorded]);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.OnOpenSession, (string id) => opened = id));

        // The link carries the session's state chip after its label.
        pane.WaitForAssertion(() => Assert.StartsWith("Title of recorded-1", pane.Find("[data-testid='pull-request-session']").TextContent.Trim(), StringComparison.Ordinal));

        pane.Find("[data-testid='pull-request-session']").Click();

        pane.WaitForAssertion(() => Assert.Equal("recorded-1", opened));
    }

    /// <summary>With no recorded address, the newest session on the head branch in the
    /// same repository — the agent's recorded one or the one this product placed it in
    /// by its folder — and never one on that branch name in another repository.</summary>
    [Fact]
    public void Without_a_recorded_address_the_newest_session_on_the_head_branch_is_its_session()
    {
        var older = Session("older-1", branch: "feature-1", repository: "JSdotNet/Backlog", lastActivity: Noon.AddHours(-4));
        var newer = Session("newer-1", branch: "feature-1", resolved: "JSdotNet/Backlog", lastActivity: Noon.AddHours(-1));
        var elsewhere = Session("elsewhere-1", branch: "feature-1", repository: "JSdotNet/Almanac", lastActivity: Noon);
        string? opened = null;

        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)), sessions: [older, newer, elsewhere]);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.OnOpenSession, (string id) => opened = id));

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-session']")));

        pane.Find("[data-testid='pull-request-session']").Click();

        pane.WaitForAssertion(() => Assert.Equal("newer-1", opened));
    }

    [Fact]
    public void A_pull_request_no_session_ran_says_so_in_a_sentence()
    {
        using var context = Context(
            new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)),
            sessions: [Session("unrelated", branch: "main", repository: "JSdotNet/Backlog", lastActivity: Noon)]);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-request-session']"));
            Assert.Equal("No session matched this pull request.", pane.Find("[data-testid='pull-request-no-session']").TextContent.Trim());
        });
    }

    /// <summary>One verdict on the row, in its tone — the first thing in its way, here
    /// the conflict — and every other fact in words in the detail's readiness lines,
    /// never a colour alone. The link to GitHub wears draft as its colour, with the
    /// word for a screen reader, and no integration chip repeats it.</summary>
    [Fact]
    public void The_row_says_one_verdict_and_the_detail_says_the_rest_in_words()
    {
        var pull = Pull("JSdotNet/Backlog", 1, draft: true, behind: true, conflicts: true, autoMerge: true) with { Checks = GitHubCheckState.Failing };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1");
            var chip = row.QuerySelector("[data-testid='pull-request-verdict']")!;
            Assert.Equal("Conflicts", chip.TextContent.Trim());
            Assert.Contains("badge--tone-fault", chip.ClassList);
            Assert.Equal("needs-you", row.GetAttribute("data-lane"));
            Assert.Empty(row.QuerySelectorAll(".badge--integration"));

            Assert.Contains("Draft", pane.Find("[data-testid='pull-request-state']").TextContent, StringComparison.Ordinal);
            Assert.Contains("integration-link--state-draft", pane.Find("a[data-testid='pull-request-link']").ClassList);

            Assert.Equal(
                [("checks", "failing", "Failing"), ("review", "waiting", "Not requested (draft)"), ("up-to-date", "waiting", "Behind main"), ("mergeable", "failing", "Conflicts with main")],
                ReadinessLines(pane));

            // Open on GitHub for the conflict, and the auto-merge GitHub holds can
            // still be withdrawn.
            Assert.Equal(
                ["pull-request-merge", "pull-request-open-on-github"],
                pane.FindAll(".pull-request-banner__acts > *").Select(control => control.GetAttribute("data-testid")));
            Assert.Equal("Cancel auto-merge", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim());
        });
    }

    /// <summary>One status, one verdict (local ADR 0102): the row's chip wears the label
    /// and the tone Repositories' verdict gives the pull request's status —
    /// the same the session card and a task's row wear for it.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void The_row_wears_the_label_and_tone_of_the_modules_verdict(bool draft, bool behind, bool failing)
    {
        var pull = Pull("JSdotNet/Backlog", 1, draft: draft, behind: behind, mergeReady: !draft && !behind && !failing)
            with { Checks = failing ? GitHubCheckState.Failing : GitHubCheckState.Passing };
        var verdict = Backlog.Modules.Repositories.Contracts.PullRequestVerdict.Of(
            Backlog.Modules.Repositories.GitHub.GitHubPullRequestStatuses.Map(pull))!;
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var chip = Row(pane, "JSdotNet/Backlog#1").QuerySelector("[data-testid='pull-request-verdict']")!;
            Assert.Equal(verdict.Label, chip.TextContent.Trim());
            Assert.Contains($"badge--tone-{verdict.Tone.ToString().ToLowerInvariant()}", chip.ClassList);
        });
    }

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

    /// <summary>Before the first open list has landed the pane draws no board — no row,
    /// no banner — so no pinned pull request is said to have a list that could not be
    /// read while that list is still out; once it lands, the pin is placed against it.</summary>
    [Fact]
    public void Before_the_first_list_lands_no_pinned_row_or_banner_is_drawn()
    {
        var gate = new TaskCompletionSource();
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 9, mergeReady: true, baseRef: "plan/foo") with { DefaultBranch = "main" });
        client.OpenListGate = gate;
        var pins = Pins();
        using var context = Context(client, pins: pins);

        var pane = context.Render<PullRequestsPane>();
        pins.Pin("JSdotNet/Backlog", 9);

        try
        {
            pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='pull-requests-loading']")));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-row']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-banner']"));
        }
        finally
        {
            gate.SetResult();
        }

        pane.WaitForAssertion(() => Assert.Equal(
            "Ready to merge",
            Row(pane, "JSdotNet/Backlog#9").QuerySelector("[data-testid='pull-request-verdict']")!.TextContent.Trim()));
    }

    /// <summary>
    /// A listed pull request whose place cannot be told — its repository's list is capped
    /// and holds no head its base names — stays on the board in a group of its own, in the
    /// quiet tone, so the count above it and the rows below agree.
    /// </summary>
    [Fact]
    public void A_listed_pull_request_whose_place_is_unknown_stays_on_the_board()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            [.. Enumerable.Range(100, 49).Select(number => Pull("JSdotNet/Backlog", number)), Pull("JSdotNet/Backlog", 7, baseRef: "plan/foo") with { DefaultBranch = "main" }]);
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#7");
            Assert.Contains("badge--tone-quiet", row.QuerySelector("[data-testid='pull-request-verdict']")!.ClassList);
            Assert.Equal(50, pane.FindAll("[data-testid='pull-request-row']").Count);
            Assert.Contains(Groups(pane), group => group.Lane == "unplaced" && group.Rows == 1);
        });
    }

    /// <summary>A pinned pull request whose parent is out of the pane's scope says what it
    /// waits on but is drawn flat: there is no parent row on screen for its indent to hang
    /// under.</summary>
    [Fact]
    public void A_child_whose_parent_is_not_shown_waits_on_it_at_depth_zero()
    {
        var child = Pull("JSdotNet/Backlog", 7, mergeReady: true, baseRef: "feature-6");
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 6), child)
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3));
        client.Finds(child);
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 7)));

        var pane = context.Render<PullRequestsPane>(parameters => parameters.Add(p => p.RepositoryScope, ["almanac"]));

        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#7");
            Assert.NotNull(row.QuerySelector("[data-testid='pull-request-waits-on']"));
            Assert.Equal("0", row.GetAttribute("data-stack-depth"));
            Assert.DoesNotContain("--chain-depth", row.GetAttribute("style") ?? string.Empty, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='pull-request-row'][data-pull-request='JSdotNet/Backlog#6']"));
        });
    }

    // --- Lanes ----------------------------------------------------------------

    /// <summary>Each tile counts its lane over what Mine leaves, and says why in a
    /// line: the verdicts in the way, or what the lane means when they all agree.</summary>
    [Fact]
    public void Each_lane_tile_counts_what_the_filters_leave_and_says_why()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2, behind: true),
            Pull("JSdotNet/Backlog", 3),
            Pull("JSdotNet/Backlog", 4, draft: true),
            Pull("JSdotNet/Backlog", 5) with { Checks = GitHubCheckState.Pending },
            Pull("JSdotNet/Backlog", 6, mine: false));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                [("needs-you", "Needs you", "2", "conflicts · behind"), ("ready", "Ready to merge", "1", "Nothing in the way"), ("waiting", "Waiting", "1", "checks running"), ("drafts", "Drafts", "1", "Not ready for review")],
                Tiles(pane));
            Assert.All(pane.FindAll("[data-testid^='pull-requests-lane-']"), tile => Assert.Equal("false", tile.GetAttribute("aria-pressed")));
        });

        pane.Find("[data-testid='pull-requests-filter-everyone']").Click();

        pane.WaitForAssertion(() => Assert.Equal("2", Tiles(pane)[1].Total));
    }

    /// <summary>A tile names each kind of verdict once: two pull requests failing a
    /// different number of checks are one reason, not "1 failing · 2 failing".</summary>
    [Fact]
    public void A_lane_tile_names_each_kind_of_verdict_once()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1) with { Checks = GitHubCheckState.Failing, CheckCounts = new GitHubCheckCounts(8, 1, 0) },
            Pull("JSdotNet/Backlog", 2) with { Checks = GitHubCheckState.Failing, CheckCounts = new GitHubCheckCounts(7, 2, 0) },
            Pull("JSdotNet/Backlog", 3, conflicts: true),
            Pull("JSdotNet/Backlog", 4) with
            {
                Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 0, ChangesRequested: 0)
            });
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var tiles = Tiles(pane);
            Assert.Equal(("needs-you", "Needs you", "3", "failing checks · conflicts"), tiles[0]);
            Assert.Equal(("waiting", "Waiting", "1", "review required"), tiles[2]);
        });
    }

    /// <summary>An empty lane says so rather than showing a lone zero, and a draft
    /// stacked on another says that it is.</summary>
    [Fact]
    public void An_empty_lane_says_nothing_is_there_and_drafts_name_a_stacked_branch()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", draft: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var tiles = Tiles(pane);
            Assert.Equal(("needs-you", "Needs you", "0", "Nothing here"), tiles[0]);
            Assert.Equal(("drafts", "Drafts", "1", "Includes a stacked branch"), tiles[3]);
        });
    }

    /// <summary>A press narrows the list to the lane, a second press lets it go, and
    /// only one lane is pressed at a time.</summary>
    [Fact]
    public void Pressing_a_tile_twice()
    {
        // Given: Needs you is pressed, and #4 waits on its checks.
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2),
            Pull("JSdotNet/Backlog", 3, draft: true),
            Pull("JSdotNet/Backlog", 4) with { Checks = GitHubCheckState.Pending });
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(4, RowKeys(pane).Count));

        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-lane-needs-you']").GetAttribute("aria-pressed"));
        });

        // When: the reader presses Waiting twice.
        pane.Find("[data-testid='pull-requests-lane-waiting']").Click();
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#4"], RowKeys(pane));
            Assert.Equal("false", pane.Find("[data-testid='pull-requests-lane-needs-you']").GetAttribute("aria-pressed"));
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-lane-waiting']").GetAttribute("aria-pressed"));
        });
        pane.Find("[data-testid='pull-requests-lane-waiting']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["JSdotNet/Backlog#1", "JSdotNet/Backlog#2", "JSdotNet/Backlog#3", "JSdotNet/Backlog#4"],
                RowKeys(pane).Order(StringComparer.Ordinal));
            Assert.All(pane.FindAll("[data-testid^='pull-requests-lane-']"), tile => Assert.Equal("false", tile.GetAttribute("aria-pressed")));
        });
    }

    [Fact]
    public void Mine_and_a_lane_combine()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2, conflicts: true, mine: false),
            Pull("JSdotNet/Backlog", 3, mine: false));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal("1", Tiles(pane)[0].Total));

        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));

        pane.Find("[data-testid='pull-requests-filter-everyone']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane));
            Assert.Equal("2", Tiles(pane)[0].Total);
        });
    }

    /// <summary>A pin keeps a pull request in front of the reader through a lane too,
    /// in the Pinned group at the top — and still counts in its own lane.</summary>
    [Fact]
    public void A_pinned_row_survives_a_lane_filter_in_the_pinned_group()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2),
            Pull("JSdotNet/Backlog", 3, draft: true));
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 3)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#3", "JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane));
            Assert.Equal(
                [("pinned", "Pinned", 1), ("needs-you", "Needs you", 1), ("ready", "Ready to merge", 1)],
                Groups(pane));
            Assert.Equal("1", Tiles(pane)[3].Total);
        });

        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#3", "JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal("true", Row(pane, "JSdotNet/Backlog#3").GetAttribute("data-pinned"));
        });
    }

    /// <summary>A lane that leaves nothing says which lane, and how to let it go.</summary>
    [Fact]
    public void A_lane_that_leaves_nothing_says_how_to_let_it_go()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        pane.Find("[data-testid='pull-requests-lane-drafts']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(RowKeys(pane));
            var empty = pane.Find("[data-testid='pull-requests-empty']");
            Assert.Contains("Nothing in Drafts.", empty.TextContent, StringComparison.Ordinal);
            Assert.Contains("Press the tile again to see every lane.", empty.TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>A merged pull request is in no lane, so the merged view has no tiles.</summary>
    [Fact]
    public void Opening_Recently_merged()
    {
        // Given
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, conflicts: true), Pull("JSdotNet/Backlog", 2))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        pane.Find("[data-testid='pull-requests-view-merged']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
            Assert.Empty(pane.FindAll("[data-testid='pull-requests-lanes']"));
            Assert.Equal([("merged", "Last 14 days", 1)], Groups(pane));
        });
    }

    /// <summary>Switching to Recently merged lets go of the pressed lane, so the open
    /// view comes back whole.</summary>
    [Fact]
    public void Going_back_to_the_open_view_lets_go_of_the_lane()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, conflicts: true), Pull("JSdotNet/Backlog", 2))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));
        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));
        pane.Find("[data-testid='pull-requests-view-merged']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane)));

        pane.Find("[data-testid='pull-requests-view-open']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, RowKeys(pane).Count);
            Assert.All(pane.FindAll("[data-testid^='pull-requests-lane-']"), tile => Assert.Equal("false", tile.GetAttribute("aria-pressed")));
        });
    }

    /// <summary>The list is grouped by lane in lane order, each heading saying how many
    /// it holds; a lane with nothing in it has no group.</summary>
    [Fact]
    public void The_list_is_grouped_by_lane_in_lane_order()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, draft: true),
            Pull("JSdotNet/Backlog", 2),
            Pull("JSdotNet/Backlog", 3, behind: true),
            Pull("JSdotNet/Backlog", 4, conflicts: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#3", "JSdotNet/Backlog#4", "JSdotNet/Backlog#2", "JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal(
                [("needs-you", "Needs you", 2), ("ready", "Ready to merge", 1), ("drafts", "Drafts", 1)],
                Groups(pane));
        });
    }

    // --- Selection ------------------------------------------------------------

    /// <summary>The detail is about the first row until the reader picks another; the
    /// row says which one it is about on aria-pressed.</summary>
    [Fact]
    public void The_first_row_is_selected_until_another_is_pressed()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1),
            Pull("JSdotNet/Backlog", 2));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["true", "false"], pane.FindAll("[data-testid='pull-request-row']").Select(row => row.GetAttribute("aria-pressed")));
            Assert.Equal("JSdotNet/Backlog#1", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Equal("Pull request 1", Detail(pane).QuerySelector(".pull-request-detail__title")!.TextContent.Trim());
        });

        Select(pane, "JSdotNet/Backlog#2");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["false", "true"], pane.FindAll("[data-testid='pull-request-row']").Select(row => row.GetAttribute("aria-pressed")));
            Assert.Equal("JSdotNet/Backlog#2", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Equal("Pull request 2", Detail(pane).QuerySelector(".pull-request-detail__title")!.TextContent.Trim());
        });
    }

    /// <summary>A pick a filter hides gives way to the first row shown, and comes back
    /// when the filter is let go.</summary>
    [Fact]
    public void A_lane_hides_the_pick()
    {
        // Given
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2),
            Pull("JSdotNet/Backlog", 3, draft: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(3, RowKeys(pane).Count));

        Select(pane, "JSdotNet/Backlog#2");
        pane.WaitForAssertion(() => Assert.Equal("JSdotNet/Backlog#2", Detail(pane).GetAttribute("data-pull-request")));

        // When
        pane.Find("[data-testid='pull-requests-lane-drafts']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("JSdotNet/Backlog#3", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Equal("true", Row(pane, "JSdotNet/Backlog#3").GetAttribute("aria-pressed"));
        });

        pane.Find("[data-testid='pull-requests-lane-drafts']").Click();

        pane.WaitForAssertion(() => Assert.Equal("JSdotNet/Backlog#2", Detail(pane).GetAttribute("data-pull-request")));
    }

    // --- The detail -----------------------------------------------------------

    /// <summary>Failures first, then what is still running, then what passed — six of
    /// them, and the rest counted, worded "passed" when every one left out did.</summary>
    [Fact]
    public void The_checks_list_failures_first_and_counts_what_it_leaves_out()
    {
        var pull = Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            CheckCounts = new GitHubCheckCounts(Passed: 7, Failed: 1, Pending: 1),
            HeadChecks =
            [
                new GitHubCheck("restore", GitHubCheckState.Passing, TimeSpan.FromSeconds(45), null, 41),
                new GitHubCheck("build", GitHubCheckState.Passing, new TimeSpan(0, 2, 10), null, 41),
                new GitHubCheck("e2e", GitHubCheckState.Pending, null, null, 41),
                new GitHubCheck("lint", GitHubCheckState.Passing, null, null, 41),
                new GitHubCheck("unit", GitHubCheckState.Failing, TimeSpan.FromMinutes(3), "https://github.com/JSdotNet/Backlog/actions/runs/41", 41),
                new GitHubCheck("docs", GitHubCheckState.Passing, null, null, 41),
                new GitHubCheck("pack", GitHubCheckState.Passing, null, null, 41),
                new GitHubCheck("sign", GitHubCheckState.Passing, null, null, 41),
                new GitHubCheck("publish", GitHubCheckState.Passing, null, null, 41)
            ]
        };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var checks = pane.Find("[data-testid='pull-request-detail-checks']");
            var shown = checks.QuerySelectorAll("li[data-check-state]");

            Assert.Equal(
                [("unit", "Failed"), ("e2e", "Running"), ("restore", "45s"), ("build", "2m 10s"), ("lint", "Passed"), ("docs", "Passed")],
                shown.Select(check => (
                    check.QuerySelector(".pull-request-detail-checks__name")!.TextContent.Trim(),
                    check.QuerySelector(".pull-request-detail-checks__word")!.TextContent.Trim())));

            // A check that names its page links to it.
            Assert.Equal("https://github.com/JSdotNet/Backlog/actions/runs/41", shown[0].QuerySelector("a")!.GetAttribute("href"));
            Assert.Null(shown[1].QuerySelector("a"));

            Assert.Equal("and 3 more passed", checks.QuerySelector(".pull-request-detail-checks__more")!.TextContent.Trim());
            Assert.Contains("7/9 passed", Detail(pane).TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The ones left out are only called passed when they all did.</summary>
    [Fact]
    public void Checks_left_out_that_did_not_all_pass_are_only_counted()
    {
        var failing = Enumerable.Range(1, 7).Select(n => new GitHubCheck($"check-{n}", GitHubCheckState.Failing, null, null, null));
        var pull = Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            CheckCounts = new GitHubCheckCounts(Passed: 1, Failed: 7, Pending: 0),
            HeadChecks = [.. failing, new GitHubCheck("passed", GitHubCheckState.Passing, null, null, null)]
        };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var checks = pane.Find("[data-testid='pull-request-detail-checks']");
            Assert.Equal(6, checks.QuerySelectorAll("li[data-check-state]").Length);
            Assert.Equal("and 2 more", checks.QuerySelector(".pull-request-detail-checks__more")!.TextContent.Trim());
        });
    }

    [Fact]
    public void No_check_has_run_yet()
    {
        // Given
        var pull = Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.None,
            Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 1, ChangesRequested: 0)
        };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1");
            Assert.NotNull(row.QuerySelector("[data-testid='pull-request-status-approvals']"));
            Assert.Null(row.QuerySelector("[data-testid='pull-request-status-checks']"));
            Assert.Equal("No checks have reported yet.", pane.Find("[data-testid='pull-request-detail-checks']").TextContent.Trim());
        });
    }

    /// <summary>The four things GitHub gates a merge on, each ok, waiting or failing,
    /// in words.</summary>
    [Theory]
    [InlineData("no-checks", "checks", "waiting", "None reported yet")]
    [InlineData("checks-passed", "checks", "ok", "9/9 passed")]
    [InlineData("checks-running-2", "checks", "waiting", "2 running")]
    [InlineData("checks-failing", "checks", "failing", "1 failing")]
    [InlineData("roll-up-passing", "checks", "ok", "Passing")]
    [InlineData("changes-requested", "review", "failing", "Changes requested")]
    [InlineData("two-approvals", "review", "ok", "2 approvals")]
    [InlineData("draft", "review", "waiting", "Not requested (draft)")]
    [InlineData("review-required", "review", "waiting", "Approval required")]
    [InlineData("ready", "review", "ok", "No review required")]
    [InlineData("behind-by", "up-to-date", "waiting", "3 commits behind main")]
    [InlineData("behind", "up-to-date", "waiting", "Behind main")]
    [InlineData("level", "up-to-date", "ok", "With main")]
    [InlineData("fork", "up-to-date", "ok", "Not compared")]
    [InlineData("ready", "up-to-date", "ok", "With main")]
    [InlineData("conflicts", "mergeable", "failing", "Conflicts with main")]
    [InlineData("ready", "mergeable", "ok", "No conflicts")]
    public void Merge_readiness_says_each_line_in_words(string state, string line, string expectedState, string words)
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", PullIn(state)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var (_, actualState, actualWords) = Assert.Single(ReadinessLines(pane), entry => entry.Line == line);
            Assert.Equal(expectedState, actualState);
            Assert.Equal(words, actualWords);
        });
    }

    /// <summary>A stack in the detail, bottom first, the one picked marked.</summary>
    [Fact]
    public void The_detail_draws_the_stack_bottom_first_with_the_selected_one_marked()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 12, baseRef: "feature-11"),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10"),
            Pull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(3, RowKeys(pane).Count));

        Select(pane, "JSdotNet/Backlog#11");

        pane.WaitForAssertion(() =>
        {
            var stack = pane.Find("[data-testid='pull-request-stack']");
            Assert.Contains("Stack · merges bottom first", stack.TextContent, StringComparison.Ordinal);

            var members = stack.QuerySelectorAll("li");
            Assert.Equal(["JSdotNet/Backlog#10", "JSdotNet/Backlog#11", "JSdotNet/Backlog#12"], members.Select(member => member.GetAttribute("data-pull-request")));
            Assert.Equal([null, "true", null], members.Select(member => member.GetAttribute("aria-current")));
        });
    }

    [Fact]
    public void A_pull_request_in_no_stack_draws_none()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-detail']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-stack']"));
        });
    }

    // --- Recently merged ------------------------------------------------------

    /// <summary>The second view is read on the first switch to it and not before —
    /// most opens are for the open list, and a query per repository for a view nobody
    /// looked at is spent for nothing — and then kept, so switching back and forth is
    /// a render rather than a round trip.</summary>
    [Fact]
    public void Recently_merged_is_read_on_the_first_switch_and_lists_the_newest_merge_first()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10, merged: Noon.AddDays(-3)))
            .Merged("JSdotNet/Almanac", MergedPull("JSdotNet/Almanac", 20, merged: Noon.AddHours(-2)));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));

        Assert.Equal("true", pane.Find("[data-testid='pull-requests-view-open']").GetAttribute("aria-pressed"));
        Assert.Empty(client.MergedListed);

        pane.Find("[data-testid='pull-requests-view-merged']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#20", "JSdotNet/Backlog#10"], RowKeys(pane));
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-view-merged']").GetAttribute("aria-pressed"));

            var row = pane.FindAll("[data-testid='pull-request-row']")[0];
            Assert.Equal("almanac", row.QuerySelector("[data-testid='pull-request-repository']")!.TextContent.Trim());
            Assert.Equal("Merged", row.QuerySelector("[data-testid='pull-request-verdict']")!.TextContent.Trim());
            Assert.Empty(row.QuerySelectorAll(".badge--integration"));

            // Coarse on the row, with who merged it beside; exact in the title.
            var mergedAt = row.QuerySelector("[data-testid='pull-request-merged-at']")!;
            Assert.Equal("2h ago", mergedAt.TextContent.Trim());
            Assert.Contains(
                Noon.AddHours(-2).ToLocalTime().ToString("ddd d MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture),
                mergedAt.GetAttribute("title"),
                StringComparison.Ordinal);
            Assert.Equal("merger-20", row.QuerySelector("[data-testid='pull-request-merged-by']")!.TextContent.Trim());
            Assert.Contains("2h ago · by merger-20", NormalizedText(mergedAt.ParentElement!), StringComparison.Ordinal);

            // The detail: the link wears Merged as its colour, and the banner says it.
            var detail = Detail(pane);
            Assert.Equal("https://github.com/JSdotNet/Almanac/pull/20", detail.QuerySelector("a[data-testid='pull-request-link']")!.GetAttribute("href"));
            Assert.Contains("integration-link--state-merged", detail.QuerySelector("a[data-testid='pull-request-link']")!.ClassList);
            Assert.Contains("Merged", detail.QuerySelector("[data-testid='pull-request-state']")!.TextContent, StringComparison.Ordinal);
            Assert.Contains("feature-20 → main", detail.TextContent, StringComparison.Ordinal);
            Assert.Equal("Merged", pane.Find("[data-testid='pull-request-banner']").GetAttribute("data-verdict"));
        });

        // One group, the window it was read for.
        Assert.Equal([("merged", "Last 14 days", 2)], Groups(pane));

        Assert.Equal(3, client.MergedListed.Count);

        pane.Find("[data-testid='pull-requests-view-open']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));

        pane.Find("[data-testid='pull-requests-view-merged']").Click();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        Assert.Equal(3, client.MergedListed.Count);
    }

    /// <summary>The wording follows the view: nothing on the merged view may call its
    /// rows open.</summary>
    [Fact]
    public void The_heading_count_and_empty_state_name_the_view()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal("Open on GitHub", pane.Find("#pull-requests-title").TextContent.Trim()));

        pane.Find("[data-testid='pull-requests-view-merged']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Recently merged on GitHub", pane.Find("#pull-requests-title").TextContent.Trim());
            Assert.Equal("0 merged pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
            Assert.Contains("merged in the last 14 days", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
            Assert.Contains("No pull requests merged in the last 14 days.", pane.Find("[data-testid='pull-requests-empty']").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("open pull request", pane.Find("[data-testid='pull-requests-panel']").TextContent, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Mine_narrows_the_merged_view_to_the_readers_own()
    {
        var client = new StubClient().Merged(
            "JSdotNet/Backlog",
            MergedPull("JSdotNet/Backlog", 10, mine: true),
            MergedPull("JSdotNet/Backlog", 11, mine: false));
        using var context = Context(client);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
            Assert.Equal("1 of 2 merged pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
        });

        pane.Find("[data-testid='pull-requests-filter-everyone']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10", "JSdotNet/Backlog#11"], RowKeys(pane)));
    }

    [Fact]
    public void The_header_scope_narrows_the_merged_view()
    {
        var client = new StubClient()
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10))
            .Merged("JSdotNet/Almanac", MergedPull("JSdotNet/Almanac", 20));
        using var context = Context(client);

        var pane = OnMergedView(context, parameters => parameters.Add(p => p.RepositoryScope, ["almanac"]));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Almanac#20"], RowKeys(pane));
            Assert.Contains("Narrowed to almanac.", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The merged view's failures are its own read's, in the same alert —
    /// a repository the open read could answer for may still refuse this one.</summary>
    [Fact]
    public void A_repository_whose_merged_pull_requests_could_not_be_read_is_named_in_the_same_alert()
    {
        var client = new StubClient()
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10))
            .RefusesMerged("octo/broken", "Could not resolve to a Repository with the name 'octo/broken'.");
        using var context = Context(client);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
            var failure = pane.Find("[data-testid='pull-requests-unreadable']");
            Assert.Equal("alert", failure.GetAttribute("role"));
            Assert.Contains("Couldn't read octo/broken: Could not resolve", failure.TextContent, StringComparison.Ordinal);
        });

        pane.Find("[data-testid='pull-requests-view-open']").Click();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='pull-requests-unreadable']")));
    }

    /// <summary>Refresh reads the view in front of the reader, and only that one.</summary>
    [Fact]
    public void Refresh_on_the_merged_view_reads_the_merged_pull_requests_again()
    {
        var client = new StubClient().Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = OnMergedView(context);
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane)));

        var openReads = client.ListCalls;
        client.Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10), MergedPull("JSdotNet/Backlog", 11, merged: Noon.AddMinutes(-1)));

        pane.Find("[data-testid='pull-requests-refresh']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#11", "JSdotNet/Backlog#10"], RowKeys(pane));
            Assert.Equal(6, client.MergedListed.Count);
            Assert.Equal(openReads, client.ListCalls);
        });
    }

    /// <summary>A pull request merged from the open view belongs in Recently merged,
    /// so a merged view read before the act is read again on the next switch.</summary>
    [Fact]
    public void A_merge_from_the_open_view_is_found_in_recently_merged()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: true));
        using var context = Context(client);

        var pane = OnMergedView(context);
        pane.WaitForAssertion(() => Assert.Empty(RowKeys(pane)));
        pane.Find("[data-testid='pull-requests-view-open']").Click();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        client.Lists("JSdotNet/Backlog");
        client.Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 1, merged: Noon));
        pane.Find("[data-testid='pull-request-merge']").Click();
        pane.WaitForAssertion(() => Assert.Empty(RowKeys(pane)));

        pane.Find("[data-testid='pull-requests-view-merged']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));
    }

    /// <summary>Each open starts on Open, as each starts on Mine: a pane that reopened
    /// on last time's view would read as showing the wrong list.</summary>
    [Fact]
    public async Task Reopening_the_pane_starts_on_open_again()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var first = OnMergedView(context);
        first.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(first)));
        await context.DisposeComponentsAsync();

        var reopened = context.Render<PullRequestsPane>();

        reopened.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(reopened));
            Assert.Equal("true", reopened.Find("[data-testid='pull-requests-view-open']").GetAttribute("aria-pressed"));
            Assert.Equal("Open on GitHub", reopened.Find("#pull-requests-title").TextContent.Trim());
        });
    }

    /// <summary>A merged pull request has no act left: no update, no ready, no merge.
    /// The task and the session it came from are still found, the way the open view
    /// finds them.</summary>
    [Fact]
    public void A_merged_row_offers_no_act_and_still_leads_to_its_task_and_session()
    {
        var task = new DeliveryRunReference(DeliveryRunReferenceKind.Task, "Pull requests page", null, null, null, EntryId: Guid.NewGuid());
        var onBranch = Session("on-branch-10", branch: "feature-10", repository: "JSdotNet/Backlog", lastActivity: Noon);
        using var context = Context(
            new StubClient().Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10)),
            sessions: [onBranch]);

        var pane = OnMergedView(context, parameters => parameters
            .Add(p => p.PullRequestTask, (pull, mineOnly) => pull.Number == 10 ? task : null));

        pane.WaitForAssertion(() =>
        {
            Assert.Single(pane.FindAll("[data-testid='pull-request-row']"));
            var detail = Detail(pane);
            Assert.Empty(detail.QuerySelectorAll(".pull-request-banner__acts"));
            Assert.Empty(detail.QuerySelectorAll("[data-testid='pull-request-readiness']"));
            Assert.Equal("Pull requests page", detail.QuerySelector("[data-testid='pull-request-task']")!.TextContent.Trim());
            Assert.StartsWith("Title of on-branch-10", detail.QuerySelector("[data-testid='pull-request-session']")!.TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    /// <summary>The first read of the merged view shows the placeholder rows, wearing
    /// the class the stylesheet lays them out with.</summary>
    [Fact]
    public void The_merged_views_first_read_shows_the_placeholder_rows()
    {
        var gate = new TaskCompletionSource();
        var client = new StubClient { MergedGate = gate }.Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            var loading = pane.Find("[data-testid='pull-requests-loading']");
            Assert.Equal("pull-requests-panel__loading", loading.GetAttribute("class"));
        });

        gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-requests-loading']"));
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
        });
    }

    /// <summary>A merged read sent while a merge act is still out answers with the
    /// world before the merge. When the act lands it supersedes that read, so the stale
    /// answer arriving afterwards is dropped and the view shows the merge.</summary>
    [Fact]
    public void A_merged_read_overtaken_by_a_merge_act_does_not_bring_back_the_old_list()
    {
        var actGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, mergeReady: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        client.ActGate = actGate;
        client.MergedGate = readGate;
        pane.Find("[data-testid='pull-request-merge']").Click();

        // The merged view is opened while the merge is still out: its read is sent
        // now, and answers with nothing merged yet.
        pane.Find("[data-testid='pull-requests-view-merged']").Click();

        // Polled: the read is started on the pool and held at the gate, so no render
        // follows its being sent for a render-driven wait to re-check on.
        Assert.True(SpinWait.SpinUntil(() => { lock (client.MergedListed) return client.MergedListed.Count > 0; }, TimeSpan.FromSeconds(5)));

        client.Lists("JSdotNet/Backlog");
        client.Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 1, merged: Noon));
        actGate.SetResult();

        // Polled rather than awaited on a render: the act's handler is now waiting on
        // the fresh merged read, which is held at the gate, so nothing renders yet.
        Assert.True(SpinWait.SpinUntil(() => { lock (client.MergedListed) return client.MergedListed.Count > 3; }, TimeSpan.FromSeconds(5)));

        readGate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-requests-loading']"));
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane));
        });
    }

    /// <summary>The act pressed is the busy one — it keeps its label and its place in
    /// the tab order, and a second press does not send it twice — while the row's
    /// other act waits on it, disabled (.devbook/design/interaction-guidelines.md,
    /// Busy Actions).</summary>
    [Fact]
    public void The_pressed_act_is_busy_until_it_lands_and_the_rows_other_act_waits()
    {
        var actGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, behind: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-update-branch']")));

        client.ActGate = actGate;
        pane.Find("[data-testid='pull-request-update-branch']").Click();

        pane.WaitForAssertion(() =>
        {
            var pressed = pane.Find("[data-testid='pull-request-update-branch']");
            Assert.Equal("true", pressed.GetAttribute("aria-busy"));
            Assert.Equal("true", pressed.GetAttribute("aria-disabled"));
            Assert.False(pressed.HasAttribute("disabled"));
            Assert.Contains("Update branch", pressed.TextContent, StringComparison.Ordinal);

            // Blocked, but still in the tab order.
            var other = pane.Find("[data-testid='pull-request-merge']");
            Assert.Equal("true", other.GetAttribute("aria-disabled"));
            Assert.False(other.HasAttribute("disabled"));
            Assert.Null(other.GetAttribute("aria-busy"));
        });

        // Neither a second press of the act nor a press of its blocked sibling acts.
        pane.Find("[data-testid='pull-request-update-branch']").Click();
        pane.Find("[data-testid='pull-request-merge']").Click();
        actGate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(client.Acts);
            var released = pane.Find("[data-testid='pull-request-update-branch']");
            Assert.Null(released.GetAttribute("aria-busy"));
            Assert.Null(released.GetAttribute("aria-disabled"));
            Assert.Null(pane.Find("[data-testid='pull-request-merge']").GetAttribute("aria-disabled"));
        });
    }

    /// <summary>Refresh stays focusable through the read it started and the list
    /// keeps its rows, marked busy, rather than blanking (Scoped Loading).</summary>
    [Fact]
    public void Refresh_is_busy_while_its_read_is_out_and_the_rows_stay()
    {
        var readGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new StubClient().Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = OnMergedView(context);
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane)));

        client.MergedGate = readGate;
        pane.Find("[data-testid='pull-requests-refresh']").Click();

        pane.WaitForAssertion(() =>
        {
            var refresh = pane.Find("[data-testid='pull-requests-refresh']");
            Assert.Equal("true", refresh.GetAttribute("aria-busy"));
            Assert.False(refresh.HasAttribute("disabled"));
            Assert.Equal("true", pane.Find("#pull-requests-content").GetAttribute("aria-busy"));
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
        });

        readGate.SetResult();

        pane.WaitForAssertion(() =>
            Assert.Null(pane.Find("[data-testid='pull-requests-refresh']").GetAttribute("aria-busy")));
    }

    /// <summary>Back to Open and to Recently merged again while the first merged read
    /// is still out waits on that read rather than sending a second.</summary>
    [Fact]
    public void Switching_back_during_the_first_merged_read_reuses_it()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new StubClient { MergedGate = gate }.Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        using var context = Context(client);

        var pane = OnMergedView(context);
        // The merged read starts on a background thread and waits at the gate, so no
        // render follows for WaitForAssertion to re-check on: poll the count instead.
        Assert.True(SpinWait.SpinUntil(() => client.MergedListed.Count == 3, TimeSpan.FromSeconds(5)));

        pane.Find("[data-testid='pull-requests-view-open']").Click();
        pane.Find("[data-testid='pull-requests-view-merged']").Click();
        gate.SetResult();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane)));
        Assert.Equal(3, client.MergedListed.Count);
    }

    /// <summary>A repository whose fortnight the adapter could not read to the end is
    /// named, so the view does not pass its most recent merges off as all of them.</summary>
    [Fact]
    public void A_repository_whose_window_was_not_read_to_the_end_is_named()
    {
        var client = new StubClient()
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10))
            .Truncates("JSdotNet/Backlog");
        using var context = Context(client);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            var note = pane.Find("[data-testid='pull-requests-merged-truncated']");
            Assert.Equal("status", note.GetAttribute("role"));
            Assert.Contains("JSdotNet/Backlog", note.TextContent, StringComparison.Ordinal);
            Assert.Contains("500", note.TextContent, StringComparison.Ordinal);
        });

        pane.Find("[data-testid='pull-requests-view-open']").Click();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='pull-requests-merged-truncated']")));
    }

    [Fact]
    public void Nothing_merged_of_the_readers_own_says_how_many_others_opened()
    {
        var client = new StubClient().Merged(
            "JSdotNet/Backlog",
            MergedPull("JSdotNet/Backlog", 10, mine: false),
            MergedPull("JSdotNet/Backlog", 11, mine: false));
        using var context = Context(client);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("None of the recently merged pull requests is yours.", pane.Markup, StringComparison.Ordinal);
            Assert.Contains("Choose Everyone's to see the 2 that others opened.", pane.Markup, StringComparison.Ordinal);
        });
    }

    // --- Stacks ---------------------------------------------------------------

    /// <summary>A stack reads as one tree, bottom first and each pull request one
    /// level under the one it waits on, whatever order GitHub updated them in — and
    /// it sits in its lane where its latest update puts it.</summary>
    [Fact]
    public void A_stack_is_one_indented_tree_where_its_latest_update_sits()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 3, updated: Noon.AddMinutes(-1)),
            Pull("JSdotNet/Backlog", 1, updated: Noon.AddHours(-1)),
            Pull("JSdotNet/Backlog", 12, baseRef: "feature-11", updated: Noon.AddMinutes(-5)),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", updated: Noon.AddMinutes(-30)),
            Pull("JSdotNet/Backlog", 10, updated: Noon.AddHours(-3)),
            Pull("JSdotNet/Backlog", 2, updated: Noon.AddHours(-2)));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["JSdotNet/Backlog#3", "JSdotNet/Backlog#10", "JSdotNet/Backlog#11", "JSdotNet/Backlog#12", "JSdotNet/Backlog#1", "JSdotNet/Backlog#2"],
                RowKeys(pane));

            var rows = pane.FindAll("[data-testid='pull-request-row']");
            Assert.Equal([null, "0", "1", "2", null, null], rows.Select(row => row.GetAttribute("data-stack-depth")));

            // Indented one step per level above the bottom; the bottom is not.
            Assert.Equal(
                [false, false, true, true, false, false],
                rows.Select(row => row.ClassList.Contains("pull-requests-row--stacked")));
            Assert.Equal("--chain-depth: 2", rows[3].GetAttribute("style"));
        });
    }

    /// <summary>Only the bottom of a stack is offered a merge: merging one above it
    /// would land it on its parent's branch, not where the stack is going.</summary>
    [Fact]
    public void A_pull_request_above_the_bottom_waits_on_its_parent_and_offers_no_merge()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10, mergeReady: true),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", mergeReady: true),
            Pull("JSdotNet/Backlog", 12, baseRef: "feature-11", autoMerge: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Null(WaitsOn(Row(pane, "JSdotNet/Backlog#10")));
            Assert.Equal("↳ Waits on #10, merge that first", WaitsOn(Row(pane, "JSdotNet/Backlog#11")));
            Assert.Equal("↳ Waits on #11, merge that first", WaitsOn(Row(pane, "JSdotNet/Backlog#12")));
        });

        Select(pane, "JSdotNet/Backlog#10");
        pane.WaitForAssertion(() => Assert.Equal("Merge now", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim()));

        Select(pane, "JSdotNet/Backlog#11");
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("JSdotNet/Backlog#11", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-merge']"));
        });

        // A request GitHub already holds is still the reader's to withdraw.
        Select(pane, "JSdotNet/Backlog#12");
        pane.WaitForAssertion(() => Assert.Equal("Cancel auto-merge", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim()));
    }

    /// <summary>The stack is read from every author's pull requests, so Mine hiding
    /// somebody else's bottom does not make the reader's own look mergeable.</summary>
    [Fact]
    public void Mine_keeps_the_stack_when_its_bottom_is_somebody_elses()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10, mine: false),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", mergeReady: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#11"], RowKeys(pane));
            var row = Row(pane, "JSdotNet/Backlog#11");
            Assert.Equal("1", row.GetAttribute("data-stack-depth"));
            Assert.Equal("↳ Waits on #10, merge that first", WaitsOn(row));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-merge']"));
        });
    }

    /// <summary>A pin moves a stacked pull request into the Pinned group, but it keeps
    /// its indent and its "waits on" line there, so the pin never hides what has to
    /// merge first.</summary>
    [Fact]
    public void A_pinned_stack()
    {
        // Given
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10"));
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 10), ("JSdotNet/Backlog", 11)));

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(("pinned", "Pinned", 2), Groups(pane)[0]);
            var row = Row(pane, "JSdotNet/Backlog#11");
            Assert.Equal("true", row.GetAttribute("data-pinned"));
            Assert.Equal("1", row.GetAttribute("data-stack-depth"));
            Assert.Contains("pull-requests-row--stacked", row.ClassList);
            Assert.Equal("--chain-depth: 1", row.GetAttribute("style"));
            Assert.Equal("↳ Waits on #10, merge that first", WaitsOn(row));
        });
    }

    /// <summary>A branch name means something only in its own repository.</summary>
    [Fact]
    public void A_base_that_is_another_repositorys_head_is_no_stack()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 10))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 11, baseRef: "feature-10"));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, RowKeys(pane).Count);
            Assert.Empty(pane.FindAll("[data-stack-depth]"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-waits-on']"));
            Assert.Empty(pane.FindAll("[data-testid='pull-request-stack']"));
        });
    }

    /// <summary>Two pull requests targeting each other's branches have no bottom to
    /// merge first, so neither is drawn as waiting on the other, and each can merge.</summary>
    [Fact]
    public void Pull_requests_targeting_each_others_branches_are_no_stack()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 10, baseRef: "feature-11", mergeReady: true),
            Pull("JSdotNet/Backlog", 11, baseRef: "feature-10", mergeReady: true));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, RowKeys(pane).Count);
            Assert.Empty(pane.FindAll("[data-testid='pull-request-waits-on']"));
            Assert.Equal("Merge now", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim());
        });

        Select(pane, "JSdotNet/Backlog#11");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("JSdotNet/Backlog#11", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Equal("Merge now", pane.Find("[data-testid='pull-request-merge']").TextContent.Trim());
        });
    }

    // --- Checks, labels and pins ----------------------------------------------

    /// <summary>The rules of each row's base branch are read beside the list, so the
    /// approvals mark carries a verdict: short of the required total, met at it, and the
    /// count alone where no rule asks for one.</summary>
    [Fact]
    public void The_row_reads_its_base_branchs_required_approvals_into_a_verdict()
    {
        var client = new StubClient()
            .Requires("main", 2)
            .Requires("release", null)
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1) with { Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 1, ChangesRequested: 0) },
                Pull("JSdotNet/Backlog", 2) with { Reviews = new GitHubReviewSummary(GitHubReviewState.Approved, Approvals: 2, ChangesRequested: 0) },
                Pull("JSdotNet/Backlog", 3) with
                {
                    BaseRefName = "release",
                    Reviews = new GitHubReviewSummary(GitHubReviewState.None, Approvals: 1, ChangesRequested: 0)
                });
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var shortOf = Row(pane, "JSdotNet/Backlog#1").QuerySelector("[data-testid='pull-request-status-approvals']")!;
            Assert.Equal("short", shortOf.GetAttribute("data-variant"));
            Assert.Equal("1/2", shortOf.QuerySelector(".pull-request-status__count")!.TextContent);
            Assert.Equal("1 of 2 approvals", shortOf.QuerySelector(".sr-only")!.TextContent);

            var met = Row(pane, "JSdotNet/Backlog#2").QuerySelector("[data-testid='pull-request-status-approvals']")!;
            Assert.Equal("met", met.GetAttribute("data-variant"));
            Assert.Equal("2/2", met.QuerySelector(".pull-request-status__count")!.TextContent);

            var unrequired = Row(pane, "JSdotNet/Backlog#3").QuerySelector("[data-testid='pull-request-status-approvals']")!;
            Assert.Equal("unrequired", unrequired.GetAttribute("data-variant"));
            Assert.Equal("1 approval, none required", unrequired.QuerySelector(".sr-only")!.TextContent);
        });
    }

    /// <summary>The row's status line (.devbook/domain/work/features.goals.md#pull-request-status):
    /// checks as passed/total in their variant and approvals as received/required, the
    /// words for a screen reader only — and the review in words in the detail.</summary>
    [Fact]
    public void The_row_carries_the_status_line_and_the_review_is_said_in_the_detail()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1) with
            {
                Checks = GitHubCheckState.Failing,
                CheckCounts = new GitHubCheckCounts(Passed: 7, Failed: 1, Pending: 2),
                Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 1, ChangesRequested: 0)
            },
            Pull("JSdotNet/Backlog", 2) with
            {
                CheckCounts = new GitHubCheckCounts(Passed: 9, Failed: 0, Pending: 0),
                Reviews = new GitHubReviewSummary(GitHubReviewState.Approved, Approvals: 2, ChangesRequested: 0)
            },
            Pull("JSdotNet/Backlog", 3) with
            {
                Reviews = new GitHubReviewSummary(GitHubReviewState.ChangesRequested, Approvals: 0, ChangesRequested: 1)
            });
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var first = Row(pane, "JSdotNet/Backlog#1").QuerySelector("[data-testid='pull-request-status-checks']")!;
            Assert.Equal("failing", first.GetAttribute("data-variant"));
            Assert.Equal("7/10", first.QuerySelector(".pull-request-status__count")!.TextContent);
            Assert.Equal("1 of 10 checks failing", first.QuerySelector(".sr-only")!.TextContent);
            // The base branch's rules were not read: the count alone, and no verdict on
            // whether it is enough.
            var approvals = Row(pane, "JSdotNet/Backlog#1").QuerySelector("[data-testid='pull-request-status-approvals']")!;
            Assert.Equal("received", approvals.GetAttribute("data-variant"));
            Assert.Equal("1", approvals.QuerySelector(".pull-request-status__count")!.TextContent);
            Assert.Equal("1 approval", approvals.QuerySelector(".sr-only")!.TextContent);

            // The row already names the pull request: the line draws no second #n.
            Assert.Null(Row(pane, "JSdotNet/Backlog#1").QuerySelector("[data-testid='pull-request-status-number']"));

            var second = Row(pane, "JSdotNet/Backlog#2").QuerySelector("[data-testid='pull-request-status-checks']")!;
            Assert.Equal("passed", second.GetAttribute("data-variant"));
            Assert.Equal("9/9", second.QuerySelector(".pull-request-status__count")!.TextContent);

            // No counts read: no checks mark.
            Assert.Null(Row(pane, "JSdotNet/Backlog#3").QuerySelector("[data-testid='pull-request-status-checks']"));
        });

        Select(pane, "JSdotNet/Backlog#1");
        pane.WaitForAssertion(() => Assert.Equal(("review", Ok, "1 approval"), ReadinessLines(pane)[1]));

        Select(pane, "JSdotNet/Backlog#2");
        pane.WaitForAssertion(() => Assert.Equal(("review", Ok, "2 approvals"), ReadinessLines(pane)[1]));

        Select(pane, "JSdotNet/Backlog#3");
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(("checks", Ok, "Passing"), ReadinessLines(pane)[0]);
            Assert.Equal(("review", "failing", "Changes requested"), ReadinessLines(pane)[1]);
        });
    }

    /// <summary>A repository with a label filter lists only the pull requests carrying
    /// one of its labels, in either case; the others are untouched. The badge counts
    /// what the filter left against what was read, the subtitle names the filter, and
    /// a filter changed in Settings narrows the rows already read.</summary>
    [Fact]
    public void A_repository_filtering_on_a_label()
    {
        // Given
        var client = new StubClient()
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1) with { Labels = ["Frontend"] },
                Pull("JSdotNet/Backlog", 2))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3));
        using var context = Context(client);
        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["frontend", "design"]).Value);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Almanac#3"], RowKeys(pane));
            Assert.Equal("2 of 3 pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
            Assert.Contains("Label filter on backlog: frontend or design.", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>Clearing a repository's label filter lists all of its pull requests again.</summary>
    [Fact]
    public void Clearing_the_label_filter_lists_every_pull_request_again()
    {
        var client = new StubClient()
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1) with { Labels = ["Frontend"] },
                Pull("JSdotNet/Backlog", 2))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3));
        using var context = Context(client);
        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["frontend", "design"]).Value);
        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Almanac#3"], RowKeys(pane)));

        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", []).Value);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2", "JSdotNet/Almanac#3"], RowKeys(pane));
            Assert.DoesNotContain("Label filter", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_label_filter_that_leaves_nothing_names_itself_in_the_empty_state()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 2) with { Labels = ["backend"] });
        using var context = Context(client, repositories: "JSdotNet/Backlog");
        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["frontend"]).Value);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='pull-request-row']"));
            var empty = pane.Find("[data-testid='pull-requests-empty']");
            Assert.Contains("None of the open pull requests carries a label the filter asks for.", empty.TextContent, StringComparison.Ordinal);
            Assert.Contains("Label filter on backlog: frontend.", empty.TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_label_filter_narrows_the_merged_view_too()
    {
        var client = new StubClient().Merged(
            "JSdotNet/Backlog",
            MergedPull("JSdotNet/Backlog", 10) with { Labels = ["frontend"] },
            MergedPull("JSdotNet/Backlog", 11));
        using var context = Context(client);
        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["FRONTEND"]).Value);

        var pane = OnMergedView(context);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane));
            Assert.Equal("1 of 2 merged pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
        });
    }

    /// <summary>The pin is a toggle in the detail's head whose name stays "Pin #n"
    /// while aria-pressed says whether it is pinned, and the store keeps it.</summary>
    [Fact]
    public void A_pull_request_is_pinned_and_unpinned_with_its_toggle()
    {
        var pins = Pins();
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)), pins: pins);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() =>
        {
            var pin = Detail(pane).QuerySelector("[data-testid='pull-request-pin']")!;
            Assert.Equal("Pin #1", pin.GetAttribute("aria-label"));
            Assert.Equal("false", pin.GetAttribute("aria-pressed"));

            // Nothing on the row is a control: the row is the button.
            Assert.Empty(Row(pane, "JSdotNet/Backlog#1").QuerySelectorAll("button, a"));
        });

        pane.Find("[data-testid='pull-request-pin']").Click();

        pane.WaitForAssertion(() =>
        {
            var pin = pane.Find("[data-testid='pull-request-pin']");
            Assert.Equal("Pin #1", pin.GetAttribute("aria-label"));
            Assert.Equal("true", pin.GetAttribute("aria-pressed"));
            Assert.Equal("true", Row(pane, "JSdotNet/Backlog#1").GetAttribute("data-pinned"));
        });
        Assert.True(pins.IsPinned("JSdotNet/Backlog", 1));

        pane.Find("[data-testid='pull-request-pin']").Click();

        pane.WaitForAssertion(() =>
        {
            var pin = pane.Find("[data-testid='pull-request-pin']");
            Assert.Equal("Pin #1", pin.GetAttribute("aria-label"));
            Assert.Equal("false", pin.GetAttribute("aria-pressed"));
        });
        Assert.False(pins.IsPinned("JSdotNet/Backlog", 1));
    }

    /// <summary>A pin ignores every filter — somebody else's, outside the header scope,
    /// without the repository's label — and sorts first.</summary>
    [Fact]
    public void A_pinned_row_ignores_every_filter_and_sorts_first()
    {
        var client = new StubClient()
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1, mine: true, updated: Noon) with { Labels = ["frontend"] },
                Pull("JSdotNet/Backlog", 2, mine: false, updated: Noon.AddHours(-5)) with { Labels = ["backend"] })
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3, updated: Noon.AddMinutes(-1)));
        client.Finds(Pull("JSdotNet/Backlog", 2, mine: false, updated: Noon.AddHours(-5)) with { Labels = ["backend"] });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 2)));
        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["frontend"]).Value);

        var pane = context.Render<PullRequestsPane>(parameters => parameters.Add(p => p.RepositoryScope, ["almanac"]));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#2", "JSdotNet/Almanac#3"], RowKeys(pane));
            Assert.Equal("true", Row(pane, "JSdotNet/Backlog#2").GetAttribute("data-pinned"));
            Assert.Equal("pinned", Groups(pane)[0].Lane);
        });
    }

    /// <summary>A pinned pull request that merged stays on the open view, saying so,
    /// with no act — until it is unpinned, when it leaves.</summary>
    [Fact]
    public void A_pinned_merged_pull_request_stays_until_it_is_unpinned()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 5, behind: true, mergeReady: true) with { IsMerged = true, MergedAt = Noon.AddHours(-1) });
        var pins = Pins(("JSdotNet/Backlog", 5));
        using var context = Context(client, pins: pins);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#5", "JSdotNet/Backlog#1"], RowKeys(pane));
            var merged = Row(pane, "JSdotNet/Backlog#5");
            Assert.Equal("Merged", Text(merged, "pull-request-verdict"));
            Assert.Null(merged.GetAttribute("data-lane"));

            // The detail of a merged pull request has no act, and no readiness to
            // report: only the pin is a control.
            var detail = Detail(pane);
            Assert.Equal("JSdotNet/Backlog#5", detail.GetAttribute("data-pull-request"));
            Assert.Empty(detail.QuerySelectorAll("[data-testid='pull-request-readiness']"));
            Assert.Equal(["pull-request-pin"], detail.QuerySelectorAll("button").Select(button => button.GetAttribute("data-testid")));
        });
        Assert.Contains("JSdotNet/Backlog 5", client.PinnedListed);

        pane.Find("[data-testid='pull-request-pin']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane)));
        Assert.False(pins.IsPinned("JSdotNet/Backlog", 5));
    }

    /// <summary>A pinned pull request closed without merging is in no lane, wears the
    /// archived tone, and offers nothing.</summary>
    [Fact]
    public void A_pinned_closed_pull_request_says_closed_and_offers_nothing()
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 5) with { IsClosed = true, ClosedAt = Noon.AddHours(-1) });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 5)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var chip = Row(pane, "JSdotNet/Backlog#5").QuerySelector("[data-testid='pull-request-verdict']")!;
            Assert.Equal("Closed", chip.TextContent.Trim());
            Assert.Contains("badge--tone-archived", chip.ClassList);

            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Equal("Closed", banner.GetAttribute("data-verdict"));
            Assert.Empty(banner.QuerySelectorAll(".pull-request-banner__acts"));
        });
    }

    /// <summary>A merged or closed pull request opened from a task's card — In progress
    /// or the side panel — is not on the open read, so it is read by number and drawn
    /// in the open list, marked current, picked for the detail and saying Merged or
    /// Closed, and its row is scrolled into view.</summary>
    [Theory]
    [InlineData(true, "Merged")]
    [InlineData(false, "Closed")]
    public void A_merged_or_closed_pull_request_opened_from_a_task_is_listed_and_scrolled_to(bool merged, string words)
    {
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 7, mine: false) with { IsMerged = merged, IsClosed = !merged, MergedAt = merged ? Noon.AddHours(-1) : null });
        using var context = Context(client);
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.FocusPullRequest, "JSdotNet/Backlog#7"));

        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#7");
            Assert.Equal("true", row.GetAttribute("data-focused"));
            Assert.Equal("true", row.GetAttribute("aria-pressed"));
            Assert.Equal(words, row.QuerySelector("[data-testid='pull-request-verdict']")!.TextContent.Trim());
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-view-open']").GetAttribute("aria-pressed"));
            Assert.Contains("JSdotNet/Backlog 7", client.PinnedListed);
        });
        pane.WaitForAssertion(() =>
            Assert.Equal(
                "[data-testid='pull-request-row'][data-focused='true']",
                Assert.Single(context.JSInterop.Invocations["backlogRevealRow"]).Arguments[0]));
    }

    /// <summary>A pull request pinned from the merged view is read by number, so the
    /// open view has it next time it is shown.</summary>
    [Fact]
    public void A_pull_request_pinned_from_the_merged_view_is_read_onto_the_open_view()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10));
        client.Finds(Pull("JSdotNet/Backlog", 10) with { IsMerged = true, MergedAt = Noon.AddHours(-10) });
        var pins = Pins();
        using var context = Context(client, pins: pins);

        var pane = OnMergedView(context);
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10"], RowKeys(pane)));
        Assert.Empty(client.PinnedListed);

        pane.Find("[data-testid='pull-request-pin']").Click();

        pane.WaitForAssertion(() => Assert.Contains("JSdotNet/Backlog 10", client.PinnedListed));
        pane.Find("[data-testid='pull-requests-view-open']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#10", "JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal("Merged", Text(Row(pane, "JSdotNet/Backlog#10"), "pull-request-verdict"));
        });
    }

    /// <summary>Mine is the reader's own pull requests and those related to one of
    /// their tasks, whoever opened them; the detail names the related task of every
    /// pull request, Everyone's included.</summary>
    [Fact]
    public void Choosing_Mine()
    {
        // Given
        var mineTask = new DeliveryRunReference(DeliveryRunReferenceKind.Task, "My task", null, null, null, EntryId: Guid.NewGuid());
        var otherTask = new DeliveryRunReference(DeliveryRunReferenceKind.Task, "Their task", null, null, null, EntryId: Guid.NewGuid());
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, mine: true),
            Pull("JSdotNet/Backlog", 2, mine: false),
            Pull("JSdotNet/Backlog", 3, mine: false));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.PullRequestTask, (pull, mineOnly) => pull.Number switch
            {
                2 => mineTask,
                3 when !mineOnly => otherTask,
                _ => null
            }));

        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));
        pane.Find("[data-testid='pull-requests-filter-everyone']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2", "JSdotNet/Backlog#3"], RowKeys(pane)));

        Select(pane, "JSdotNet/Backlog#3");
        pane.WaitForAssertion(() => Assert.Equal("Their task", Text(Detail(pane), "pull-request-task")));

        // When
        pane.Find("[data-testid='pull-requests-filter-mine']").Click();

        // Then
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane)));

        Select(pane, "JSdotNet/Backlog#2");
        pane.WaitForAssertion(() => Assert.Equal("My task", Text(Detail(pane), "pull-request-task")));
    }

    /// <summary>Two pins made while the first one's read is still out send one read
    /// each: the second asks GitHub only for the new pin and waits on the first's read for
    /// the other, since the cache never asks for a number twice. The pane's own read with
    /// both pins then lands with the older one, and the older one, which has only the
    /// first, must not become the last word, or the second pin never reaches the open
    /// view.</summary>
    [Fact]
    public void An_older_pinned_read_landing_last_does_not_overwrite_a_newer_one()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Merged("JSdotNet/Backlog", MergedPull("JSdotNet/Backlog", 10), MergedPull("JSdotNet/Backlog", 11));
        client.Finds(
            Pull("JSdotNet/Backlog", 10) with { IsMerged = true, MergedAt = Noon.AddHours(-10) },
            Pull("JSdotNet/Backlog", 11) with { IsMerged = true, MergedAt = Noon.AddHours(-11) });
        var older = new TaskCompletionSource();
        var newer = new TaskCompletionSource();
        client.PinnedGate = numbers => numbers.Contains(11) ? newer.Task : older.Task;
        using var context = Context(client, pins: Pins());

        var pane = OnMergedView(context);
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#10", "JSdotNet/Backlog#11"], RowKeys(pane)));

        Select(pane, "JSdotNet/Backlog#10");
        pane.WaitForAssertion(() => Assert.Equal("JSdotNet/Backlog#10", Detail(pane).GetAttribute("data-pull-request")));
        // Each read is held at the gate, so nothing renders once the stub records it and
        // a WaitForAssertion would check once, maybe before the pool got there, and never
        // again. Wait on the stub itself.
        string[] Asked() { lock (client.PinnedListed) return [.. client.PinnedListed]; }

        pane.Find("[data-testid='pull-request-pin']").Click();
        Assert.True(SpinWait.SpinUntil(() => Asked().Length == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal(["JSdotNet/Backlog 10"], Asked());

        Select(pane, "JSdotNet/Backlog#11");
        pane.WaitForAssertion(() => Assert.Equal("JSdotNet/Backlog#11", Detail(pane).GetAttribute("data-pull-request")));
        pane.Find("[data-testid='pull-request-pin']").Click();
        Assert.True(SpinWait.SpinUntil(() => Asked().Length == 2, TimeSpan.FromSeconds(5)));
        Assert.Equal(["JSdotNet/Backlog 10", "JSdotNet/Backlog 11"], Asked());

        pane.InvokeAsync(newer.SetResult);
        pane.InvokeAsync(older.SetResult);
        pane.Find("[data-testid='pull-requests-view-open']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal(["JSdotNet/Backlog#10", "JSdotNet/Backlog#11", "JSdotNet/Backlog#1"], RowKeys(pane)));
    }

    /// <summary>A label filter set in Settings after the pane has read narrows the
    /// rows already in front of the reader, with no read of its own.</summary>
    [Fact]
    public void A_label_filter_set_after_the_pane_has_read_narrows_it_without_a_read()
    {
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1) with { Labels = ["frontend"] },
            Pull("JSdotNet/Backlog", 2) with { Labels = ["backend"] });
        using var context = Context(client, repositories: "JSdotNet/Backlog");

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane)));
        var reads = client.ListCalls;

        Assert.IsType<Ok>(SettingsOf(context).SetPullRequestLabels("backlog", ["Frontend"]).Value);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal("1 of 2 pull requests", pane.Find("[data-testid='pull-requests-count']").TextContent.Trim());
            Assert.Contains("Label filter on backlog: Frontend.", pane.Find("[data-testid='pull-requests-subtitle']").TextContent, StringComparison.Ordinal);
        });
        Assert.Equal(reads, client.ListCalls);
    }

    // --- Scenarios of .devbook/domain/repositories/requirements.md ------------------

    /// <summary>requirements.md#requirement-a-merged-pull-request-reads-merged-instead-of-its-marks</summary>
    [Fact]
    public void A_merged_pull_request()
    {
        // Given
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 1355) with
        {
            IsMerged = true,
            MergedAt = Noon.AddHours(-1),
            CheckCounts = new GitHubCheckCounts(Passed: 14, Failed: 0, Pending: 0),
            Reviews = new GitHubReviewSummary(GitHubReviewState.Approved, Approvals: 2, ChangesRequested: 0)
        });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 1355)));

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1355");
            Assert.Equal("Merged", Text(row, "pull-request-verdict"));
            Assert.Null(row.QuerySelector("[data-testid='pull-request-status-checks']"));
            Assert.Null(row.QuerySelector("[data-testid='pull-request-status-approvals']"));
        });
    }

    /// <summary>requirements.md#requirement-unreadable-branch-rules-leave-the-approvals-received</summary>
    [Fact]
    public void Rules_hidden_from_the_reader()
    {
        // Given: the rules of main are read, those of release are not.
        var client = new StubClient()
            .Requires("main", 2)
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1372, baseRef: "release") with
                {
                    Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 1, ChangesRequested: 0)
                });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var approvals = Row(pane, "JSdotNet/Backlog#1372").QuerySelector("[data-testid='pull-request-status-approvals']")!;
            Assert.Equal("received", approvals.GetAttribute("data-variant"));
            Assert.Equal("1", approvals.QuerySelector(".pull-request-status__count")!.TextContent);
        });
    }

    /// <summary>requirements.md#requirement-a-row-shows-what-the-pull-request-is-and-what-it-waits-on</summary>
    [Fact]
    public void A_pull_request_behind_its_base()
    {
        // Given
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1341, behind: true, updated: Noon.AddHours(-2)) with
            {
                CheckCounts = new GitHubCheckCounts(Passed: 14, Failed: 0, Pending: 0),
                Reviews = new GitHubReviewSummary(GitHubReviewState.Approved, Approvals: 1, ChangesRequested: 0)
            });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>(parameters => parameters
            .Add(p => p.RepositoryColour, repository => repository == "JSdotNet/Backlog" ? 2 : null));

        // Then
        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1341");
            var edge = row.QuerySelector("[data-testid='pull-request-repository']")!;
            Assert.Contains("repo-mark--2", edge.ClassName, StringComparison.Ordinal);
            Assert.Equal("backlog", edge.TextContent.Trim());
            Assert.Equal("#1341", row.QuerySelector(".pull-requests-row__number")!.TextContent.Trim());
            Assert.Equal("Behind", Text(row, "pull-request-verdict"));
            Assert.Equal("Pull request 1341", row.QuerySelector(".pull-requests-row__title")!.TextContent.Trim());
            Assert.Equal("feature-1341", row.QuerySelector(".pull-requests-row__branch")!.TextContent.Trim());
            Assert.Equal("2h ago", row.QuerySelector(".pull-requests-row__age")!.TextContent.Trim());
            Assert.NotNull(row.QuerySelector("[data-testid='pull-request-status-checks']"));
            Assert.NotNull(row.QuerySelector("[data-testid='pull-request-status-approvals']"));
        });
    }

    /// <summary>requirements.md#requirement-a-pinned-pull-request-stays-in-view</summary>
    [Fact]
    public void A_pinned_pull_request_merges()
    {
        // Given
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, conflicts: true));
        client.Finds(Pull("JSdotNet/Backlog", 1341) with { IsMerged = true, MergedAt = Noon.AddHours(-1) });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 1341)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(2, RowKeys(pane).Count));

        // When
        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("true", pane.Find("[data-testid='pull-requests-lane-needs-you']").GetAttribute("aria-pressed"));
            Assert.Equal(["JSdotNet/Backlog#1341", "JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal(("pinned", "Pinned", 1), Groups(pane)[0]);
            Assert.Equal("true", Row(pane, "JSdotNet/Backlog#1341").GetAttribute("data-pinned"));
        });
    }

    /// <summary>requirements.md#requirement-a-pin-is-read-outside-the-registry-and-the-scope</summary>
    [Fact]
    public void A_pin_in_a_repository_no_longer_registered()
    {
        // Given
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("octo/retired", 7));
        using var context = Context(client, pins: Pins(("octo/retired", 7)));
        Assert.DoesNotContain(SettingsOf(context).Current.Repositories, repository => repository.FullName == "octo/retired");

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["octo/retired#7", "JSdotNet/Backlog#1"], RowKeys(pane));
            Assert.Equal(("pinned", "Pinned", 1), Groups(pane)[0]);
        });
    }

    /// <summary>requirements.md#requirement-a-pin-is-read-outside-the-registry-and-the-scope</summary>
    [Fact]
    public void A_pin_outside_the_scope()
    {
        // Given: #2 merged, so only the read by number can bring it in.
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 3));
        client.Finds(Pull("JSdotNet/Backlog", 2) with { IsMerged = true, MergedAt = Noon.AddHours(-1) });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 2)));

        // When
        var pane = context.Render<PullRequestsPane>(parameters => parameters.Add(p => p.RepositoryScope, ["almanac"]));

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["JSdotNet/Backlog#2", "JSdotNet/Almanac#3"], RowKeys(pane));
            Assert.Equal(("pinned", "Pinned", 1), Groups(pane)[0]);
        });
    }

    /// <summary>requirements.md#requirement-a-pin-is-read-outside-the-registry-and-the-scope</summary>
    [Fact]
    public void A_pin_in_an_archived_repository()
    {
        // Given
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1))
            .Refuses("octo/broken", "Could not resolve to a Repository with the name 'octo/broken'.");
        client.Finds(Pull("JSdotNet/Backlog", 5));
        client.PinnedGate = numbers => numbers.Contains(7) ? throw new GitHubException("Could not resolve to a Repository with the name 'octo/broken'.") : Task.CompletedTask;
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 5), ("octo/broken", 7)));
        Assert.IsType<Ok>(SettingsOf(context).SetRepositoryArchived("broken", archived: true).Value);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() => Assert.Equal(["JSdotNet/Backlog#5", "JSdotNet/Backlog#1"], RowKeys(pane)));
        Assert.Equal(["JSdotNet/Backlog 5"], client.PinnedListed);
        Assert.Empty(pane.FindAll("[data-testid='pull-requests-unreadable']"));
    }

    /// <summary>requirements.md#requirement-lane-counts-match-the-list</summary>
    [Fact]
    public void Mine_and_Needs_you()
    {
        // Given: Mine, the pane's default, with two of the reader's pull requests in conflict.
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1, conflicts: true),
            Pull("JSdotNet/Backlog", 2, conflicts: true),
            Pull("JSdotNet/Backlog", 3),
            Pull("JSdotNet/Backlog", 4, conflicts: true, mine: false));
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Equal(3, RowKeys(pane).Count));

        // When
        pane.Find("[data-testid='pull-requests-lane-needs-you']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("2", Tiles(pane)[0].Total);
            Assert.Equal(["JSdotNet/Backlog#1", "JSdotNet/Backlog#2"], RowKeys(pane));
        });
    }

    /// <summary>requirements.md#requirement-a-failed-check-or-a-change-request-decides-at-once</summary>
    [Fact]
    public void One_failure_among_running_checks()
    {
        // Given: GitHub's roll-up still says pending; the counts hold one failure.
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1344) with
            {
                Checks = GitHubCheckState.Pending,
                CheckCounts = new GitHubCheckCounts(Passed: 2, Failed: 1, Pending: 11)
            });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
            Assert.Equal("FailingChecks", pane.Find("[data-testid='pull-request-banner']").GetAttribute("data-verdict")));
    }

    /// <summary>requirements.md#requirement-a-failed-check-or-a-change-request-decides-at-once</summary>
    [Fact]
    public void Changes_requested_where_no_review_is_required()
    {
        // Given: main's rules were read and ask for no review.
        var client = new StubClient()
            .Requires("main", null)
            .Lists(
                "JSdotNet/Backlog",
                Pull("JSdotNet/Backlog", 1350) with
                {
                    Reviews = new GitHubReviewSummary(GitHubReviewState.ChangesRequested, Approvals: 0, ChangesRequested: 1)
                });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
            Assert.Equal("ChangesRequested", pane.Find("[data-testid='pull-request-banner']").GetAttribute("data-verdict")));
    }

    /// <summary>requirements.md#requirement-ready-waits-on-githubs-mergeable-answer</summary>
    [Fact]
    public void Not_yet_mergeable()
    {
        // Given: everything met, but GitHub does not yet report it mergeable.
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1341, mergeReady: false)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        Select(pane, "JSdotNet/Backlog#1341");

        // Then
        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Equal("Ready", banner.GetAttribute("data-verdict"));
            Assert.Equal("Merge when ready", Assert.Single(banner.QuerySelectorAll("[data-testid='pull-request-merge']")).TextContent.Trim());
            Assert.DoesNotContain("Merge now", banner.TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>requirements.md#requirement-an-auto-merge-github-holds-can-be-cancelled</summary>
    [Fact]
    public void A_draft_with_an_auto_merge()
    {
        // Given
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1341, draft: true, autoMerge: true)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        Select(pane, "JSdotNet/Backlog#1341");

        // Then
        pane.WaitForAssertion(() =>
        {
            var banner = pane.Find("[data-testid='pull-request-banner']");
            Assert.Equal("Draft", banner.GetAttribute("data-verdict"));
            Assert.Equal(
                ["Cancel auto-merge", "Ready for review"],
                banner.QuerySelectorAll(".pull-request-banner__acts > *").Select(act => act.TextContent.Trim()).Order(StringComparer.Ordinal));
        });
    }

    /// <summary>requirements.md#requirement-the-mergeable-line-names-conflicts-without-counting-files</summary>
    [Fact]
    public void Conflicts_in_three_files()
    {
        // Given
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1350, conflicts: true)));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        Select(pane, "JSdotNet/Backlog#1350");

        // Then
        pane.WaitForAssertion(() =>
        {
            var (_, state, words) = Assert.Single(ReadinessLines(pane), entry => entry.Line == "mergeable");
            Assert.Equal("failing", state);
            Assert.Equal("Conflicts with main", words);
            Assert.DoesNotContain(words, char.IsDigit);
        });
    }

    /// <summary>requirements.md#requirement-checks-are-listed-failures-first</summary>
    [Fact]
    public void Fourteen_checks()
    {
        // Given: two passed, then eleven running, and the one failure last.
        IEnumerable<GitHubCheck> checks =
        [
            new GitHubCheck("restore", GitHubCheckState.Passing, null, null, 41),
            new GitHubCheck("build", GitHubCheckState.Passing, null, null, 41),
            .. Enumerable.Range(1, 11).Select(n => new GitHubCheck($"running-{n}", GitHubCheckState.Pending, null, null, 41)),
            new GitHubCheck("unit", GitHubCheckState.Failing, null, null, 41)
        ];
        var pull = Pull("JSdotNet/Backlog", 1344) with
        {
            Checks = GitHubCheckState.Failing,
            CheckCounts = new GitHubCheckCounts(Passed: 2, Failed: 1, Pending: 11),
            HeadChecks = [.. checks]
        };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        Select(pane, "JSdotNet/Backlog#1344");

        // Then
        pane.WaitForAssertion(() =>
        {
            var list = pane.Find("[data-testid='pull-request-detail-checks']");
            var shown = list.QuerySelectorAll("li[data-check-state]");
            Assert.Equal(6, shown.Length);
            Assert.Equal("unit", shown[0].QuerySelector(".pull-request-detail-checks__name")!.TextContent.Trim());
            Assert.Equal("Failed", shown[0].QuerySelector(".pull-request-detail-checks__word")!.TextContent.Trim());
            Assert.All(shown.Skip(1), check => Assert.Equal("Running", check.QuerySelector(".pull-request-detail-checks__word")!.TextContent.Trim()));
            Assert.Equal("and 8 more", list.QuerySelector(".pull-request-detail-checks__more")!.TextContent.Trim());
        });
    }

    /// <summary>requirements.md#requirement-a-failure-past-the-first-fifty-checks-is-found: the
    /// pane over the 80 checks the read gathered; that the read pages past the first fifty is
    /// <c>GitHubClientHeadChecksTests.The_seventieth_check_failed</c>.</summary>
    [Fact]
    public void The_seventieth_check_failed()
    {
        // Given: #1380's head commit has 80 checks and its only failure is the 70th.
        var pull = Pull("JSdotNet/Backlog", 1380) with
        {
            Checks = GitHubCheckState.Failing,
            CheckCounts = new GitHubCheckCounts(Passed: 79, Failed: 1, Pending: 0),
            HeadChecks = [.. Enumerable.Range(1, 80).Select(n => new GitHubCheck($"job-{n}", n == 70 ? GitHubCheckState.Failing : GitHubCheckState.Passing, null, null, 41))]
        };
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", pull));

        // When: the pane lists it.
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("FailingChecks", pane.Find("[data-testid='pull-request-banner']").GetAttribute("data-verdict"));
            var first = pane.Find("[data-testid='pull-request-detail-checks'] li[data-check-state]");
            Assert.Equal("job-70", first.QuerySelector(".pull-request-detail-checks__name")!.TextContent.Trim());
            Assert.Equal("Failed", first.QuerySelector(".pull-request-detail-checks__word")!.TextContent.Trim());
        });
    }

    /// <summary>requirements.md#requirement-a-pull-request-from-a-fork-has-no-behind-count</summary>
    [Fact]
    public void A_fork_s_pull_request()
    {
        // Given
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1390) with { IsCrossRepository = true, BehindBy = null }));
        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.Single(RowKeys(pane)));

        // When
        Select(pane, "JSdotNet/Backlog#1390");

        // Then
        pane.WaitForAssertion(() =>
        {
            var (_, _, words) = Assert.Single(ReadinessLines(pane), entry => entry.Line == "up-to-date");
            Assert.Equal("Not compared", words);
            Assert.DoesNotContain(words, char.IsDigit);
        });
    }

    /// <summary>requirements.md#requirement-re-run-failed-asks-every-failed-workflow-run-once</summary>
    [Fact]
    public void GitHub_refuses_one_run()
    {
        // Given: three failed workflow runs, one of which GitHub refuses to re-run.
        var failing = Pull("JSdotNet/Backlog", 1344) with
        {
            Checks = GitHubCheckState.Failing,
            HeadChecks =
            [
                new GitHubCheck("build", GitHubCheckState.Failing, null, null, 41),
                new GitHubCheck("lint", GitHubCheckState.Failing, null, null, 42),
                new GitHubCheck("e2e", GitHubCheckState.Failing, null, null, 43)
            ]
        };
        var client = new StubClient().Lists("JSdotNet/Backlog", failing).RefusesRun(42, "This workflow run cannot be re-run.");
        using var context = Context(client);

        var pane = context.Render<PullRequestsPane>();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='pull-request-rerun-failed']")));

        // When
        pane.Find("[data-testid='pull-request-rerun-failed']").Click();

        // Then
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["rerun JSdotNet/Backlog run 41", "rerun JSdotNet/Backlog run 42", "rerun JSdotNet/Backlog run 43"],
                client.Acts);
            Assert.Contains(Toasts(context), toast => toast.Message.Contains("2 of the 3 workflow runs did start again", StringComparison.Ordinal));
        });
    }

    /// <summary>requirements.md#requirement-a-pull-request-asking-for-your-review-says-so</summary>
    [Fact]
    public void The_viewer_is_asked()
    {
        // Given
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1363) with
            {
                Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 0, ChangesRequested: 0),
                ViewerReviewRequested = true
            });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var marks = Row(pane, "JSdotNet/Backlog#1363").QuerySelector("[data-testid='pull-request-status']")!;
            var last = marks.Children[^1];
            Assert.Equal("pull-request-status-your-review", last.GetAttribute("data-testid"));
            Assert.Equal("pull-request-status-approvals", marks.Children[^2].GetAttribute("data-testid"));
            Assert.Equal("your review", last.QuerySelector("[aria-hidden='true']")!.TextContent.Trim());
            Assert.Equal("your review is requested", last.QuerySelector(".sr-only")!.TextContent.Trim());
        });
    }

    /// <summary>requirements.md#requirement-a-pull-request-asking-for-your-review-says-so</summary>
    [Fact]
    public void Only_a_team_or_another_person_is_asked()
    {
        // Given: the pending requests name a team and another person, not the viewer.
        var client = new StubClient().Lists(
            "JSdotNet/Backlog",
            Pull("JSdotNet/Backlog", 1350) with
            {
                Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 0, ChangesRequested: 0),
                ViewerReviewRequested = false
            });
        using var context = Context(client);

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1350");
            Assert.NotNull(row.QuerySelector("[data-testid='pull-request-status']"));
            Assert.Null(row.QuerySelector("[data-testid='pull-request-status-your-review']"));
            Assert.DoesNotContain("your review", row.TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>requirements.md#requirement-a-pull-request-asking-for-your-review-says-so</summary>
    [Fact]
    public void The_pull_request_has_merged()
    {
        // Given: it merged while its review request named the viewer.
        var client = new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1));
        client.Finds(Pull("JSdotNet/Backlog", 1355) with { IsMerged = true, MergedAt = Noon.AddHours(-1), ViewerReviewRequested = true });
        using var context = Context(client, pins: Pins(("JSdotNet/Backlog", 1355)));

        // When
        var pane = context.Render<PullRequestsPane>();

        // Then
        pane.WaitForAssertion(() =>
        {
            var row = Row(pane, "JSdotNet/Backlog#1355");
            Assert.Equal("Merged", Text(row, "pull-request-verdict"));
            Assert.Null(row.QuerySelector("[data-testid='pull-request-status-your-review']"));
            Assert.DoesNotContain("your review", row.TextContent, StringComparison.Ordinal);
        });
    }

    // --- Helpers --------------------------------------------------------------

    private const string Ok = "ok";

    /// <summary>One open pull request per named state, for the theories over the
    /// verdicts and the readiness lines.</summary>
    private static GitHubOpenPullRequest PullIn(string state) => state switch
    {
        "conflicts" => Pull("JSdotNet/Backlog", 1, conflicts: true),
        "failing-actions-run" => Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            HeadChecks = [new GitHubCheck("build", GitHubCheckState.Failing, null, null, 41)]
        },
        "failing-other-check" => Pull("JSdotNet/Backlog", 1) with
        {
            Checks = GitHubCheckState.Failing,
            HeadChecks = [new GitHubCheck("ci/external", GitHubCheckState.Failing, null, null, null)]
        },
        "changes-requested" => Pull("JSdotNet/Backlog", 1) with
        {
            Reviews = new GitHubReviewSummary(GitHubReviewState.ChangesRequested, Approvals: 0, ChangesRequested: 1)
        },
        "behind" => Pull("JSdotNet/Backlog", 1, behind: true),
        "draft" => Pull("JSdotNet/Backlog", 1, draft: true),
        "checks-running" => Pull("JSdotNet/Backlog", 1) with { Checks = GitHubCheckState.Pending },
        "review-required" => Pull("JSdotNet/Backlog", 1) with
        {
            Reviews = new GitHubReviewSummary(GitHubReviewState.ReviewRequired, Approvals: 0, ChangesRequested: 0)
        },
        "ready-merge-ready" => Pull("JSdotNet/Backlog", 1, mergeReady: true),
        "ready" => Pull("JSdotNet/Backlog", 1),
        "ready-auto-merge-on" => Pull("JSdotNet/Backlog", 1, autoMerge: true),
        "no-checks" => Pull("JSdotNet/Backlog", 1) with { Checks = GitHubCheckState.None },
        "checks-passed" => Pull("JSdotNet/Backlog", 1) with { CheckCounts = new GitHubCheckCounts(9, 0, 0) },
        "checks-running-2" => Pull("JSdotNet/Backlog", 1) with { Checks = GitHubCheckState.Pending, CheckCounts = new GitHubCheckCounts(5, 0, 2) },
        "checks-failing" => Pull("JSdotNet/Backlog", 1) with { Checks = GitHubCheckState.Failing, CheckCounts = new GitHubCheckCounts(8, 1, 0) },
        "roll-up-passing" => Pull("JSdotNet/Backlog", 1),
        "two-approvals" => Pull("JSdotNet/Backlog", 1) with
        {
            Reviews = new GitHubReviewSummary(GitHubReviewState.Approved, Approvals: 2, ChangesRequested: 0)
        },
        "behind-by" => Pull("JSdotNet/Backlog", 1) with { BehindBy = 3 },
        "level" => Pull("JSdotNet/Backlog", 1) with { BehindBy = 0 },
        "fork" => Pull("JSdotNet/Backlog", 1) with { IsCrossRepository = true },
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No such state.")
    };

    private static string? Text(AngleSharp.Dom.IElement element, string testId) =>
        element.QuerySelector($"[data-testid='{testId}']")?.TextContent.Trim();

    /// <summary>What a stacked row says it waits on, in its own words.</summary>
    private static string? WaitsOn(AngleSharp.Dom.IElement row) =>
        row.QuerySelector("[data-testid='pull-request-waits-on']")?.TextContent.Trim();

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<PullRequestsPane> pane, string key) =>
        pane.Find($"[data-testid='pull-request-row'][data-pull-request='{key}']");

    private static AngleSharp.Dom.IElement Detail(IRenderedComponent<PullRequestsPane> pane) =>
        pane.Find("[data-testid='pull-request-detail']");

    /// <summary>Presses a row, which picks it for the detail.</summary>
    private static void Select(IRenderedComponent<PullRequestsPane> pane, string key) => Row(pane, key).Click();

    /// <summary>Each tile as the reader reads it: its lane, its name, its count, and
    /// its line of reasons.</summary>
    private static List<(string? Lane, string Label, string Total, string Reasons)> Tiles(IRenderedComponent<PullRequestsPane> pane) =>
        [.. pane.FindAll("[data-testid='pull-requests-lanes'] > [data-lane]").Select(tile => (
            tile.GetAttribute("data-lane"),
            tile.QuerySelector(".pull-requests-lane__label")!.TextContent.Trim(),
            tile.QuerySelector(".pull-requests-lane__number")!.TextContent.Trim(),
            tile.QuerySelector(".pull-requests-lane__reasons")!.TextContent.Trim()))];

    /// <summary>Each group of the list: its lane, its heading, and how many rows it
    /// holds.</summary>
    private static List<(string? Lane, string Label, int Rows)> Groups(IRenderedComponent<PullRequestsPane> pane) =>
        [.. pane.FindAll("[data-testid='pull-requests-group']").Select(group =>
        {
            var heading = group.QuerySelector(".pull-requests-group__heading")!;
            var size = heading.QuerySelector(".pull-requests-group__size")!.TextContent.Trim();
            var label = heading.TextContent.Trim()[..^size.Length].Trim();
            var rows = group.QuerySelectorAll("[data-testid='pull-request-row']").Length;

            Assert.Equal(rows.ToString(System.Globalization.CultureInfo.InvariantCulture), size);
            return (group.GetAttribute("data-lane"), label, rows);
        })];

    /// <summary>The detail's readiness lines: which line, its state, and its words.</summary>
    private static List<(string? Line, string? State, string Words)> ReadinessLines(IRenderedComponent<PullRequestsPane> pane) =>
        [.. pane.FindAll("[data-testid='pull-request-readiness'] > li").Select(line => (
            line.GetAttribute("data-line"),
            line.GetAttribute("data-state"),
            line.QuerySelector(".pull-request-readiness__words")!.FirstChild!.TextContent.Trim()))];

    /// <summary>An element's text with its markup's line breaks and indentation
    /// collapsed to single spaces, as a reader sees it.</summary>
    private static string NormalizedText(AngleSharp.Dom.IElement element) =>
        System.Text.RegularExpressions.Regex.Replace(element.TextContent, @"\s+", " ").Trim();

    /// <summary>The pane, opened and switched to Recently merged once its first read
    /// is in.</summary>
    private static IRenderedComponent<PullRequestsPane> OnMergedView(
        BunitContext context,
        Action<ComponentParameterCollectionBuilder<PullRequestsPane>>? parameters = null)
    {
        var pane = context.Render<PullRequestsPane>(builder => parameters?.Invoke(builder));
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='pull-requests-loading']")));
        pane.Find("[data-testid='pull-requests-view-merged']").Click();
        return pane;
    }

    // --- Published evidence -----------------------------------------------------------

    /// <summary>A row whose branch has a published manifest wears the evidence chip, and
    /// picking it draws the manifest's frames in the detail; a row without one wears
    /// none.</summary>
    [Fact]
    public void A_branch_with_published_evidence_wears_the_chip_and_its_detail_draws_the_frames()
    {
        var client = new StubClient()
            .Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1, updated: Noon.AddHours(-2)))
            .Lists("JSdotNet/Almanac", Pull("JSdotNet/Almanac", 2, updated: Noon.AddHours(-1)));
        using var context = Context(client);
        var evidence = new StubBranchEvidence(("JSdotNet/Almanac", "feature-2"));
        context.Services.AddSingleton<IDeliveryRunEvidence>(evidence);

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() =>
        {
            var rows = pane.FindAll("[data-testid='pull-request-row']");
            Assert.Equal(2, rows.Count);
            Assert.NotNull(rows[0].QuerySelector("[data-testid='pull-request-evidence-chip']"));
            Assert.Null(rows[1].QuerySelector("[data-testid='pull-request-evidence-chip']"));
        });

        pane.WaitForAssertion(() =>
        {
            var section = Detail(pane).QuerySelector("[data-testid='pull-request-evidence']");
            Assert.NotNull(section);
            Assert.Equal("From evidence @abc1234 on evidence/feature-2", section.QuerySelector("[data-testid='pull-request-evidence-source']")!.TextContent.Trim());
            var frames = section.QuerySelectorAll("[data-testid='pull-request-evidence-frame']");
            Assert.Equal(2, frames.Length);
            Assert.Equal("data:image/png;base64,AA==", frames[0].GetAttribute("src"));
            Assert.Contains("failed", frames[0].GetAttribute("alt"), StringComparison.Ordinal);
        });

        Assert.Contains(("JSdotNet/Backlog", "feature-1"), evidence.Probed);
        Assert.Equal([("JSdotNet/Almanac", "feature-2")], evidence.Read);

        // The other row has no manifest, so its detail has no evidence section.
        pane.FindAll("[data-testid='pull-request-row']")[1].Click();
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("JSdotNet/Backlog#1", Detail(pane).GetAttribute("data-pull-request"));
            Assert.Null(Detail(pane).QuerySelector("[data-testid='pull-request-evidence']"));
        });
    }

    /// <summary>A host that registered no manifest reader draws no chip.</summary>
    [Fact]
    public void Without_a_manifest_reader_no_row_wears_the_chip()
    {
        using var context = Context(new StubClient().Lists("JSdotNet/Backlog", Pull("JSdotNet/Backlog", 1)));

        var pane = context.Render<PullRequestsPane>();

        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("[data-testid='pull-request-row']")));
        Assert.Empty(pane.FindAll("[data-testid='pull-request-evidence-chip']"));
        Assert.Empty(pane.FindAll("[data-testid='pull-request-evidence']"));
    }

    /// <summary>A manifest reader that knows the branches it was given, each with a failed
    /// frame and a passed one, and records what it was asked.</summary>
    private sealed class StubBranchEvidence(params (string Repository, string Branch)[] published) : IDeliveryRunEvidence
    {
        public System.Collections.Concurrent.ConcurrentBag<(string, string)> Probed { get; } = [];

        public List<(string, string)> Read { get; } = [];

        public Task<DeliveryStageFrames?> FramesAsync(DeliveryRun run, int stageIndex, CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryStageFrames?>(null);

        public Task<DeliveryBranchEvidence?> BranchEvidenceAsync(string repository, string branch, CancellationToken cancellationToken = default)
        {
            Probed.Add((repository, branch));
            return Task.FromResult(Knows(repository, branch)
                ? new DeliveryBranchEvidence($"evidence/{branch}", "abc1234def", ["abc1234/manifest.json"])
                : null);
        }

        public Task<DeliveryBranchFrames?> BranchFramesAsync(string repository, string branch, CancellationToken cancellationToken = default)
        {
            lock (Read) Read.Add((repository, branch));
            return Task.FromResult(Knows(repository, branch)
                ? new DeliveryBranchFrames($"evidence/{branch}", "abc1234def", "abc1234/manifest.json", null,
                [
                    new DeliveryEvidenceFrame("capture/02-fail.png", "ordering.checkout.guest-pays", null, "failed", "data:image/png;base64,AA=="),
                    new DeliveryEvidenceFrame("capture/01-cart.png", "ordering.checkout.guest-pays", "before", "passed", "data:image/png;base64,AQ==")
                ])
                : null);
        }

        private bool Knows(string repository, string branch) =>
            published.Any(item => string.Equals(item.Repository, repository, StringComparison.OrdinalIgnoreCase) && item.Branch == branch);
    }

    private static List<string?> RowKeys(IRenderedComponent<PullRequestsPane> pane) =>
        [.. pane.FindAll("[data-testid='pull-request-row']").Select(row => row.GetAttribute("data-pull-request"))];

    private static IReadOnlyList<ToastMessage> Toasts(BunitContext context) =>
        context.Services.GetRequiredService<IToastChannel>().Visible;

    private BunitContext Context(
        StubClient client,
        string repositories = "JSdotNet/Backlog\nJSdotNet/Almanac\nocto/broken",
        IReadOnlyList<AgentSession>? sessions = null,
        bool toasts = true,
        PullRequestPinsStore? pins = null)
    {
        var settings = new GitHubSettingsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "github.json"));
        var (parsed, errors) = GitHubSettings.ParseText(repositories);
        Assert.Empty(errors);
        Assert.IsType<Ok>(settings.SetRepositories(parsed).Value);

        // A repository the stub was told nothing about lists nothing, so the default
        // three-repository workspace reads as Backlog and Almanac plus an empty one.
        foreach (var repository in parsed.Where(repository => !client.Knows(repository.FullName)))
        {
            client.Lists(repository.FullName);
        }

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        // One clock for the adapter's window and the pane's "2h ago", stopped at noon.
        var clock = new FakeTimeProvider(Noon);
        context.Services.AddSingleton<TimeProvider>(clock);
        context.Services.AddSingleton(new GitHubIntegration(settings, client, new Backlog.Tests.StubProbe(new GitHubConnection(true, "Connected.")), time: clock));
        // The pane reads and acts through Repositories' contract, composed the
        // way the hosts compose it: the real module, with GitHub — the stub client here —
        // behind it, so what each test says GitHub holds is still what the pane draws.
        context.Services.AddSingleton(settings);
        context.Services.AddRepositoriesModule();
        context.Services.AddRepositoriesAdapters();
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource(sessions ?? []));
        if (toasts) TasksTestHost.AddToastChannel(context.Services);
        if (pins is not null) context.Services.AddSingleton(pins);

        return context;
    }

    /// <summary>A pins store of the test's own, in its temp folder.</summary>
    private PullRequestPinsStore Pins(params (string Repository, int Number)[] pinned)
    {
        var store = new PullRequestPinsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "pull-request-pins.json"));
        foreach (var (repository, number) in pinned) store.Pin(repository, number);
        return store;
    }

    private static GitHubSettingsStore SettingsOf(BunitContext context) =>
        context.Services.GetRequiredService<GitHubIntegration>().Settings;

    private static GitHubOpenPullRequest Pull(
        string repository,
        int number,
        bool mine = true,
        bool draft = false,
        bool mergeReady = false,
        bool autoMerge = false,
        bool behind = false,
        bool conflicts = false,
        DateTimeOffset? updated = null,
        string baseRef = "main") =>
        new(
            number,
            $"https://github.com/{repository}/pull/{number}",
            $"Pull request {number}",
            repository,
            $"PR_{number}",
            IsDraft: draft,
            HeadRefName: $"feature-{number}",
            HeadSha: $"sha-{number}",
            BaseRefName: baseRef,
            AuthorLogin: mine ? "JSdotNet" : "someone-else",
            ViewerDidAuthor: mine,
            Checks: GitHubCheckState.Passing,
            AutoMergeEnabled: autoMerge,
            MergeReady: mergeReady,
            IsBehind: behind,
            HasConflicts: conflicts,
            MergeStateStatus: behind ? "BEHIND" : mergeReady ? "CLEAN" : "BLOCKED",
            PreferredMergeMethod: GitHubMergeMethod.Squash,
            UpdatedAt: updated ?? Noon.AddMinutes(-number))
        {
            // The open list and the read by number both name it (local ADR 0102).
            DefaultBranch = "main"
        };

    private static GitHubMergedPullRequest MergedPull(
        string repository,
        int number,
        bool mine = true,
        DateTimeOffset? merged = null) =>
        new(
            number,
            $"https://github.com/{repository}/pull/{number}",
            $"Pull request {number}",
            repository,
            HeadRefName: $"feature-{number}",
            BaseRefName: "main",
            AuthorLogin: mine ? "JSdotNet" : "someone-else",
            ViewerDidAuthor: mine,
            MergedAt: merged ?? Noon.AddHours(-number),
            MergedByLogin: $"merger-{number}");

    private static AgentSession Session(
        string id,
        string branch,
        DateTimeOffset lastActivity,
        string? repository = null,
        string? resolved = null) =>
        new(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: $"Title of {id}",
            WorkingFolder: @"D:\Repos\Backlog",
            Repository: repository,
            Branch: branch,
            StartedAt: lastActivity.AddHours(-1),
            LastActivityAt: lastActivity,
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local)
        {
            ResolvedRepository = resolved
        };

    /// <summary>
    /// Answers each repository's list from what the test said, records every act, and
    /// can be told to refuse the acts. Lists are replaceable between reads, which is
    /// how a test says what the re-read after an act finds.
    /// </summary>
    // Differs from StubGitHubClient: answers each repository's pull request lists and records every act.
    private sealed class StubClient : IGitHubClient
    {
        private readonly Dictionary<string, Func<IReadOnlyList<GitHubOpenPullRequest>>> _lists = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Func<IReadOnlyList<GitHubMergedPullRequest>>> _merged = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _truncated = new(StringComparer.OrdinalIgnoreCase);
        private string? _refusal;
        private int _firstReadSize;

        private readonly List<string> _acts = [];

        /// <summary>Every act, in order — a snapshot, because the pane starts its acts
        /// on the pool while a test's wait reads them on its own thread.</summary>
        public IReadOnlyList<string> Acts
        {
            get
            {
                lock (_acts) return [.. _acts];
            }
        }

        public List<string> Listed { get; } = [];

        public int ListCalls => Listed.Count;

        /// <summary>Every merged read, by repository. A repository the test said
        /// nothing merged about has merged nothing.</summary>
        public List<string> MergedListed { get; } = [];

        /// <summary>The repositories read after the opening read of every repository —
        /// what an act's re-read asked for.</summary>
        public IReadOnlyList<string> ListedAfterFirstRead => [.. Listed.Skip(_firstReadSize)];

        public bool Knows(string fullName) => _lists.ContainsKey(fullName);

        public StubClient Lists(string fullName, params GitHubOpenPullRequest[] pulls)
        {
            _lists[fullName] = () => pulls;
            return this;
        }

        private readonly Dictionary<string, int?> _required = new(StringComparer.Ordinal);

        /// <summary>The approvals a base branch's rules require, as the rules read answers
        /// them: a null value is a branch read with no rule. A branch not named is unread.</summary>
        public StubClient Requires(string branch, int? approvals)
        {
            _required[branch] = approvals;
            return this;
        }

        public Task<IReadOnlyDictionary<string, int?>> ReadRequiredApprovalsAsync(
            GitHubRepositoryRef repository,
            IReadOnlyCollection<string> branches,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, int?>>(
                branches.Where(_required.ContainsKey).ToDictionary(branch => branch, branch => _required[branch], StringComparer.Ordinal));

        private readonly Dictionary<string, List<GitHubOpenPullRequest>> _byNumber = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every pinned read, by repository and the numbers it asked for.</summary>
        public List<string> PinnedListed { get; } = [];

        /// <summary>What a read by number finds — merged and closed ones included, as
        /// the pinned read asks for any state.</summary>
        public StubClient Finds(params GitHubOpenPullRequest[] pulls)
        {
            foreach (var pull in pulls)
            {
                if (!_byNumber.TryGetValue(pull.RepositoryFullName, out var list)) _byNumber[pull.RepositoryFullName] = list = [];
                list.RemoveAll(known => known.Number == pull.Number);
                list.Add(pull);
            }

            return this;
        }

        /// <summary>When set, each pinned read waits on what it returns for the numbers
        /// asked — how a test lands two reads out of order.</summary>
        public Func<IReadOnlyCollection<int>, Task>? PinnedGate { get; set; }

        public async Task<IReadOnlyList<GitHubOpenPullRequest>> ListPullRequestsAsync(GitHubRepositoryRef repository, IReadOnlyCollection<int> numbers, CancellationToken cancellationToken = default)
        {
            lock (PinnedListed) PinnedListed.Add($"{repository.FullName} {string.Join(",", numbers.Order())}");

            var found = _byNumber.TryGetValue(repository.FullName, out var list) ? list : [];
            IReadOnlyList<GitHubOpenPullRequest> answer = [.. found.Where(pull => numbers.Contains(pull.Number))];

            if (PinnedGate is { } gate) await gate(numbers);

            return answer;
        }

        public StubClient Refuses(string fullName, string message)
        {
            _lists[fullName] = () => throw new GitHubException(message);
            return this;
        }

        public StubClient Merged(string fullName, params GitHubMergedPullRequest[] pulls)
        {
            _merged[fullName] = () => pulls;
            return this;
        }

        public StubClient RefusesMerged(string fullName, string message)
        {
            _merged[fullName] = () => throw new GitHubException(message);
            return this;
        }

        public StubClient Truncates(string fullName)
        {
            _truncated.Add(fullName);
            return this;
        }

        /// <summary>When set, every merged read waits on it — how a test sees the
        /// pane while the read is still out.</summary>
        public TaskCompletionSource? MergedGate { get; set; }

        public async Task<GitHubMergedPullRequestRead> ListMergedPullRequestsAsync(GitHubRepositoryRef repository, DateTimeOffset mergedSince, CancellationToken cancellationToken = default)
        {
            lock (MergedListed) MergedListed.Add(repository.FullName);

            // The answer is what GitHub held when the read was sent, so a read held at
            // the gate comes back with what was true before anything that happened
            // while it waited.
            var answer = new GitHubMergedPullRequestRead(
                _merged.TryGetValue(repository.FullName, out var list) ? list() : [],
                _truncated.Contains(repository.FullName));

            if (MergedGate is { } gate) await gate.Task;

            return answer;
        }

        /// <summary>When set, every act waits on it — how a test switches views while
        /// an act is still out.</summary>
        public TaskCompletionSource? ActGate { get; set; }

        public StubClient RefusesActs(string message)
        {
            _refusal = message;
            return this;
        }

        /// <summary>When set, every open-list read waits on it — how a test sees the pane
        /// before its first list has landed.</summary>
        public TaskCompletionSource? OpenListGate { get; set; }

        public async Task<IReadOnlyList<GitHubOpenPullRequest>> ListOpenPullRequestsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken = default)
        {
            lock (Listed)
            {
                Listed.Add(repository.FullName);
                if (_firstReadSize == 0 && Listed.Count == _lists.Count) _firstReadSize = Listed.Count;
            }

            if (OpenListGate is { } gate) await gate.Task;

            return _lists[repository.FullName]();
        }

        public Task UpdateBranchAsync(GitHubRepositoryRef repository, int number, string? expectedHeadSha, CancellationToken cancellationToken = default) =>
            Act($"update {repository.FullName}#{number} {expectedHeadSha}");

        public Task MarkReadyForReviewAsync(GitHubRepositoryRef repository, string pullRequestId, CancellationToken cancellationToken = default) =>
            Act($"ready {pullRequestId}");

        private readonly Dictionary<long, string> _refusedRuns = [];

        /// <summary>GitHub refuses to re-run this one workflow run and takes the rest.</summary>
        public StubClient RefusesRun(long workflowRunId, string message)
        {
            _refusedRuns[workflowRunId] = message;
            return this;
        }

        public async Task RerunFailedJobsAsync(GitHubRepositoryRef repository, long workflowRunId, CancellationToken cancellationToken = default)
        {
            await Act($"rerun {repository.FullName} run {workflowRunId}");
            if (_refusedRuns.TryGetValue(workflowRunId, out var message)) throw new GitHubException(message);
        }

        public Task MergePullRequestAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act($"merge {pullRequestId} {method}");

        public Task EnableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act($"auto-merge {pullRequestId} {method}");

        public Task DisableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, CancellationToken cancellationToken = default) =>
            Act($"cancel auto-merge {pullRequestId}");

        private async Task Act(string what)
        {
            lock (_acts) _acts.Add(what);

            if (ActGate is { } gate) await gate.Task;

            if (_refusal is not null) throw new GitHubException(_refusal);
        }

        public Task<GitHubIssue> CreateIssueAsync(GitHubRepositoryRef repository, string title, string? body, IEnumerable<string>? labels = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubIssueSnapshot> GetIssueAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubUploadedFile> UploadFileAsync(GitHubRepositoryRef repository, string path, string branch, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubCommittedFile> CommitFileAsync(GitHubRepositoryRef repository, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
