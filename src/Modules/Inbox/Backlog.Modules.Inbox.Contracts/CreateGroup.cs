using Backlog.Modules.Inbox.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>CreateGroup</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateGroupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateGroup
{
    /// <summary>A new, empty group, named uniquely among groups without regard to
    /// case and placed after them.</summary>
    [ValidatableType]
    public sealed record Command([Rule<GroupToCreateIsNamed>] string Name);
}

/// <summary>
/// Asks <see cref="InboxGroupRules.Named"/> about the name given to a new group.
/// </summary>
public sealed class GroupToCreateIsNamed : RuleAdapter<CreateGroup.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => InboxGroupRules.Named;

    /// <inheritdoc />
    protected override bool TryMap(CreateGroup.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Name;
        return true;
    }
}
