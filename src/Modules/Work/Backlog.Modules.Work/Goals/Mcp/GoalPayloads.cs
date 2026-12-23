using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Goals.Mcp;

/// <summary>One goal as a session receives it.</summary>
/// <param name="Id">The goal's id.</param>
/// <param name="Title">What the goal is.</param>
/// <param name="Outcome">One line saying what is true once it is reached, or null.</param>
/// <param name="DueDate">The day it should be reached by, or null for a goal due at the end of
/// the current iteration.</param>
/// <param name="Items">The plans, tasks and pull requests attached to it, in the order they were attached.</param>
/// <param name="Progress">How far it has come; null on the answer to a write, which reads no progress.</param>
/// <param name="Forecast">Whether it lands in time, as the Goals view draws it; null on the answer
/// to a write, and when the iteration reading could not be made.</param>
public sealed record GoalPayload(
    Guid Id,
    string Title,
    string? Outcome,
    DateOnly? DueDate,
    IReadOnlyList<GoalItemPayload> Items,
    GoalProgressPayload? Progress,
    GoalForecastPayload? Forecast = null)
{
    internal static GoalPayload From(GoalDto goal, GoalProgressDto? progress = null, GoalForecastPayload? forecast = null) =>
        new(
            goal.Id,
            goal.Title,
            goal.Outcome,
            goal.DueDate,
            [.. goal.Attachments.Select(GoalItemPayload.From)],
            progress is null ? null : new GoalProgressPayload(progress.Done, progress.Total, progress.Doing, progress.Blocked, progress.ToDo),
            forecast);
}

/// <summary>A goal's forecast (<c>.devbook/domain/work/domain.goal.md#goal-forecast</c>), the one
/// the Goals view's badge and expected-landing line draw.</summary>
/// <param name="Standing">on-track or at-risk.</param>
/// <param name="LandsOn">When it is expected to land, or null when no done rate says.</param>
/// <param name="DueOn">The day it is due on: its own due date, or the iteration's last day.</param>
/// <param name="DueIsIterationEnd">Whether <paramref name="DueOn"/> is the iteration's last day
/// because the goal has no due date of its own.</param>
public sealed record GoalForecastPayload(string Standing, DateOnly? LandsOn, DateOnly DueOn, bool DueIsIterationEnd)
{
    internal static GoalForecastPayload From(StandUpGoalDto goal) =>
        new(IterationsPayload.ToWire(goal.Standing), goal.LandsOn, goal.DueDate, goal.DueIsIterationEnd);
}

/// <summary>One item a goal holds. Which identity fields are set follows <paramref name="Kind"/>.</summary>
/// <param name="Kind">plan, task or pull-request.</param>
/// <param name="PlanTag">A plan's tag.</param>
/// <param name="TaskId">A task's id.</param>
/// <param name="Repository">A pull request's repository, as owner/name.</param>
/// <param name="Number">A pull request's number.</param>
/// <param name="AttachedOn">The day it was attached.</param>
public sealed record GoalItemPayload(string Kind, string? PlanTag, Guid? TaskId, string? Repository, int? Number, DateOnly AttachedOn)
{
    internal static GoalItemPayload From(GoalAttachmentDto attachment) =>
        new(
            GoalWire.ToWire(attachment.Item.Kind),
            attachment.Item.PlanTag,
            attachment.Item.TaskId,
            attachment.Item.Repository,
            attachment.Item.Number,
            attachment.AttachedOn);
}

/// <summary>How far a goal has come: done of total items, each counted once, and how the
/// open ones stand.</summary>
public sealed record GoalProgressPayload(int Done, int Total, int Doing, int Blocked, int ToDo);
