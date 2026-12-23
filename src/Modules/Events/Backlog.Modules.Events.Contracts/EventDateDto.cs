using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>A date as a source wrote it: the day, and a time with its UTC offset only when
/// known (<c>.devbook/domain/events/domain.md#event-date</c>).</summary>
public sealed record EventDateDto(DateOnly Date, TimeOnly? Time = null, [Rule<DateToSaveCarriesItsOffset>] TimeSpan? UtcOffset = null);

/// <summary>
/// Asks <see cref="KnowledgeEventFieldRules.TimeCarriesItsOffset"/> about a date a command carries.
/// </summary>
public sealed class DateToSaveCarriesItsOffset : RuleAdapter<EventDateDto, (TimeOnly? Time, TimeSpan? UtcOffset)>
{
    /// <inheritdoc />
    protected override Guard<(TimeOnly? Time, TimeSpan? UtcOffset)> Guard => KnowledgeEventFieldRules.TimeCarriesItsOffset;

    /// <inheritdoc />
    protected override bool TryMap(EventDateDto model, out (TimeOnly? Time, TimeSpan? UtcOffset) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Time, model.UtcOffset);
        return true;
    }
}
