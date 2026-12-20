namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>
/// One copy of a replicated roadmap document: the stored text, whole, and the
/// stamp it was stored at (local ADR 0088 §2). A string, not a shape, so a carrier never reads
/// it and a copy from a newer build keeps the fields this one does not know.
/// </summary>
/// <param name="Content">The document exactly as it is stored.</param>
/// <param name="UpdatedAt">When it was last written — the stamp last-write-wins
/// is decided on.</param>
public sealed record RoadmapReplicaCopyDto(string Content, DateTimeOffset UpdatedAt);
