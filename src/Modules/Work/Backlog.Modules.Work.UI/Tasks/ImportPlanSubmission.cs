namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>What the import dialog returns on Import: the plan text, the optional
/// default repository, and the repository names the reader matched.</summary>
/// <remarks>Feature: .devbook/domain/work/features.task.md#repository-resolution-on-import (local ADR 0007)</remarks>
/// <param name="RawText">The plan's raw text.</param>
/// <param name="DefaultRepo">The dialog's "Target repository" field, applied only to an
/// entry that names no <c>repo:</c> of its own; null when left blank.</param>
/// <param name="RepoMatches">Plan-text name to the alias the reader picked; null when none matched.</param>
/// <param name="LayOutOnRoadmap">The dialog's "Lay out on the roadmap": one roadmap
/// item per plan tag of a document that wrote no <c>plan</c> entry (ADR 0013,
/// ruling 3).</param>
public sealed record ImportPlanSubmission(
    string RawText,
    string? DefaultRepo,
    IReadOnlyDictionary<string, string>? RepoMatches = null,
    bool LayOutOnRoadmap = false);
