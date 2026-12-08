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

    /// <summary>The ref as stored, or a reason it is refused. Null stays null, blank
    /// becomes empty, anything else is trimmed and must be a ref git would take.</summary>
    public static bool TryCleanRef(string? evidenceRef, out string? cleaned, out string? refusal)
    {
        cleaned = null;
        refusal = null;
        if (evidenceRef is null) return true;

        var trimmed = evidenceRef.Trim();
        if (trimmed.Length > 0
            && (trimmed.IndexOfAny(RefusedInRef) >= 0
                || trimmed.StartsWith('-')
                || trimmed.StartsWith('/')
                || trimmed.EndsWith('/')
                || trimmed.Contains("..", StringComparison.Ordinal)
                || trimmed.Contains("//", StringComparison.Ordinal)))
        {
            refusal = $"'{trimmed}' is not a branch name git would take.";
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

        if (trimmed.Split('/').Any(segment => segment is "" or "." or ".."))
        {
            refusal = $"'{trimmed}' is not a folder inside the evidence ref.";
            return false;
        }

        cleaned = trimmed;
        return true;
    }

    /// <summary>The ref as read from a stored row: one this build would refuse reads as
    /// unset, so a hand-edited registry falls back to the default.</summary>
    public static string? ReadRef(string? evidenceRef) =>
        TryCleanRef(evidenceRef, out var cleaned, out _) ? cleaned : null;

    /// <summary>The prefix as read from a stored row: one this build would refuse reads
    /// as unset.</summary>
    public static string? ReadPrefix(string? prefix) =>
        TryCleanPrefix(prefix, out var cleaned, out _) ? cleaned : null;
}
