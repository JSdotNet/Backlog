namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>One Brain note or chapter, reduced to what a roadmap gathering reads; its content never
/// enters the plan (local ADR 0092 §13).</summary>
/// <param name="Path">The note's path inside the Brain folder, with <c>/</c> separators.</param>
/// <param name="Slug">The chapter's heading slug, or null for the note as a whole.</param>
/// <param name="Title">What to show for it.</param>
/// <param name="Effort">The story points its <c>meta</c> block registered, or null for none.</param>
/// <param name="Roadmap">The Roadmap Tags its <c>meta</c> block's <c>roadmap</c> list names.</param>
/// <param name="TitleSlug">For the note as a whole, its top heading's slug, so a ref to that
/// heading meets the note; null for a chapter or a note with no top heading.</param>
public sealed record RoadmapBrainNote(
    string Path,
    string? Slug,
    string Title,
    int? Effort,
    IReadOnlyList<string> Roadmap,
    string? TitleSlug = null);
