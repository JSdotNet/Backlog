namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>
/// What a form asks of a milestone: every field it holds, sent every time, for the reason
/// <see cref="IRoadmapItemSpec"/> is. The commands that add a milestone and write an edited one
/// back implement it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; term: .devbook/domain/work/domain.plan.md#milestone</remarks>
public interface IMilestoneSpec
{
    /// <summary>The title; refused when blank.</summary>
    string Title { get; }

    /// <summary>The one day it falls on.</summary>
    DateOnly On { get; }

    /// <summary>What kind of date it is.</summary>
    MilestoneKind Kind { get; }

    /// <summary>The repositories it is filed under, as typed; null or empty for unfiled.</summary>
    IReadOnlyList<string>? RepositoryAliases { get; }

    /// <summary>The lane, or null or blank for the default one.</summary>
    string? Lane { get; }

    /// <summary>Whether the whole plan is read against it rather than one band.</summary>
    bool IsPlanWide { get; }
}
