using Backlog.Modules.Events.Contracts;

namespace Backlog.Modules.Events;

/// <summary>
/// The read side the series reads project through (local ADR 0085 §6): the series as stored, never an
/// aggregate handed to a reader. Answered over <c>backlog.db</c> in <c>Storage/</c>.
/// </summary>
public interface IEventSeriesReads
{
    /// <summary>Every series, in the order the series were first saved.</summary>
    Task<IReadOnlyList<EventSeriesDto>> ListSeriesAsync(CancellationToken cancellationToken = default);
}
