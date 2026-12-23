using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.Contracts.Rules;

/// <summary>
/// The rule an Inbox group enforces itself (local ADR 0079), and the commands that name one ask
/// before anything is loaded (local ADR 0085 §12). Published here because a command's rule adapter
/// sees this assembly and never the aggregate; the group rules that reach across items are declared
/// on the handlers that hold them.
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/domain.invariants.md</remarks>
public static class InboxGroupRules
{
    /// <summary>A group has a non-empty name, stored trimmed.</summary>
    public static readonly Guard<string?> Named = Rule.Guard<string?>(
        "inbox.group.named",
        name => !string.IsNullOrWhiteSpace(name),
        "A group needs a name.");
}
