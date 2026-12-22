using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;


namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The names <see cref="RecordDigest"/> and <see cref="ListDigest"/> publish, and the checks both
/// make. A project manager's grant reaches both for its own repository alone (local ADR 0094 §16).
/// </summary>
public static class DigestTools
{
    internal const string RecordDigest = global::Backlog.Modules.Sessions.RecordDigest.Tool.Name;
    internal const string ListDigest = global::Backlog.Modules.Sessions.ListDigest.Tool.Name;

    private const int MaxText = 2000;

    internal static IProjectManagerDigest Store(IProjectManagerDigest? digest) =>
        digest ?? throw Refused("digest.unavailable", "This host keeps no project manager digest.");

    internal static string RepositoryOrRefuse(string? repository)
    {
        var trimmed = repository?.Trim() ?? string.Empty;
        var parts = trimmed.Split('/');

        return parts.Length == 2 && parts.All(part => part.Length > 0 && !part.Any(char.IsWhiteSpace))
            ? trimmed
            : throw Refused("digest.repository", $"repository must be owner/name, not '{repository}'.");
    }

    internal static string TextOrRefuse(string? text, string name)
    {
        var trimmed = text?.Trim() ?? string.Empty;

        if (trimmed.Length == 0) throw Refused("digest.text", $"{name} is required.");
        if (trimmed.Length > MaxText) throw Refused("digest.text", $"{name} is at most {MaxText} characters.");

        return trimmed;
    }

    internal static DateTimeOffset InstantOrRefuse(string since) =>
        DateTimeOffset.TryParse(since.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at
            : throw Refused("digest.since", $"since must be an ISO 8601 instant, not '{since}'.");

    internal static Exception Refused(string code, string message) => McpFailure.From(Error.Validation(code, message));
}

/// <summary>What <c>list_digest</c> answered.</summary>
/// <param name="Repository">The repository it was narrowed to, or null for every one.</param>
/// <param name="From">The first instant read.</param>
/// <param name="Until">The instant read up to, not included.</param>
/// <param name="Entries">The lines, oldest first.</param>
/// <param name="MergeOrder">The merge order the newest verdict listed carried, or null.</param>
public sealed record DigestPayload(
    string? Repository,
    DateTimeOffset From,
    DateTimeOffset Until,
    IReadOnlyList<DigestEntryPayload> Entries,
    IReadOnlyList<int>? MergeOrder);

/// <summary>One digest line on the wire.</summary>
/// <param name="Id">The line's id.</param>
/// <param name="Repository">The project manager's repository.</param>
/// <param name="Kind">Its kind, as <see cref="ProjectManagers.WireName"/> spells it.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Subject">What it was about.</param>
/// <param name="Decision">What it did.</param>
/// <param name="Note">What settled it, or null.</param>
/// <param name="PullRequest">A verdict's pull request, else null.</param>
/// <param name="Head">A verdict's head commit, else null.</param>
/// <param name="MergeOrder">A verdict's merge order, else null.</param>
public sealed record DigestEntryPayload(
    Guid Id,
    string Repository,
    string Kind,
    DateTimeOffset At,
    string Subject,
    string Decision,
    string? Note,
    int? PullRequest,
    string? Head,
    IReadOnlyList<int>? MergeOrder)
{
    /// <summary><paramref name="entry"/> on the wire.</summary>
    public static DigestEntryPayload From(ProjectManagerDigestEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new DigestEntryPayload(
            entry.Id,
            entry.Repository,
            ProjectManagers.WireName(entry.Kind),
            entry.At,
            entry.Subject,
            entry.Decision,
            entry.Note,
            entry.PullRequest,
            entry.Head,
            entry.MergeOrder);
    }
}
