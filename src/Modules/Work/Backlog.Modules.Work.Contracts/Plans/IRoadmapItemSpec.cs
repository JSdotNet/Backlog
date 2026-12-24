using JSdotNet.Domain.Rules;
using JSdotNet.Validation;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>
/// What a form asks of a Roadmap Item: every field it holds, sent every time, so "left alone" and
/// "cleared" never blur. The commands that add an item and write an edited one back implement it,
/// so the plan takes the command itself and nothing is unpacked between them.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; term: .devbook/domain/work/domain.plan.md#roadmap-item</remarks>
public interface IRoadmapItemSpec
{
    /// <summary>The title; refused when blank.</summary>
    string Title { get; }

    /// <summary>The window's first day, inclusive.</summary>
    DateOnly Start { get; }

    /// <summary>The window's last day, inclusive; refused when before <see cref="Start"/>.</summary>
    DateOnly End { get; }

    /// <summary>The plan's own priority for the item.</summary>
    PlanningPriority Priority { get; }

    /// <summary>The repositories it is filed under, as typed; null or empty for unfiled.</summary>
    IReadOnlyList<string>? RepositoryAliases { get; }

    /// <summary>The lane, or null or blank for the default one.</summary>
    string? Lane { get; }

    /// <summary>The task that executes it, or null.</summary>
    Guid? TaskId { get; }

    /// <summary>Free notes, or null.</summary>
    string? Notes { get; }

    /// <summary>The tag, or null or blank to derive one from the title.</summary>
    string? Tag { get; }

    /// <summary>The Knowledge Refs it points at; null or empty for none.</summary>
    IReadOnlyList<string>? KnowledgeRefs { get; }
}

/// <summary>
/// Asks <see cref="PlanFieldRules.AWindowDoesNotEndBeforeItStarts"/> about the window an added or
/// an edited item is given.
/// </summary>
public sealed class PlannedItemDoesNotEndBeforeItStarts : RuleAdapter<IRoadmapItemSpec, (DateOnly Start, DateOnly End)>
{
    /// <inheritdoc />
    protected override Guard<(DateOnly Start, DateOnly End)> Guard => PlanFieldRules.AWindowDoesNotEndBeforeItStarts;

    /// <inheritdoc />
    protected override bool TryMap(IRoadmapItemSpec model, out (DateOnly Start, DateOnly End) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Start, model.End);
        return true;
    }
}
