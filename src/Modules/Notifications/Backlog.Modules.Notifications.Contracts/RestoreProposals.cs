namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// The restore proposal's spelling (local ADR 0086 §10), in one place for the tool that asks
/// and the host's handler that answers: the two answers and the source key that carries the
/// change set's id.
/// </summary>
public static class RestoreProposals
{
    /// <summary>The source context a proposal is asked under: <c>mcp</c>, as for <c>ask</c>.</summary>
    public const string Source = "mcp";

    /// <summary>The answer that opens the Changes view on the change set's confirmation panel.</summary>
    public const string RestoreAnswer = "Restore";

    /// <summary>The answer that leaves everything as it is.</summary>
    public const string KeepAnswer = "Keep";

    /// <summary>What a proposal's source key starts with.</summary>
    private const string KeyPrefix = "restore/";

    /// <summary>The source key of one proposal: the change set's id, then a fresh id, so two
    /// proposals of one change set are two questions with an answer each.</summary>
    public static string Key(Guid changeSetId) =>
        KeyPrefix + changeSetId.ToString("D") + "/" + Guid.NewGuid().ToString("D");

    /// <summary>The change set a proposal's source key names, or null when the key is no
    /// proposal's — every other <c>ask</c> of the <c>mcp</c> source.</summary>
    public static Guid? ChangeSetOf(string? key)
    {
        if (key is null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return null;

        var rest = key[KeyPrefix.Length..];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);

        return Guid.TryParse(slash < 0 ? rest : rest[..slash], out var id) ? id : null;
    }
}
