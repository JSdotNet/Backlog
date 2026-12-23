using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>RaiseImpediment</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RaiseImpedimentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RaiseImpediment
{
    /// <summary>Raises a New impediment, dated today, holding back the items it names
    /// (<c>.devbook/domain/work/features.goals.md#tracking-an-impediment</c>). Refused without a
    /// title (<c>work.impediment.has-a-title</c>), and for an item that does not name its whole
    /// identity (<c>work.impediment.held-back-item-names-its-identity</c>).</summary>
    /// <param name="Title">What is in the way. Refused when blank.</param>
    /// <param name="HoldsBack">The tasks, pull requests and plans it holds back from the start,
    /// in that order; may be empty.</param>
    /// <param name="Note">An optional note.</param>
    [ValidatableType]
    public sealed record Command(
        [Rule<ImpedimentToRaiseHasATitle>] string? Title,
        IReadOnlyList<HeldBackItemDto>? HoldsBack = null,
        string? Note = null);

    /// <summary>The impediment as it was raised.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}

/// <summary>
/// Asks <see cref="ImpedimentFieldRules.HasATitle"/> about the title a new impediment is given.
/// </summary>
public sealed class ImpedimentToRaiseHasATitle : RuleAdapter<RaiseImpediment.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => ImpedimentFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(RaiseImpediment.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title;
        return true;
    }
}
