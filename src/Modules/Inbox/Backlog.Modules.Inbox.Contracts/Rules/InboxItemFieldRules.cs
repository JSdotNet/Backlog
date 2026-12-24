using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.Contracts.Rules;

/// <summary>
/// The Inbox item rule that judges what a command carries and needs no item (local ADR 0079),
/// published for the reason <see cref="InboxListRules"/> is.
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/domain.invariants.md#invariant-a-person-is-never-a-tag</remarks>
public static class InboxItemFieldRules
{
    /// <summary>A person is never a tag: a bare name that starts with <c>@</c> is refused.</summary>
    public static readonly Guard<string> PersonIsNeverATag = Rule.Guard<string>(
        "inbox.item.person-is-never-a-tag",
        bare => !bare.StartsWith('@'),
        bare => $"'{bare}' names a person, and a person is not a tag.");

    /// <summary>A tag's name as <see cref="PersonIsNeverATag"/> judges it: trimmed, without the <c>#</c>
    /// it may have been written with.</summary>
    public static string BareTag(string? written) => (written ?? string.Empty).Trim().TrimStart('#').Trim();
}
