using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Extensions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.UnitTests.GitHub;

/// <summary>What a repository picker reads through <see cref="IShownRepositories"/>, over a real
/// settings file and the device's Show archived.</summary>
public sealed class GitHubShownRepositoriesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-shown-repositories");
    private readonly ShowArchivedRepositories _showArchived = new(null);

    [Fact]
    public void The_shown_repositories_keep_the_registrys_order()
    {
        var shown = Over(Settings("web = JSdotNet/Web", "backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs"));

        Assert.Equal(
            [new("web", "JSdotNet/Web"), new("backlog", "JSdotNet/Backlog"), new ShownRepository("docs", "JSdotNet/Docs")],
            shown.Shown);
    }

    [Theory]
    [InlineData(false, "web,docs")]
    [InlineData(true, "web,backlog,docs")]
    public void An_archived_repository_is_shown_only_while_show_archived_is_on(bool showArchived, string expected)
    {
        var settings = Settings("web = JSdotNet/Web", "backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        _showArchived.SetShown(showArchived);

        Assert.Equal(expected, string.Join(',', Over(settings).Shown.Select(repository => repository.Alias)));
    }

    [Theory]
    [InlineData("backlog", "backlog")]
    [InlineData("JSdotNet/Backlog", "backlog")]
    [InlineData("jsdotnet/backlog", "backlog")]
    [InlineData("JSdotNet/Handbook", "docs")]
    [InlineData("site", "web")]
    [InlineData("old", "old")]
    [InlineData("elsewhere", null)]
    [InlineData("JSdotNet/Elsewhere", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_name_resolves_to_the_alias_of_the_repository_it_refers_to(string? name, string? expected)
    {
        var settings = Settings("backlog = JSdotNet/Backlog", "docs = JSdotNet/Handbook", "site = JSdotNet/Web", "old = JSdotNet/Old");
        Assert.IsType<Ok>(settings.RenameRepository("docs", "JSdotNet/Docs", out _).Value);
        Assert.IsType<Ok>(settings.SetRepositories(settings.Current.Repositories
            .Select(repository => repository.Alias == "site" ? repository with { Alias = "web" } : repository)).Value);
        Assert.IsType<Ok>(settings.SetRepositoryArchived("old", archived: true).Value);

        Assert.Equal(expected, Over(settings).AliasOf(name));
    }

    [Fact]
    public void A_registry_with_no_repository_is_readable_and_not_configured()
    {
        var shown = Over(Settings());

        Assert.Empty(shown.Shown);
        Assert.False(shown.IsConfigured);
        Assert.True(shown.IsReadable);
    }

    [Fact]
    public void A_registry_that_cannot_be_read_says_so()
    {
        Directory.CreateDirectory(_temp.Combine(GitHubSettingsStore.RegistryFolderName));
        File.WriteAllText(_temp.Combine(GitHubSettingsStore.RegistryFolderName, GitHubSettingsStore.RegistryFileName), "{ not json");

        var shown = Over(new GitHubSettingsStore(_temp.Combine("github.json")));

        Assert.Empty(shown.Shown);
        Assert.False(shown.IsReadable);
    }

    [Fact]
    public void A_registry_whose_shown_repositories_are_hidden_is_still_configured()
    {
        var settings = Settings("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        Assert.IsType<Ok>(settings.SetRepositoryArchived("docs", archived: true).Value);

        Assert.True(Over(settings).IsConfigured);
    }

    [Fact]
    public void A_changed_registry_and_a_changed_show_archived_are_both_announced()
    {
        var settings = Settings("backlog = JSdotNet/Backlog");
        var shown = Over(settings);
        var changes = 0;
        shown.Changed += () => changes++;

        settings.Reload();
        Assert.Equal(1, changes);

        _showArchived.SetShown(true);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void A_listener_that_left_hears_neither_change()
    {
        var settings = Settings("backlog = JSdotNet/Backlog");
        var shown = Over(settings);
        var changes = 0;
        void Count() => changes++;
        shown.Changed += Count;
        settings.Reload();
        shown.Changed -= Count;

        settings.Reload();
        _showArchived.SetShown(true);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void A_host_without_show_archived_shows_the_active_repositories()
    {
        var settings = Settings("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        Assert.IsType<Ok>(settings.SetRepositoryArchived("docs", archived: true).Value);
        using var provider = new ServiceCollection().AddSingleton(settings).AddRepositoriesAdapters().BuildServiceProvider();

        Assert.Equal("backlog", Assert.Single(provider.GetRequiredService<IShownRepositories>().Shown).Alias);
    }

    public void Dispose()
    {
        _showArchived.Dispose();
        _temp.Dispose();
    }

    /// <summary>The contract as the adapters compose it for a host.</summary>
    private IShownRepositories Over(GitHubSettingsStore settings) =>
        new ServiceCollection()
            .AddSingleton(settings)
            .AddSingleton<IShowArchivedRepositories>(_showArchived)
            .AddRepositoriesAdapters()
            .BuildServiceProvider()
            .GetRequiredService<IShownRepositories>();

    private GitHubSettingsStore Settings(params string[] repositories)
    {
        var settings = new GitHubSettingsStore(_temp.Combine("github.json"));
        var (parsed, errors) = GitHubSettings.ParseText(string.Join('\n', repositories));
        Assert.Empty(errors);
        if (parsed.Count > 0) Assert.IsType<Ok>(settings.SetRepositories(parsed).Value);
        return settings;
    }
}
