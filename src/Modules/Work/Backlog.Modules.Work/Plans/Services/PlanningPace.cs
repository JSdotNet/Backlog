using System.Globalization;

using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The reader's paces: the one they typed, kept by the host, and three measured from
/// the estimated work they finished over the last two, four and eight weeks — once
/// globally and once for each configured repository. Read on every call and kept nowhere.
/// </summary>
/// <remarks>
/// A repository's paces count only work filed under it, a task under two counting in full toward
/// both; the global paces count each task once (local ADR 0096 §9, local ADR 0096 §7).
/// Term: .devbook/domain/work/context.md#story-points-a-week
/// </remarks>
internal sealed class PlanningPace(
    IPlanningVelocitySettings settings,
    IRoadmapCompletedWork completed,
    TimeProvider clock) : IPlanningPace, IPlanningVelocity
{
    /// <summary>The longest stretch measured, so one read covers all three.</summary>
    private const int LongestWeeks = 8;

    public event Action? Changed
    {
        add => settings.Changed += value;
        remove => settings.Changed -= value;
    }

    public async Task<PlanningPacesDto> ReadAsync(
        string? repository = null,
        CancellationToken cancellationToken = default)
    {
        var (today, finished) = await FinishedAsync(cancellationToken);

        return PacesOf(Configured(repository), finished, today);
    }

    public async Task<PacesInUseDto> ReadPacesInUseAsync(CancellationToken cancellationToken = default)
    {
        var (today, finished) = await FinishedAsync(cancellationToken);

        var byRepository = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var alias in completed.Repositories)
        {
            if (string.IsNullOrWhiteSpace(alias)) continue;

            var key = alias.Trim();
            if (byRepository.ContainsKey(key)) continue;

            byRepository[key] = PacesOf(key, finished, today).InUse;
        }

        return new PacesInUseDto(PacesOf(null, finished, today).InUse, byRepository)
        {
            Week = Week,
            AliasesById = completed.AliasesById
        };
    }

    public async Task<decimal> GetStoryPointsPerWeekAsync(
        string? repository = null,
        CancellationToken cancellationToken = default)
    {
        var paces = await ReadPacesInUseAsync(cancellationToken);
        return paces.PaceOf(paces.AliasOf(repository));
    }

    public string? SetManual(string? typed) => settings.SetManual(typed);

    public string? Choose(PaceSource source, string? repository = null) =>
        settings.Choose(source, Scope(repository));

    /// <summary>Sets the scope's own typed pace and chooses it, as one change, so every
    /// pace on screen hears it once. The typed text goes through the settings' one
    /// parsing rule, in the invariant spelling, so a refusal reads the same here as
    /// beside the heading's field.</summary>
    public string? SetOwn(decimal storyPointsPerWeek, string? repository = null) =>
        settings.SetOwn(storyPointsPerWeek.ToString(CultureInfo.InvariantCulture), Scope(repository));

    /// <summary>Blocks or unblocks a date in the week kept with the pace. The settings
    /// raise <see cref="Changed"/> when it took, and this event is theirs, so a band
    /// listening re-places its bars at once.</summary>
    public string? ToggleWorkedDay(DateOnly date) => settings.ToggleWorkedDay(date);

    /// <summary>A range of days off in the week kept with the pace, as one change: the
    /// settings raise <see cref="Changed"/> once.</summary>
    public string? BlockDays(DateOnly from, DateOnly through) => settings.BlockDays(from, through);

    /// <summary>A worked day in the week kept with the pace.</summary>
    public string? AddWorkedDay(DateOnly date) => settings.AddWorkedDay(date);

    /// <summary>A date back on its pattern in the week kept with the pace.</summary>
    public string? RemoveDayOverride(DateOnly date) => settings.RemoveDayOverride(date);

    internal static PlanningPacesDto Paces(
        decimal manual,
        PaceSource source,
        IReadOnlyList<CompletedEffortDto> finished,
        DateOnly today,
        decimal? own = null,
        WorkingHours? week = null)
    {
        var counted = (week ?? WorkingHours.Default).Effective;

        return new(
            manual,
            Measured(finished, today, 2, counted),
            Measured(finished, today, 4, counted),
            Measured(finished, today, LongestWeeks, counted),
            source)
        {
            Own = own ?? manual,
            Week = counted
        };
    }

    /// <summary>
    /// Effort finished in the <paramref name="weeks"/> weeks ending today, per working week of
    /// <paramref name="week"/>, to four decimals; <c>null</c> when nothing estimated was finished
    /// (no pace, not zero) or every date was blocked (no hours).
    /// </summary>
    /// <remarks>Multiplied before dividing, in ticks, so whole weeks measure exactly the effort over them.
    /// Rule: .devbook/domain/work/requirements.plan.md#requirement-a-measured-pace-counts-the-hours-in-its-stretch</remarks>
    internal static decimal? Measured(
        IReadOnlyList<CompletedEffortDto> finished,
        DateOnly today,
        int weeks,
        WorkingHours? week = null)
    {
        var counted = (week ?? WorkingHours.Default).Effective;
        var from = StartOf(today, weeks);
        var effort = finished
            .Where(entry => entry.CompletedOn >= from && entry.CompletedOn <= today && entry.Effort > 0)
            .Sum(entry => (decimal)entry.Effort);

        if (effort <= 0) return null;

        long stretch = 0;
        for (var day = from; day <= today; day = day.AddDays(1)) stretch += counted.WorkedOn(day).Ticks;

        if (stretch <= 0) return null;

        return Math.Round(effort * counted.PerWeek.Ticks / stretch, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>The week every pace is counted in and every window counted through:
    /// the one kept with the pace, or the default when it works no hours.</summary>
    private WorkingHours Week => settings.WorkingWeek.Effective;

    /// <summary>One read of the longest stretch, which every pace of every scope is
    /// counted from.</summary>
    private async Task<(DateOnly Today, IReadOnlyList<CompletedEffortDto> Finished)> FinishedAsync(
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var finished = await completed.CompletedSinceAsync(StartOf(today, LongestWeeks), cancellationToken);
        return (today, finished);
    }

    /// <summary>The paces for one scope: the global ones for <c>null</c>, otherwise
    /// the repository's choice over the work filed under it. The typed pace is the
    /// global one either way: it is the single fallback.</summary>
    private PlanningPacesDto PacesOf(string? repository, IReadOnlyList<CompletedEffortDto> finished, DateOnly today)
    {
        // The global scope's own pace is the heading's typed one.
        if (repository is null) return Paces(settings.Manual(), settings.Source(), finished, today, week: Week);

        IReadOnlyList<CompletedEffortDto> own =
        [
            .. finished.Where(entry => entry.RepositoryAliases.Contains(repository, StringComparer.OrdinalIgnoreCase))
        ];

        return Paces(settings.Manual(), settings.Source(repository), own, today, settings.Manual(repository), Week);
    }

    /// <summary>The configured repository an alias names, or <c>null</c> — the global
    /// scope — for none, or for one nobody configured: its plans are placed at the
    /// global pace, so that is the pace to show for it.</summary>
    private string? Configured(string? repository)
    {
        var alias = Scope(repository);
        if (alias is null) return null;

        return completed.Repositories.Any(known => string.Equals(known?.Trim(), alias, StringComparison.OrdinalIgnoreCase))
            ? alias
            : null;
    }

    private static string? Scope(string? repository) =>
        string.IsNullOrWhiteSpace(repository) ? null : repository.Trim();

    private static DateOnly StartOf(DateOnly today, int weeks) => today.AddDays(-(weeks * 7 - 1));
}
