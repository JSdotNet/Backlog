using Backlog.Modules.Inbox.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RenameList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RenameListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameList
{
    /// <summary>Renames a list. The name is trimmed, must not be empty, and must
    /// not collide with a sibling's — renaming a list to its own name, in any
    /// case, is allowed and is how a person fixes capitalisation.</summary>
    [ValidatableType]
    public sealed record Command(Guid ListId, [Rule<ListToRenameIsNamed>] string Name);
}

/// <summary>
/// Asks <see cref="InboxListRules.Named"/> about the name given to a list being renamed.
/// </summary>
public sealed class ListToRenameIsNamed : RuleAdapter<RenameList.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => InboxListRules.Named;

    /// <inheritdoc />
    protected override bool TryMap(RenameList.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Name;
        return true;
    }
}
