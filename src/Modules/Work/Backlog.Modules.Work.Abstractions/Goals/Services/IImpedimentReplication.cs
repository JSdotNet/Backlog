using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>
/// The port the sync client hands replicated impediments to, and reads them from: one
/// whole <c>impediment</c> document per impediment, the newer write winning per document
/// (<c>.devbook/domain/work/features.goals.md#syncing-goals-and-impediments</c>, local ADR
/// 0035 §9) — the terms <see cref="IGoalReplication"/> gives a goal.
/// </summary>
public interface IImpedimentReplication : IWholeDocumentReplication<ImpedimentReplicaCopyDto>;
