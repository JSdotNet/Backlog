using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.DomainModels.Rules;

/// <summary>
/// The rule the <see cref="InboxList"/> enforces itself, from the Inbox List chapter of
/// <c>.devbook/domain/inbox/domain.invariants.md</c> (local ADR 0079). The two rules that
/// reach across every item — unfiling on delete, filing only in a list that exists — are
/// declared on the handlers that hold them.
/// </summary>
public static class InboxListRules
{
    /// <summary>A list has a non-empty name, stored trimmed.</summary>
    public static readonly Guard<string?> Named = Rule.Guard<string?>(
        "inbox.list.named",
        name => !string.IsNullOrWhiteSpace(name),
        "A list needs a name.");
}
