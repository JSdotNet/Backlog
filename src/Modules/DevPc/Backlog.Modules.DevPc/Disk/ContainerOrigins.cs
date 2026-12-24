using System.Text.RegularExpressions;
using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Disk;

/// <summary>What a container says about where it comes from.</summary>
/// <param name="Id">Docker's full id.</param>
/// <param name="Labels">Its labels.</param>
/// <param name="Networks">The names of its networks.</param>
/// <param name="BindSources">The folders and files of this PC it mounts.</param>
internal sealed record ContainerEvidence(
    string Id,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<string> Networks,
    IReadOnlyList<string> BindSources);

/// <summary>Traces containers to what created them.</summary>
/// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-container-is-never-traced-by-a-guess</remarks>
internal static partial class ContainerOrigins
{
    private const string ComposeProject = "com.docker.compose.project";

    /// <summary>The labels that hold the folder a container was started from, the most specific first.</summary>
    private static readonly string[] FolderLabels = ["backlog.worktree", "devcontainer.local_folder", "com.docker.compose.project.working_dir"];

    /// <summary>What an AppHost project is called when nobody named it, which says nothing about the repository.</summary>
    private static readonly HashSet<string> GenericApplications = new(StringComparer.OrdinalIgnoreCase) { "AppHost", "Aspire", "Aspire.AppHost", "Host" };

    /// <summary>The origin of each container, by id.</summary>
    /// <param name="containers">The containers read together; those of one Compose project or Aspire network share their folders.</param>
    /// <param name="repositoryOf">The main folder of the repository a path is in; null when it is in none.</param>
    public static IReadOnlyDictionary<string, ContainerOrigin> Trace(IReadOnlyList<ContainerEvidence> containers, Func<string, string?> repositoryOf)
    {
        var labelled = containers.ToDictionary(container => container.Id, container => LabelledRepository(container, repositoryOf));
        var mounted = containers.ToDictionary(container => container.Id, container => Repositories(container.BindSources, repositoryOf));

        // The containers of one Compose project, or of one Aspire network, whose name holds a hash of its AppHost, were started together.
        var units = containers
            .SelectMany(container => UnitsOf(container).Select(unit => (Unit: unit, container.Id)))
            .ToLookup(pair => pair.Unit, pair => pair.Id, StringComparer.Ordinal);

        return containers.ToDictionary(container => container.Id, Origin);

        ContainerOrigin Origin(ContainerEvidence container)
        {
            if (labelled[container.Id] is { } own) return Repository(own);

            var together = UnitsOf(container).SelectMany(unit => units[unit]).Distinct().ToList();
            var labels = together.Select(id => labelled[id]).OfType<string>().ToList();

            // Labels that disagree are not settled by a mount, which says less.
            if (Only(labels.Count > 0 ? labels : together.SelectMany(id => mounted[id])) is { } shared) return Repository(shared);

            if (Label(container, ComposeProject) is { } project) return new ContainerOrigin(ContainerOriginKind.ComposeProject, project);

            return Only(container.Networks.Select(ApplicationOf).OfType<string>()) is { } application
                ? new ContainerOrigin(ContainerOriginKind.AspireApplication, application)
                : ContainerOrigin.Unknown;
        }
    }

    /// <summary>The application in an Aspire network's name; null for another network or a generic application.</summary>
    internal static string? ApplicationOf(string network) =>
        AspireNetwork().Match(network) is { Success: true } match && !GenericApplications.Contains(match.Groups["app"].Value)
            ? match.Groups["app"].Value
            : null;

    private static ContainerOrigin Repository(string path) =>
        new(ContainerOriginKind.Repository, Path.GetFileName(path) is { Length: > 0 } name ? name : path, path);

    private static string? LabelledRepository(ContainerEvidence container, Func<string, string?> repositoryOf) =>
        FolderLabels.Select(label => Label(container, label) is { } folder ? repositoryOf(folder) : null).FirstOrDefault(repository => repository is not null);

    private static List<string> Repositories(IEnumerable<string> paths, Func<string, string?> repositoryOf) =>
        [.. paths.Select(repositoryOf).OfType<string>()];

    private static IEnumerable<string> UnitsOf(ContainerEvidence container)
    {
        // Two folders can use one project name, so a container that names a folder of its own takes no other's.
        if (Label(container, ComposeProject) is { } project && FolderLabels.All(label => Label(container, label) is null)) yield return $"compose:{project}";

        foreach (var network in container.Networks.Where(network => AspireNetwork().IsMatch(network)))
        {
            yield return $"network:{network}";
        }
    }

    private static string? Label(ContainerEvidence container, string name) =>
        container.Labels.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>The one value all of them agree on; null when there is none or they differ.</summary>
    private static string? Only(IEnumerable<string> values) =>
        values.Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList() is [var only] ? only : null;

    [GeneratedRegex("^aspire-(?:persistent|session)-network-[0-9a-z]{8}-(?<app>.+)$")]
    private static partial Regex AspireNetwork();
}
