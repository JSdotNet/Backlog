using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.GitHub;

namespace Backlog.Modules.Repositories.UnitTests.GitHub;

/// <summary>
/// What the pull requests pane reads through Repositories' ports rather than the GitHub
/// adapter (local ADR 0085 §5): the pins file, and the window the merged view reads over.
/// </summary>
public sealed class PullRequestPaneSourcesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-pull-request-pane-sources");

    [Fact]
    public void The_merged_window_and_cap_the_pane_names_are_the_ones_the_client_reads()
    {
        Assert.Equal(GitHubIntegration.RecentlyMergedWindow, PullRequestWindows.RecentlyMerged);
        Assert.Equal(GitHubClient.MergedPageSize * GitHubClient.MergedPageCap, PullRequestWindows.MergedReadCap);
    }

    [Fact]
    public void A_pin_made_through_the_port_is_kept_in_the_pins_file_and_raises_changed()
    {
        var path = _temp.Combine("pull-request-pins.json");
        IPullRequestPins pins = new GitHubPullRequestPins(new PullRequestPinsStore(path));
        var changes = 0;
        pins.Changed += () => changes++;

        pins.Pin("JSdotNet/Backlog", 582);

        Assert.True(pins.IsPinned("JSdotNet/Backlog", 582));
        Assert.Equal(1, changes);
        var kept = Assert.Single(new GitHubPullRequestPins(new PullRequestPinsStore(path)).Pins);
        Assert.Equal(("JSdotNet/Backlog", 582), (kept.RepositoryFullName, kept.Number));

        pins.Unpin("JSdotNet/Backlog", 582);

        Assert.Empty(pins.Pins);
    }

    public void Dispose() => _temp.Dispose();
}
