using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.DomainModels.Rules;

/// <summary>
/// The rule the <see cref="InboxGroup"/> enforces itself, from the Inbox Group chapter of
/// <c>.devbook/domain/inbox/domain.invariants.md</c> (local ADR 0079). Ungrouping keeps the
/// group's lists through a rule on its handler.
/// </summary>
public static class InboxGroupRules
{
    /// <summary>A group has a non-empty name, stored trimmed.</summary>
    public static readonly Guard<string?> Named = Rule.Guard<string?>(
        "inbox.group.named",
        name => !string.IsNullOrWhiteSpace(name),
        "A group needs a name.");
}
