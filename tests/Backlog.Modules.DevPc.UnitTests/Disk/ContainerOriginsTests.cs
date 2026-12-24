using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.Disk;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// What a stopped container is traced to (.devbook/domain/dev-pc-management/features.md#containers-by-repository):
/// only what the containers say themselves, and nothing when that is nothing or contradicts itself.
/// </summary>
public sealed class ContainerOriginsTests
{
    private const string Working = "com.docker.compose.project.working_dir";
    private const string Project = "com.docker.compose.project";
    private const string Backlog = @"D:\Repos\Backlog";
    private const string Fincent = @"D:\Repos\Fincent";

    [Theory]
    [InlineData("backlog.worktree")]
    [InlineData("devcontainer.local_folder")]
    [InlineData(Working)]
    public void A_folder_label_names_the_repository_the_folder_is_in(string label) =>
        Assert.Equal(
            new ContainerOrigin(ContainerOriginKind.Repository, "Backlog", Backlog),
            Trace(Container("a", labels: [(label, Backlog + @"\wt\one")]))["a"]);

    [Theory]
    [InlineData("aspire-persistent-network-594ab418-Backlog.Aspire", "Backlog.Aspire")]
    [InlineData("aspire-session-network-eaccrjbf-Lets-BBQ", "Lets-BBQ")]
    [InlineData("aspire-persistent-network-0f69fd39-AppHost", null)]
    [InlineData("aspire-persistent-network-0f69fd39-Aspire.AppHost", null)]
    [InlineData("bridge", null)]
    [InlineData("my-aspire-network", null)]
    public void An_aspire_network_names_its_application_unless_the_name_is_generic(string network, string? application) =>
        Assert.Equal(application, ContainerOrigins.ApplicationOf(network));

    [Fact]
    public void Containers_that_cannot_be_traced_are_a_group_of_their_own()
    {
        var origins = Trace(
            Container("bare"),
            Container("mounts", binds: [Fincent]),
            Container("generic", networks: ["aspire-persistent-network-0f69fd39-AppHost"]),
            Container("backlog", labels: [("backlog.worktree", Backlog)]));

        Assert.Equal(ContainerOrigin.Unknown, origins["bare"]);
        Assert.Equal(ContainerOrigin.Unknown, origins["mounts"]);
        Assert.Equal(ContainerOrigin.Unknown, origins["generic"]);
        Assert.Equal("Backlog", origins["backlog"].Name);
    }

    [Fact]
    public void A_compose_project_whose_mounts_are_all_in_one_repository_is_that_repositorys()
    {
        var origins = Trace(
            Container("keycloak", [(Project, "fincent-s1")], binds: [Fincent + @"\src\themes", @"C:\elsewhere\Caddyfile"]),
            Container("camunda", [(Project, "fincent-s1")]));

        Assert.All(origins.Values, origin => Assert.Equal(new ContainerOrigin(ContainerOriginKind.Repository, "Fincent", Fincent), origin));
    }

    [Fact]
    public void A_compose_project_with_mounts_in_two_repositories_keeps_its_own_name()
    {
        var origins = Trace(
            Container("a", [(Project, "tools")], binds: [Fincent]),
            Container("b", [(Project, "tools")], binds: [Backlog]));

        Assert.All(origins.Values, origin => Assert.Equal(new ContainerOrigin(ContainerOriginKind.ComposeProject, "tools"), origin));
    }

    [Fact]
    public void A_container_of_the_same_aspire_network_shares_the_folder_and_one_of_another_does_not()
    {
        var origins = Trace(
            Container("cosmos", [("backlog.worktree", Backlog)], ["aspire-persistent-network-594ab418-Backlog.Aspire"]),
            Container("storage", networks: ["aspire-persistent-network-594ab418-Backlog.Aspire"]),
            Container("other", networks: ["aspire-persistent-network-8e8d691c-Backlog.Aspire"]));

        Assert.Equal(ContainerOriginKind.Repository, origins["storage"].Kind);
        Assert.Equal(new ContainerOrigin(ContainerOriginKind.AspireApplication, "Backlog.Aspire"), origins["other"]);
    }

    [Fact]
    public void Two_networks_of_different_repositories_name_neither()
    {
        var origins = Trace(
            Container("one", [("backlog.worktree", Backlog)], ["aspire-persistent-network-11111111-One"]),
            Container("two", [("backlog.worktree", Fincent)], ["aspire-persistent-network-22222222-Two"]),
            Container("both", networks: ["aspire-persistent-network-11111111-One", "aspire-persistent-network-22222222-Two"], binds: [Backlog]));

        Assert.Equal(ContainerOrigin.Unknown, origins["both"]);
    }

    [Fact]
    public void The_home_folder_is_never_the_repository()
    {
        using var temp = new TemporaryDirectory("devpcs-home");
        Directory.CreateDirectory(temp.Combine(".git"));

        Assert.Equal(temp.Path, GitFolder.RepositoryOf(temp.Combine("gone"), home: temp.Combine("elsewhere")));
        Assert.Null(GitFolder.RepositoryOf(temp.Combine("gone"), home: temp.Path));
    }

    [Fact]
    public void A_container_whose_own_folder_is_gone_takes_no_folder_from_a_project_of_the_same_name()
    {
        var origins = Trace(
            Container("here", [(Project, "docker"), (Working, Backlog)]),
            Container("gone", [(Project, "docker"), (Working, @"E:\gone")]));

        Assert.Equal("Backlog", origins["here"].Name);
        Assert.Equal(new ContainerOrigin(ContainerOriginKind.ComposeProject, "docker"), origins["gone"]);
    }

    [Fact]
    public void A_folder_a_worktree_and_a_worktree_that_is_gone_are_in_their_repository()
    {
        using var temp = new TemporaryDirectory("devpcs-git-folder");
        var repository = temp.Combine("repos", "app");
        var linked = temp.Combine("wt", "one");
        var submodule = Path.Combine(repository, "lib");
        Directory.CreateDirectory(Path.Combine(repository, ".git", "worktrees", "one"));
        Directory.CreateDirectory(Path.Combine(linked, "src"));
        Directory.CreateDirectory(submodule);
        File.WriteAllText(Path.Combine(linked, ".git"), $"gitdir: {repository.Replace('\\', '/')}/.git/worktrees/one\n");
        File.WriteAllText(Path.Combine(submodule, ".git"), "gitdir: ../.git/modules/lib\n");

        Assert.Equal(repository, GitFolder.RepositoryOf(repository));
        Assert.Equal(repository, GitFolder.RepositoryOf(Path.Combine(linked, "src")));
        Assert.Equal(repository, GitFolder.RepositoryOf(Path.Combine(repository, ".claude", "worktrees", "gone", "src")));
        Assert.Equal(submodule, GitFolder.RepositoryOf(submodule));
    }

    [Theory]
    [InlineData("src/docker")]
    [InlineData(@"\\wsl$\Ubuntu\home\me\app")]
    [InlineData("")]
    public void A_path_that_is_not_one_of_this_pc_is_in_no_repository(string path) =>
        Assert.Null(GitFolder.RepositoryOf(path));

    private static IReadOnlyDictionary<string, ContainerOrigin> Trace(params ContainerEvidence[] containers) =>
        ContainerOrigins.Trace(containers, path => new[] { Backlog, Fincent }.FirstOrDefault(repository => path.StartsWith(repository, StringComparison.OrdinalIgnoreCase)));

    private static ContainerEvidence Container(string id, (string Name, string Value)[]? labels = null, string[]? networks = null, string[]? binds = null) =>
        new(id, (labels ?? []).ToDictionary(label => label.Name, label => label.Value), networks ?? [], binds ?? []);
}
