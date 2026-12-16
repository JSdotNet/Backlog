namespace Backlog.UI.Components.Devbook;

/// <summary>
/// A reader picked a different status in the metadata record beside a chapter's heading.
/// Both keys travel: the view knows the block index, a host the heading's anchor.
/// </summary>
/// <param name="BlockIndex">The heading's block index in the rendered document, from zero.</param>
/// <param name="Heading">The heading text, or null when the view had no source to read it from.</param>
/// <param name="Status">The folder's word for the status chosen, or <c>null</c> to state none —
/// a host removes the field. In a folder resting at <c>active</c>, picking <c>active</c>
/// sends null too: the resting value is never written out.</param>
public sealed record DevbookStatusChange(int BlockIndex, string? Heading, string? Status);
