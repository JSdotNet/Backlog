using Backlog.Modules.Work.Abstractions.Plans;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Plans.DomainModels;

/// <summary>
/// A single day the plan is read against — a release, a freeze, a review, a
/// commitment made to somebody else. In the same aggregate as the items because it is a
/// dependency endpoint both ways, so a dependency between the two is validated on one side.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.plan.md#milestone. Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-milestone-is-a-day</remarks>
public sealed class Milestone : Entity<Guid>
{
    public Milestone(
        Guid id,
        string title,
        DateOnly on,
        MilestoneKind kind,
        RepositoryScope scope,
        PlanningLane lane,
        Dependencies dependencies,
        bool isPlanWide = false)
        : base(id)
    {
        Title = title;
        On = on;
        Kind = kind;
        Scope = scope;
        Lane = lane;
        Dependencies = dependencies;
        IsPlanWide = isPlanWide;
    }

    public string Title { get; private set; }

    /// <summary>The one day it falls on.</summary>
    public DateOnly On { get; private set; }

    public MilestoneKind Kind { get; private set; }

    public RepositoryScope Scope { get; private set; }

    public PlanningLane Lane { get; private set; }

    public Dependencies Dependencies { get; }

    /// <summary>
    /// Whether the whole plan is read against this date rather than one band.
    /// <para>
    /// A release or a freeze is not a fact about one repository: everything on the plan
    /// is either before it or after it. Saying so is what lets a view draw the date
    /// through every band instead of leaving a reader to hold a vertical position in
    /// their head. It is a property of the milestone rather than of the drawing,
    /// because which dates are that kind of date is a planning judgement.
    /// </para>
    /// </summary>
    public bool IsPlanWide { get; private set; }

    internal void Rename(string title) => Title = title;

    internal void MoveTo(DateOnly on) => On = on;

    internal void Reclassify(MilestoneKind kind) => Kind = kind;

    internal void FileUnder(RepositoryScope scope) => Scope = scope;

    internal void ReadAgainstThePlan(bool isPlanWide) => IsPlanWide = isPlanWide;

    internal void MoveToLane(PlanningLane lane) => Lane = lane;
}
