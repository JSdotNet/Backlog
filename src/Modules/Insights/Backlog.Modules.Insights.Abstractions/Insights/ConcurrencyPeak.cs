namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>
/// The busiest one hour of a window: how many of something were running at once inside
/// it, and which hour that was on this machine's local clock.
/// </summary>
/// <remarks>
/// One record for the sessions and the agents figure. An hour, not an instant: the sweep
/// answers per hour cell, named as <see cref="ActivityHour"/> names it, on the local clock.
/// A window where nothing ran has no peak (null, never zero), and the earliest hour wins a
/// tie, so the figure is stable between refreshes.
/// </remarks>
/// <param name="Peak">The most that were running at one instant inside the hour.</param>
/// <param name="Day">Which day, as this machine's local clock dated it.</param>
/// <param name="Hour">0–23, local.</param>
public sealed record ConcurrencyPeak(int Peak, DateOnly Day, int Hour);
