using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Plans.Services;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Plans.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="RoadmapPlan"/> enforces over its items, milestones and
/// dependencies, one per invariant of <c>.devbook/domain/work/domain.plan.invariants.md</c>
/// (and the My Day one of <c>domain.invariants.md</c>) that the aggregate holds (local ADR 0079).
/// Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it; the rules
/// the plan's value objects hold are declared on those types.
/// </summary>
public static class RoadmapPlanRules
{
    /// <summary>A dependency that would close a cycle, directly or through any number of nodes, is refused.</summary>
    public static readonly Guard<(IReadOnlyList<PlanNode> Nodes, Guid Waiting, Guid DependsOn)> ACycleIsRefused =
        Rule.Guard<(IReadOnlyList<PlanNode> Nodes, Guid Waiting, Guid DependsOn)>(
            "work.plan.a-cycle-is-refused",
            edge => !PlanSequencing.WouldCycle(edge.Nodes, edge.Waiting, edge.DependsOn),
            "This dependency would make each wait for the other. The plan has been left as it was.");

    /// <summary>A dependency names an item or milestone in this plan: an edge to an unknown id is refused, and dropped on load.</summary>
    public static readonly Guard<(Guid Id, bool InPlan)> ADependencyNamesANode = Rule.Guard<(Guid Id, bool InPlan)>(
        "work.plan.a-dependency-names-a-node",
        end => end.InPlan,
        end => $"There is nothing in this plan with id {end.Id}, so nothing can depend on it.");

    /// <summary>A node never waits for itself.</summary>
    public static readonly Guard<(Guid Waiting, Guid DependsOn)> NothingWaitsForItself = Rule.Guard<(Guid Waiting, Guid DependsOn)>(
        "work.plan.nothing-waits-for-itself",
        edge => edge.Waiting != edge.DependsOn,
        "Something cannot wait for itself.");

    /// <summary>A dependency the node already holds is not recorded again: declaring it twice is one dependency.</summary>
    public static readonly Guard<(Dependencies Held, Guid DependsOn)> ADependencyDeclaredTwiceIsOne =
        Rule.Guard<(Dependencies Held, Guid DependsOn)>(
            "work.plan.a-dependency-declared-twice-is-one",
            edge => !edge.Held.Contains(edge.DependsOn),
            "The plan already holds this dependency.");

    /// <summary>Every item carries a tag: one not given is derived from the title.</summary>
    public static readonly Effect EveryItemHasATag = Rule.Effect("work.plan.every-item-has-a-tag");

    /// <summary>A change to an item's dates clears its import provenance: the window is the person's from then on.</summary>
    public static readonly Effect AHandMoveHandsTheWindowToThePerson = Rule.Effect("work.plan.a-hand-move-hands-the-window-to-the-person");

    /// <summary>An import places again only a window it placed itself; a window a person placed is refused to it.</summary>
    public static readonly Guard<(ImportPlacement? PlacedByImport, string Title)> TheImporterNeverMovesAWindowAPersonPlaced =
        Rule.Guard<(ImportPlacement? PlacedByImport, string Title)>(
            "work.plan.the-importer-never-moves-a-window-a-person-placed",
            item => item.PlacedByImport is not null,
            item => $"'{item.Title}' has been moved by hand since it was imported, so an import keeps its dates.");

    /// <summary>Completing an item that is already completed keeps only the newest day.</summary>
    public static readonly Effect CompletingAgainReplacesTheDay = Rule.Effect("work.plan.completing-again-replaces-the-completion-day");

    /// <summary>Reopening an item clears its completion day.</summary>
    public static readonly Effect ReopeningClearsTheDay = Rule.Effect("work.plan.reopening-clears-the-completion-day");

    /// <summary>Putting a plan on My Day dates every item that carries its tag: a shared tag is one plan.</summary>
    public static readonly Effect EveryItemCarryingTheTagTakesTheDate = Rule.Effect("work.plan.every-item-carrying-the-tag-takes-the-date");
}
