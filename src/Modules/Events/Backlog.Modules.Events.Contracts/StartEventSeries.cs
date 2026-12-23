using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>StartEventSeries</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>StartEventSeriesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class StartEventSeries
{
    /// <summary>Starts a series. Refused for a blank name (<c>events.event-series.has-a-name</c>).</summary>
    [ValidatableType]
    public sealed record Command([Rule<SeriesToStartHasAName>] string Name, string? Organiser = null, string? Link = null) : IStartEventSeriesSpec;
}

/// <summary>
/// Asks <see cref="EventSeriesRules.HasAName"/> about the name a new series is given, trimmed as the
/// series keeps it.
/// </summary>
public sealed class SeriesToStartHasAName : RuleAdapter<StartEventSeries.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => EventSeriesRules.HasAName;

    /// <inheritdoc />
    protected override bool TryMap(StartEventSeries.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Name?.Trim() ?? string.Empty;
        return true;
    }
}
