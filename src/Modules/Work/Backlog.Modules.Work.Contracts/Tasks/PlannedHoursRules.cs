using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>
/// The rule a planned-hours figure is held to, wherever a figure is judged: the task's
/// <c>PlannedHoursBlock</c> enforces it, and the Tasks editor's planned-hours form shows it
/// before the save (local ADR 0079).
/// <para>
/// In Contracts rather than beside the block for the reason <see cref="AgendaTime"/> is:
/// the form that surfaces it sits in the UI, which sees the module's published surface and
/// never its aggregate.
/// </para>
/// </summary>
public static class PlannedHoursRules
{
    /// <summary>The most one block can hold: the whole day.</summary>
    public const decimal MaxHours = 24m;

    /// <summary>A planned-hours figure is more than none and at most a day.</summary>
    public static readonly Guard<decimal> WithinADay = Rule.Guard<decimal>(
        "work.task.planned-hours-within-a-day",
        hours => hours is > 0m and <= MaxHours,
        hours => $"Planned hours of {hours} are not more than 0 and at most {MaxHours}.");

    /// <summary>A planned-hours figure is kept in quarters of an hour, rounded to the nearest.</summary>
    public static readonly Effect InQuarters = Rule.Effect("work.task.planned-hours-in-quarters");

    /// <summary>The figure a block keeps of <paramref name="hours"/>, before <see cref="WithinADay"/>
    /// judges it: rounded to the nearest quarter of an hour. Here rather than on the block so the
    /// command's rule adapter, which this assembly publishes, rounds as the block does.</summary>
    public static decimal Kept(decimal hours) =>
        InQuarters.Apply(hours, 0, static (figure, _) =>
            Math.Round(figure * 4m, MidpointRounding.AwayFromZero) / 4m);
}
