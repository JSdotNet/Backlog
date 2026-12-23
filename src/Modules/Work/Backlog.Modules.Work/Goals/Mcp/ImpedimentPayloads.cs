using System.ComponentModel;

using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Goals.Mcp;

/// <summary>One impediment as a session receives it.</summary>
/// <param name="Id">The impediment's id.</param>
/// <param name="Title">What is in the way.</param>
/// <param name="State">Its state as a wire token: new, reported, escalated, being-handled or resolved.</param>
/// <param name="ReportedTo">Who it was last reported or escalated to, or null.</param>
/// <param name="HandledBy">Who handles it, or null.</param>
/// <param name="CheckAgain">The day to look at it again, or null.</param>
/// <param name="Note">Its note, or null.</param>
/// <param name="History">Every move, oldest first.</param>
/// <param name="HoldsBack">The ids of the entries it holds back.</param>
/// <param name="PullRequests">The pull requests it holds back, in the order linked.</param>
/// <param name="Plans">The tags of the plans it holds back, without their sigil, in the order linked.</param>
public sealed record ImpedimentPayload(
    Guid Id,
    string Title,
    string State,
    string? ReportedTo,
    string? HandledBy,
    DateOnly? CheckAgain,
    string? Note,
    IReadOnlyList<ImpedimentStepPayload> History,
    IReadOnlyList<Guid> HoldsBack,
    IReadOnlyList<ImpedimentPullRequestPayload> PullRequests,
    IReadOnlyList<string> Plans)
{
    internal static ImpedimentPayload From(ImpedimentDto impediment) =>
        new(
            impediment.Id,
            impediment.Title,
            GoalWire.ToWire(impediment.State),
            impediment.ReportedTo,
            impediment.HandledBy,
            impediment.CheckAgain,
            impediment.Note,
            [.. impediment.History.Select(step => new ImpedimentStepPayload(GoalWire.ToWire(step.State), step.On, step.With))],
            impediment.HeldBackTasks,
            [
                .. impediment.HoldsBack
                    .Where(item => item.Kind == HeldBackKind.PullRequest && item.Repository is not null && item.Number is not null)
                    .Select(item => new ImpedimentPullRequestPayload(item.Repository!, item.Number!.Value))
            ],
            [.. impediment.HoldsBack.Where(item => item.Kind == HeldBackKind.Plan && item.PlanTag is not null).Select(item => item.PlanTag!)]);
}

/// <summary>A pull request an impediment holds back, as a session receives it.</summary>
/// <param name="Repository">Its repository, in <c>owner/name</c> form.</param>
/// <param name="Number">Its number.</param>
public sealed record ImpedimentPullRequestPayload(string Repository, int Number);

/// <summary>A pull request a session names for <c>raise_impediment</c> to hold back.</summary>
/// <param name="Repository">Its repository, in <c>owner/name</c> form, e.g. <c>acme/invoicing</c>.</param>
/// <param name="Number">Its number.</param>
public sealed record ImpedimentPullRequestArgument(
    [property: Description("The pull request's repository, in owner/name form.")] string? Repository,
    [property: Description("The pull request's number.")] int Number);

/// <summary>One step in an impediment's history.</summary>
/// <param name="State">The state it moved to, as a wire token.</param>
/// <param name="On">The day it moved.</param>
/// <param name="With">Who it was with at that step, or null.</param>
public sealed record ImpedimentStepPayload(string State, DateOnly On, string? With);
