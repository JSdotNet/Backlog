using Backlog.Modules.Events.DomainModels;
using Backlog.Modules.Events.DomainModels.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// The proving test of <see cref="EventSeriesRules"/> (local ADR 0079 §4): its id is the
/// <c>rule:</c> of <c>.devbook/domain/events/domain.invariants.md#invariant-a-series-has-a-name</c>.
/// </summary>
public sealed class EventSeriesRuleProofs
{
    [ProofFact("events.event-series.has-a-name")]
    public void Renaming_a_series_to_a_blank_name_is_refused_and_keeps_the_name()
    {
        var techorama = Assert.IsType<Ok<EventSeries>>(EventSeries.Create(Guid.NewGuid(), "Techorama", null, null).Value).Value;

        var result = techorama.Rename("  ");

        Assert.True(result is Error { Code: "events.event-series.has-a-name" } or Failure { Error: { Code: "events.event-series.has-a-name" } });
        Assert.Equal("Techorama", techorama.Name);
    }
}
