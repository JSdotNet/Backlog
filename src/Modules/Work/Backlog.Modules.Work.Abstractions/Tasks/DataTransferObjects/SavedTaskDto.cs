namespace Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

/// <summary>
/// What a save did: the entry as it now stands, and — when the save was the one
/// that completed a repeating occurrence — the id of the successor it created.
/// Reported because nothing in the saved entry names the successor, so a caller
/// showing a list need not re-query or re-derive the spawn rule. Null otherwise,
/// a re-save of an entry already finished included.
/// </summary>
/// <param name="Entry">The entry as it was written down.</param>
/// <param name="SpawnedOccurrenceId">The successor this save created, or null.</param>
public sealed record SavedTaskDto(TaskItemDto Entry, Guid? SpawnedOccurrenceId = null);
