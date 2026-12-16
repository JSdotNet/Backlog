using JSdotNet.Domain.Rules;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// How a repository's evidence source — <see cref="GitHubRepositoryRef.EvidenceRef"/>
/// and <see cref="GitHubRepositoryRef.EvidencePrefix"/> — is spelled when it is stored.
/// <para>
/// The ref keeps the difference between unset (null: devbook's default ref) and empty
/// (the source turned off), because both are answers a person gave. The prefix has no
/// such difference: empty and unset both read the whole ref, so empty is stored as
/// null.
/// </para>
/// </summary>
public static class EvidenceSourceSetting
{
    private static readonly char[] RefusedInRef = [' ', '\t', '~', '^', ':', '?', '*', '[', '\\'];

    /// <summary>
    /// A repository's evidence branch never holds a name git would not take — a space, a
    /// leading dash, a <c>..</c> — and its evidence folder never climbs out of that branch
    /// (<c>.devbook/domain/repositories/domain.invariants.md</c>, local ADR 0079). Asked of the
    /// trimmed ref by <see cref="TryCleanRef"/> and of the trimmed folder by
    /// <see cref="TryCleanPrefix"/>, so <see cref="GitHubSettingsStore.SetEvidenceSource"/>
    /// saves nothing it refuses. A part left null is not judged.
    /// </summary>
    public static readonly Guard<(string? Ref, string? Prefix)> EvidenceSourceIsOneGitWouldTake =
        Rule.Guard<(string? Ref, string? Prefix)>(
            "repositories.repository-registry.evidence-source-is-one-git-would-take",
            source => (source.Ref is null || IsRefGitWouldTake(source.Ref)) && (source.Prefix is null || IsFolderInsideTheRef(source.Prefix)),
            source => source.Ref is not null && !IsRefGitWouldTake(source.Ref)
                ? $"'{source.Ref}' is not a branch name git would take."
                : $"'{source.Prefix}' is not a folder inside the evidence ref.");

    /// <summary>The ref as stored, or a reason it is refused. Null stays null, blank
    /// becomes empty, anything else is trimmed and must be a ref git would take.</summary>
    public static bool TryCleanRef(string? evidenceRef, out string? cleaned, out string? refusal)
    {
        cleaned = null;
        refusal = null;
        if (evidenceRef is null) return true;

        var trimmed = evidenceRef.Trim();
        if (trimmed.Length > 0 && EvidenceSourceIsOneGitWouldTake.Enforce((trimmed, null)) is Failure { Error: var refused })
        {
            refusal = refused.Message;
            return false;
        }

        cleaned = trimmed;
        return true;
    }

    /// <summary>The prefix as stored — a <c>/</c>-separated folder inside the ref with no
    /// slash at either end, or null for the whole ref — or a reason it is refused.</summary>
    public static bool TryCleanPrefix(string? prefix, out string? cleaned, out string? refusal)
    {
        cleaned = null;
        refusal = null;

        var trimmed = (prefix ?? string.Empty).Trim().Replace('\\', '/').Trim('/');
        if (trimmed.Length == 0) return true;

        if (EvidenceSourceIsOneGitWouldTake.Enforce((null, trimmed)) is Failure { Error: var refused })
        {
            refusal = refused.Message;
            return false;
        }

        cleaned = trimmed;
        return true;
    }

    /// <summary>Whether git would take <paramref name="trimmed"/> as a branch name.</summary>
    private static bool IsRefGitWouldTake(string trimmed) =>
        trimmed.IndexOfAny(RefusedInRef) < 0
        && !trimmed.StartsWith('-')
        && !trimmed.StartsWith('/')
        && !trimmed.EndsWith('/')
        && !trimmed.Contains("..", StringComparison.Ordinal)
        && !trimmed.Contains("//", StringComparison.Ordinal);

    /// <summary>Whether <paramref name="trimmed"/> is a folder inside the ref: no empty,
    /// <c>.</c> or <c>..</c> segment.</summary>
    private static bool IsFolderInsideTheRef(string trimmed) =>
        !trimmed.Split('/').Any(segment => segment is "" or "." or "..");

    /// <summary>The ref as read from a stored row: one this build would refuse reads as
    /// unset, so a hand-edited registry falls back to the default.</summary>
    public static string? ReadRef(string? evidenceRef) =>
        TryCleanRef(evidenceRef, out var cleaned, out _) ? cleaned : null;

    /// <summary>The prefix as read from a stored row: one this build would refuse reads
    /// as unset.</summary>
    public static string? ReadPrefix(string? prefix) =>
        TryCleanPrefix(prefix, out var cleaned, out _) ? cleaned : null;
}
