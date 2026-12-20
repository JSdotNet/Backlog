using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// The Brain notes of a host with no Brain: no Brain to read, answered as null. Registered unless the Brain's
/// adapters replace it, so every host resolves <see cref="IRoadmapBrainNotes"/> and an
/// item's <c>#brain:</c> refs read as unresolved rather than failing the gathering
/// (local ADR 0092 §13).
/// </summary>
public sealed class NoRoadmapBrainNotes : IRoadmapBrainNotes
{
    public Task<IReadOnlyList<RoadmapBrainNote>?> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RoadmapBrainNote>?>(null);
}
