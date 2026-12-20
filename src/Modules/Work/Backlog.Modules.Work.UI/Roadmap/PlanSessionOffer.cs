using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// Whether a roadmap item offers its plan's queue icon, and where the session would start;
/// only a stored item with a tag offers it, disabled with the reason when no clone folder serves.
/// </summary>
/// <remarks>Feature: .devbook/domain/sessions/features.md#start-a-session-from-an-entry (local ADR 0094 §2)</remarks>
/// <param name="Tag">The plan's tag, without its sigil.</param>
/// <param name="Repository">The first repository the item names that has a clone folder on
/// this machine, as <c>owner/name</c>, or null when none has.</param>
/// <param name="CloneFolder">That repository's clone folder.</param>
/// <param name="DisabledReason">Why the action cannot be taken, or null when it can.</param>
public sealed record PlanSessionOffer(string Tag, string? Repository, string? CloneFolder, string? DisabledReason)
{
    /// <summary>The reason given when the item names no repository.</summary>
    public const string NoRepository = "This plan names no repository, so there is no clone folder to start a session in.";

    /// <summary>Whether the action can be taken.</summary>
    public bool IsEnabled => DisabledReason is null;

    /// <summary>The offer for <paramref name="item"/>, or null when it offers none.</summary>
    /// <param name="item">The item, or null while new work is being planned.</param>
    /// <param name="resolve">Finds a configured repository by the alias the item
    /// stores, or null when it is not configured.</param>
    public static PlanSessionOffer? For(RoadmapItemDto? item, Func<string, GitHubRepositoryRef?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);

        if (item is null || string.IsNullOrWhiteSpace(item.Tag)) return null;

        var tag = item.Tag.Trim().TrimStart('+', '#').Trim();
        if (tag.Length == 0) return null;

        var repositories = item.RepositoryAliases
            .Select(resolve)
            .OfType<GitHubRepositoryRef>()
            .Where(repository => !repository.Archived)
            .DistinctBy(repository => repository.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (repositories.Count == 0) return new PlanSessionOffer(tag, null, null, NoRepository);

        if (repositories.FirstOrDefault(repository => !string.IsNullOrWhiteSpace(repository.CloneDirectory)) is { } ready)
        {
            return new PlanSessionOffer(tag, ready.FullName, ready.CloneDirectory, null);
        }

        var named = repositories.Count == 1
            ? repositories[0].FullName
            : string.Join(", ", repositories.Take(repositories.Count - 1).Select(repository => repository.FullName))
              + " or " + repositories[^1].FullName;

        return new PlanSessionOffer(
            tag,
            null,
            null,
            $"No clone folder is set for {named}. Set one in Settings › Repositories to start a session there.");
    }
}
