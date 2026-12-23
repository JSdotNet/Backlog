using Backlog.Modules.Inbox.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>CreateList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateList
{
    /// <summary>A new list, at the top level or inside a group. Named uniquely
    /// among its siblings without regard to case, and placed after them.</summary>
    [ValidatableType]
    public sealed record Command([Rule<ListToCreateIsNamed>] string Name, Guid? GroupId = null);
}

/// <summary>
/// Asks <see cref="InboxListRules.Named"/> about the name given to a new list.
/// </summary>
public sealed class ListToCreateIsNamed : RuleAdapter<CreateList.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => InboxListRules.Named;

    /// <inheritdoc />
    protected override bool TryMap(CreateList.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Name;
        return true;
    }
}
