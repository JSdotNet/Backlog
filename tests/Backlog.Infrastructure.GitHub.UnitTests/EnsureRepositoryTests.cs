using Backlog.Infrastructure.GitHub;

using Microsoft.Extensions.Time.Testing;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// <see cref="GitHubSettingsStore.EnsureRepository"/>: making sure one repository is
/// configured without restating the whole list.
/// <para>
/// The web harness seeds its own checkout on every start, into a registry that is
/// the workspace's shared <c>repos.json</c> and travels to every paired device
/// (local ADR 0088 §6). The seed used to be <c>SetRepositories</c> with a list of one,
/// which replaced every other repository and its account binding, and a follow-up
/// loop that reset the folder choices of the one it kept. These tests hold the
/// upsert to the opposite contract: the other rows are not its business, and an
/// existing row gives up nothing but its clone directory.
/// </para>
/// </summary>
public sealed class EnsureRepositoryTests : IDisposable
{
    private const string Work = "j-schepers_innobv";

    private static readonly DateTimeOffset Morning = new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("ensure-repository-tests");

    private string WorkspaceRoot => _temp.Combine("workspace");

    private GitHubSettingsStore Store(TimeProvider? clock = null) =>
        new(_temp.Combine("local", "github.json"), () => WorkspaceRoot, clock);

    private string Clone(string name = "clone") => _temp.Combine(name);

    /// <summary>The seed exactly as the harness builds it.</summary>
    private GitHubRepositoryRef Seed(string? cloneDirectory = null) =>
        new("backlog", "JSdotNet", "Backlog")
        {
            CloneDirectory = cloneDirectory ?? Clone(),
            DevbookFolders = DevbookFolderSetting.Defaults()
        };

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// The defect itself: a start that seeds the checkout must leave every other
    /// configured repository exactly as somebody configured it — alias, hue and the
    /// account it is worked as — and must not record any of them as removed, which
    /// would travel to the other devices as a removal nobody made.
    /// </summary>
    [Fact]
    public void Ensuring_keeps_every_other_repository_with_its_binding_colour_and_alias()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([new GitHubAccount(Work)]).Value);
        Assert.IsType<Ok>(store.SetRepositories([new GitHubRepositoryRef("spec", "innovadis-dev", "spec-manager")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("spec", Work).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("spec", 4).Value);

        Assert.IsType<Ok>(store.EnsureRepository(Seed()).Value);

        // Read through a restart, so this is the file and not the list in memory.
        var reopened = Store();
        var spec = reopened.Current.Find("innovadis-dev/spec-manager");
        Assert.NotNull(spec);
        Assert.Equal("spec", spec.Alias);
        Assert.Equal(Work, spec.Account);
        Assert.Equal(4, spec.Colour);
        Assert.NotNull(reopened.Current.Find("JSdotNet/Backlog"));
        Assert.Empty(reopened.Current.Removals);
    }

    [Fact]
    public void Ensuring_an_absent_repository_adds_it_once()
    {
        var store = Store();

        Assert.IsType<Ok>(store.EnsureRepository(Seed()).Value);
        Assert.IsType<Ok>(store.EnsureRepository(Seed()).Value);
        Assert.IsType<Ok>(store.EnsureRepository(Seed() with { Alias = "other-alias" }).Value);

        var row = Assert.Single(Store().Current.Repositories);
        Assert.Equal("JSdotNet/Backlog", row.FullName);
        Assert.Equal("backlog", row.Alias);
        Assert.Equal(Clone(), row.CloneDirectory);
    }

    /// <summary>
    /// The alias the seed asks for may already be somebody else's: a different
    /// repository called <c>backlog</c>. That row is theirs and keeps its alias; the
    /// seed takes the compound <c>owner-name</c> form instead, the way a plan import
    /// registering beside a namesake does, so no two rows ever share an alias.
    /// </summary>
    [Fact]
    public void An_alias_another_repository_holds_is_left_to_it_and_the_seed_takes_a_free_one()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([new GitHubRepositoryRef("backlog", "x", "backlog") { CloneDirectory = Clone("theirs") }]).Value);

        Assert.IsType<Ok>(store.EnsureRepository(Seed()).Value);

        var reopened = Store();
        var theirs = reopened.Current.Find("x/backlog");
        Assert.NotNull(theirs);
        Assert.Equal("backlog", theirs.Alias);
        Assert.Equal(Clone("theirs"), theirs.CloneDirectory);

        var seeded = reopened.Current.Find("JSdotNet/Backlog");
        Assert.NotNull(seeded);
        Assert.Equal("jsdotnet-backlog", seeded.Alias);
        Assert.Equal(2, reopened.Current.Repositories.Select(r => r.Alias).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    /// The clone directory is this machine's half, so moving it is no new version
    /// of the shared registry: nothing is sent to the paired devices for it.
    /// </summary>
    [Fact]
    public void Moving_the_clone_directory_does_not_restamp_the_shared_registry()
    {
        var clock = new FakeTimeProvider(Morning);
        var store = Store(clock);
        Assert.IsType<Ok>(store.EnsureRepository(Seed(Clone("old"))).Value);
        var stamped = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;

        clock.Advance(TimeSpan.FromHours(1));
        var shared = 0;
        store.SharedDocumentChanged += () => shared++;

        Assert.IsType<Ok>(store.EnsureRepository(Seed(Clone("new"))).Value);

        Assert.Equal(Clone("new"), store.Current.Find("JSdotNet/Backlog")!.CloneDirectory);
        Assert.Equal(0, shared);
        Assert.Equal(stamped, store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt);
    }

    /// <summary>
    /// A row that is already there keeps everything decided about it. Only the clone
    /// directory follows the seed, because that is the one thing the seed knows
    /// better than the row: which checkout this harness is running from.
    /// </summary>
    [Fact]
    public void An_existing_row_keeps_its_choices_and_only_its_clone_directory_moves()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetAccounts([new GitHubAccount(Work)]).Value);
        Assert.IsType<Ok>(store.SetRepositories([new GitHubRepositoryRef("bl", "jsdotnet", "backlog") { CloneDirectory = Clone("old") }]).Value);
        Assert.IsType<Ok>(store.SetRepositoryAccount("bl", Work).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("bl", 2).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("bl", "release", useLocalFolder: true).Value);
        Assert.IsType<Ok>(store.SetDevbookFolder("bl", ".domain", enabled: false, path: "docs/domain").Value);

        Assert.IsType<Ok>(store.EnsureRepository(Seed(Clone("new"))).Value);

        var row = Assert.Single(Store().Current.Repositories);
        Assert.Equal("bl", row.Alias);
        Assert.Equal(Work, row.Account);
        Assert.Equal(2, row.Colour);
        Assert.Equal("release", row.DevbookBranch);
        Assert.True(row.UseLocalDevbookFolder);
        var domain = row.DevbookFolders.Single(f => f.Key == ".domain");
        Assert.False(domain.Enabled);
        Assert.Equal("docs/domain", domain.Path);
        Assert.Equal(Clone("new"), row.CloneDirectory);
    }

    /// <summary>
    /// A start that finds the checkout already seeded writes nothing: no new version
    /// of the registry, which a paired device would take as a change, and no
    /// <see cref="GitHubSettingsStore.Changed"/>, which every open screen reloads on.
    /// </summary>
    [Fact]
    public void An_unchanged_ensure_does_not_restamp_the_registry_or_announce_a_change()
    {
        var clock = new FakeTimeProvider(Morning);
        var store = Store(clock);
        Assert.IsType<Ok>(store.EnsureRepository(Seed()).Value);
        var stamped = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;

        clock.Advance(TimeSpan.FromHours(1));
        var restarted = Store(clock);
        var announced = 0;
        restarted.Changed += () => announced++;

        Assert.IsType<Ok>(restarted.EnsureRepository(Seed()).Value);

        Assert.Equal(0, announced);
        Assert.Equal(stamped, restarted.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt);
    }
}
