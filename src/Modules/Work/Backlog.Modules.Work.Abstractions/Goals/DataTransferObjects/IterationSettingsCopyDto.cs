namespace Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;

/// <summary>
/// One copy of the replicated iteration settings document: the stored text, whole, and
/// the stamp it was stored at (local ADR 0088 §10). A string, so a newer build's keys
/// survive; only the store decides whether a copy reads.
/// </summary>
/// <param name="Content">The document exactly as it is stored.</param>
/// <param name="UpdatedAt">When it was last written; last write wins on it.</param>
public sealed record IterationSettingsCopyDto(string Content, DateTimeOffset UpdatedAt);
