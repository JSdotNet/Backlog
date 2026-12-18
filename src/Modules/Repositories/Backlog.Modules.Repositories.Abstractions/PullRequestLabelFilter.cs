namespace Backlog.Modules.Repositories.Abstractions;

/// <summary>
/// A repository's pull request label filter, applied to one pull request: any of the filter's
/// labels lets it through, compared whole and without regard to case, as GitHub compares label
/// names. No filter lets everything through, and a pinned pull request is never filtered out.
/// </summary>
/// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-a-label-filter-lets-through-only-its-labels</remarks>
public static class PullRequestLabelFilter
{
    public static bool Passes(IReadOnlyCollection<string> labels, IReadOnlyCollection<string> filter, bool pinned)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(filter);

        if (pinned || filter.Count == 0) return true;

        return labels.Any(label => filter.Contains(label, StringComparer.OrdinalIgnoreCase));
    }
}
