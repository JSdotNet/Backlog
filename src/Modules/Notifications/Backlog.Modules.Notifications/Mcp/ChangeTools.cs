using System.Globalization;
using System.Text;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Changes;


namespace Backlog.Modules.Notifications.Mcp;

/// <summary>
/// What an agent may do with the change journal (local ADR 0086 §10): <c>list_change_sets</c>
/// reads, and <c>propose_restore</c> asks the person an <c>mcp</c>-source question and no tool
/// restores. The answer's handler is the host's (<see cref="RestoreProposals"/>), since what opens
/// a view lives under <c>src/App</c>. An instance per call, as each Work tool states.
/// </summary>
internal static class ChangeTools
{
    internal const string ListChangeSets = global::Backlog.Modules.Notifications.ListChangeSets.Tool.Name;
    internal const string ProposeRestore = global::Backlog.Modules.Notifications.ProposeRestore.Tool.Name;

    /// <summary>The most change sets one <c>list_change_sets</c> answers.</summary>
    internal const int MaxLimit = 200;

    internal static IChangeJournal Journal(IChangeJournal? journal) =>
        journal ?? throw McpFailure.From(Error.Unexpected(
            "change_journal.not_available", "This Backlog records no change journal."));
}

/// <summary>
/// The restore proposal's spelling (local ADR 0086 §10), in one place for the tool that asks
/// and the host's handler that answers: the two answers, the source key that carries the
/// change set's id, and the question's words.
/// </summary>
public static class RestoreProposals
{
    /// <summary>The source context a proposal is asked under: <c>mcp</c>, as for <c>ask</c>.</summary>
    public const string Source = NotificationTools.SourceContext;

    /// <summary>The answer that opens the Changes view on the change set's confirmation panel.</summary>
    public const string RestoreAnswer = "Restore";

    /// <summary>The answer that leaves everything as it is.</summary>
    public const string KeepAnswer = "Keep";

    /// <summary>What a proposal's source key starts with.</summary>
    internal const string KeyPrefix = "restore/";

    internal const string Summary =
        "Restore opens the Changes view, where you confirm what is restored. Keep leaves everything as it is.";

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

    /// <summary>
    /// "Restore &lt;n&gt; changes made by &lt;caller&gt; (&lt;label&gt;)?", within the
    /// notification title's 80 characters: the label is shortened first, then the caller,
    /// each with an ellipsis, and the body carries both whole.
    /// </summary>
    internal static string Title(ChangeSetEntry entry)
    {
        const int max = 80;
        const string ellipsis = "…";

        var changes = entry.DocumentCount == 1 ? "1 change" : $"{entry.DocumentCount.ToString(CultureInfo.InvariantCulture)} changes";
        var who = Who(entry.ChangeSet);
        var label = string.IsNullOrWhiteSpace(entry.ChangeSet.Label) ? null : entry.ChangeSet.Label.Trim();

        string Compose(string by, string? what) =>
            what is null ? $"Restore {changes} made by {by}?" : $"Restore {changes} made by {by} ({what})?";

        var title = Compose(who, label);
        if (title.Length <= max) return title;

        if (label is not null)
        {
            var room = max - Compose(who, string.Empty).Length - ellipsis.Length;
            if (room >= 8) return Compose(who, label[..room].TrimEnd() + ellipsis);

            label = null;
            title = Compose(who, null);
            if (title.Length <= max) return title;
        }

        var callerRoom = max - Compose(string.Empty, null).Length - ellipsis.Length;
        return Compose(who[..Math.Max(1, callerRoom)].TrimEnd() + ellipsis, null);
    }

    /// <summary>The change set's details as Markdown, every value whole.</summary>
    internal static string Body(ChangeSetEntry entry)
    {
        var changeSet = entry.ChangeSet;
        var body = new StringBuilder();

        body.Append("An agent proposes restoring this change set. Nothing is restored until you confirm it in the Changes view.\n\n");
        body.Append("- **Change set:** `").Append(changeSet.Id.ToString("D")).Append("`\n");
        body.Append("- **Label:** ").Append(string.IsNullOrWhiteSpace(changeSet.Label) ? "none" : changeSet.Label.Trim()).Append('\n');
        body.Append("- **Made by:** ").Append(Who(changeSet)).Append('\n');
        if (!string.IsNullOrWhiteSpace(changeSet.SessionId)) body.Append("- **Session:** `").Append(changeSet.SessionId).Append("`\n");
        body.Append("- **Started:** ").Append(changeSet.StartedAt.ToString("u", CultureInfo.InvariantCulture)).Append('\n');
        body.Append("- **Documents:** ").Append(entry.DocumentCount.ToString(CultureInfo.InvariantCulture)).Append('\n');

        return body.ToString();
    }

    /// <summary>Who a change set's writes came from: an agent's caller, or the actor.</summary>
    internal static string Who(ChangeSet changeSet) =>
        !string.IsNullOrWhiteSpace(changeSet.Caller) ? changeSet.Caller.Trim() : changeSet.Actor switch
        {
            ChangeActor.Person => "you",
            ChangeActor.Agent => "an unnamed agent",
            ChangeActor.Sync => "sync",
            ChangeActor.System => "Backlog",
            _ => "an unknown writer",
        };
}

/// <summary>What <c>list_change_sets</c> answers.</summary>
/// <param name="ChangeSets">The change sets, newest first.</param>
public sealed record ChangeSetListPayload(IReadOnlyList<ChangeSetPayload> ChangeSets);

/// <summary>One change set as <c>list_change_sets</c> answers it.</summary>
/// <param name="Id">The id <c>propose_restore</c> takes.</param>
/// <param name="Label">What it is called, e.g. "transition on Ship the journal", or null.</param>
/// <param name="Actor">person, agent, sync, system or unknown.</param>
/// <param name="Caller">The MCP caller an agent's change set came from, or null.</param>
/// <param name="SessionId">The session an agent named, or null.</param>
/// <param name="StartedAt">When its first write was made.</param>
/// <param name="DocumentCount">How many documents it changed.</param>
/// <param name="Restored">True once a later change set restored it.</param>
/// <param name="RestoredBy">The change set that restored it, or null.</param>
public sealed record ChangeSetPayload(
    Guid Id,
    string? Label,
    string Actor,
    string? Caller,
    string? SessionId,
    DateTimeOffset StartedAt,
    int DocumentCount,
    bool Restored,
    Guid? RestoredBy)
{
    internal static ChangeSetPayload From(ChangeSetEntry entry) =>
        new(
            entry.ChangeSet.Id,
            entry.ChangeSet.Label,
            ChangeSet.ToWire(entry.ChangeSet.Actor),
            entry.ChangeSet.Caller,
            entry.ChangeSet.SessionId,
            entry.ChangeSet.StartedAt,
            entry.DocumentCount,
            entry.ChangeSet.UndoneBy is not null,
            entry.ChangeSet.UndoneBy);
}
