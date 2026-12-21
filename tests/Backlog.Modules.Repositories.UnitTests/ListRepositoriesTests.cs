using System.Text.Json;

using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.GitHub;

namespace Backlog.Modules.Repositories.UnitTests;

/// <summary>
/// <c>list_repositories</c> (local ADR 0093 §11): each configured repository's owner/name, alias,
/// clone folder and archived flag, in the registry's order — and never a token or an account,
/// which the herdr mods grant that reads it must not see.
/// </summary>
public sealed class ListRepositoriesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-list-repositories-tests");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Each_repository_is_answered_in_registry_order_with_its_clone_folder_and_archived_flag()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", @"D:\Repos\Backlog").Value);
        Assert.IsType<Ok>(settings.SetRepositoryArchived("almanac", archived: true).Value);

        var answer = await ListAsync(settings);

        Assert.Equal(
            [
                new ListRepositories.Repository("JSdotNet/Backlog", "backlog", @"D:\Repos\Backlog", Archived: false),
                new ListRepositories.Repository("JSdotNet/Almanac", "almanac", CloneDirectory: null, Archived: true),
                new ListRepositories.Repository("JSdotNet/Zebra", "zebra", CloneDirectory: null, Archived: false),
            ],
            answer.Repositories);
    }

    [Fact]
    public async Task No_repository_configured_answers_an_empty_list()
    {
        var settings = new GitHubSettingsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "github.json"));

        Assert.Empty((await ListAsync(settings)).Repositories);
    }

    [Fact]
    public async Task The_payload_never_carries_a_token_or_an_account()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetRepositoryToken("backlog", "ghp_secret").Value);

        var json = JsonSerializer.Serialize(
            await ListAsync(settings),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.DoesNotContain("ghp_secret", json, StringComparison.Ordinal);
        var row = JsonElement.Parse(json).GetProperty("repositories")[0];
        Assert.Equal(
            ["fullName", "alias", "cloneDirectory", "archived"],
            row.EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account", json, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What the tool answers: its handler over the registry's read port.</summary>
    private static Task<ListRepositories.Response> ListAsync(GitHubSettingsStore settings) =>
        new ListRepositories.Tool(new ListRepositories.Handler(new GitHubRepositoryReads(settings)))
            .ListRepositoriesAsync(TestContext.Current.CancellationToken);

    private GitHubSettingsStore Settings()
    {
        var settings = new GitHubSettingsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "github.json"));
        Assert.IsType<Ok>(settings.SetRepositories(
        [
            new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog"),
            new GitHubRepositoryRef("almanac", "JSdotNet", "Almanac"),
            new GitHubRepositoryRef("zebra", "JSdotNet", "Zebra"),
        ]).Value);
        return settings;
    }
}
