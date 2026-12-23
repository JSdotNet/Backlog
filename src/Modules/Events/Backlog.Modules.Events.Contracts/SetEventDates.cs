using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventDates</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventDatesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventDates
{
    /// <summary>Sets the dates the person typed, with date source Typed, or clears them with a
    /// null start and end.</summary>
    [ValidatableType]
    public sealed record Command(
        Guid Id,
        EventDateDto? Start,
        [Rule<TypedDatesEndNotBeforeStart>] EventDateDto? End) : IEventDatesSpec
    {
        /// <summary>Typed, as every date the pane takes is; none without a start.</summary>
        public DateSource? Source => Start is null ? null : DateSource.Typed;
    }
}

/// <summary>
/// Asks <see cref="KnowledgeEventFieldRules.EndNotBeforeStart"/> about the two days the person typed.
/// </summary>
public sealed class TypedDatesEndNotBeforeStart : RuleAdapter<SetEventDates.Command, (DateOnly? Start, DateOnly? End)>
{
    /// <inheritdoc />
    protected override Guard<(DateOnly? Start, DateOnly? End)> Guard => KnowledgeEventFieldRules.EndNotBeforeStart;

    /// <inheritdoc />
    protected override bool TryMap(SetEventDates.Command model, out (DateOnly? Start, DateOnly? End) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Start?.Date, model.End?.Date);
        return true;
    }
}
