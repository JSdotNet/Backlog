namespace Backlog.UI.Components.Layout;

/// <summary>
/// A version of a file worth comparing the one on screen against. A record, not a
/// callback, because reading a version is the host's.
/// </summary>
/// <param name="Id">Stable within the list, and what a selection is remembered
/// by. Not shown.</param>
/// <param name="Label">What the reader calls this version — "As opened", "Last
/// commit": a version, not an instruction.</param>
/// <param name="Text">The file as that version has it. Null with a reason in
/// <see cref="Unavailable"/> is a settled "there is no such version"; null with
/// no reason is the host not having answered yet, and the view keeps offering the
/// comparison, because the press is what produces the answer.</param>
/// <param name="Unavailable">Why there is nothing to compare against, in the
/// reader's terms — not an empty file. Shown in place of the comparison; null when there
/// is one, or while the answer is awaited.</param>
public sealed record FileCompareBaseline(
    string Id,
    string Label,
    string? Text = null,
    string? Unavailable = null);
