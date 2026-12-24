using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.GitHub;

namespace Backlog.Modules.Sessions.UnitTests.GitHub;

/// <summary>
/// The registered clones listed for the images a notification may carry (local ADR 0039 §8):
/// every repository with a clone folder on this machine, read off Settings as it stands now, so
/// a clone registered while the app runs counts at the next call.
/// </summary>
public sealed class SettingsSessionRepositoryResolverTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("settings-session-repository-resolver-tests");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Lists_every_repository_with_a_clone_folder_and_skips_the_rest()
    {
        var settings = new GitHubSettingsStore(_temp.Combine("github.json"));
        Assert.IsType<Ok>(settings.SetRepositories(
        [
            new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog") { CloneDirectory = @"D:\Repos\Backlog" },
            new GitHubRepositoryRef("fincent", "innovadis-dev", "Fincent"),
        ]).Value);
        IRegisteredClones clones = new SettingsSessionRepositoryResolver(settings);

        Assert.Equal([new RegisteredClone("JSdotNet/Backlog", @"D:\Repos\Backlog")], clones.List());
    }

    [Fact]
    public void A_clone_registered_after_construction_is_listed_at_the_next_call()
    {
        var settings = new GitHubSettingsStore(_temp.Combine("github.json"));
        IRegisteredClones clones = new SettingsSessionRepositoryResolver(settings);
        Assert.Empty(clones.List());

        Assert.IsType<Ok>(settings.SetRepositories(
            [new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog") { CloneDirectory = @"D:\Repos\Backlog" }]).Value);

        Assert.Single(clones.List());
    }
}
