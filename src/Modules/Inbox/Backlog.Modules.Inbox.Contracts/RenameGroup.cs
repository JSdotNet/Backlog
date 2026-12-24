using Backlog.Modules.Inbox.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RenameGroup</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RenameGroupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameGroup
{
    /// <summary>Renames a group, under the same rules as renaming a list.</summary>
    [ValidatableType]
    public sealed record Command(Guid GroupId, [Rule<GroupToRenameIsNamed>] string Name);
}

/// <summary>
/// Asks <see cref="InboxGroupRules.Named"/> about the name given to a group being renamed.
/// </summary>
public sealed class GroupToRenameIsNamed : RuleAdapter<RenameGroup.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => InboxGroupRules.Named;

    /// <inheritdoc />
    protected override bool TryMap(RenameGroup.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Name;
        return true;
    }
}
