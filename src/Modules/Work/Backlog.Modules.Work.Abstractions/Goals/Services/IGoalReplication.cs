using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>
/// The port the sync client hands replicated goals to, and reads them from: one whole
/// <c>goal</c> document per goal; a deleted goal travels as its tombstone. Which copy wins,
/// and whether a copy can be read at all, is decided here; the client routes by kind.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/features.goals.md#syncing-goals-and-impediments (local ADR 0035 §9)</remarks>
public interface IGoalReplication : IWholeDocumentReplication<GoalReplicaCopyDto>;
