namespace Backlog.UI.Components.Devbook;

/// <summary>One row of a <see cref="ScenarioPartChecklist"/>.</summary>
/// <param name="Title">The part's heading.</param>
/// <param name="State"><c>passed</c>, <c>failed</c>, <c>stale</c> or
/// <c>never-run</c> — a run's <c>not-run</c> reads as never run.</param>
/// <param name="Stem">The journey's anchor in its scenarios file, or null: the name its
/// run folder, spec and screenshot paths share, so the row reads as its evidence.</param>
/// <param name="LastRun">When the part last ran, already formatted, or null for
/// never.</param>
/// <param name="Reference">The part as <c>&lt;scenarios file&gt;#&lt;part&gt;</c>, for its
/// tooltip and its opener, or null.</param>
/// <param name="FailedStep">The 1-based step the last run stopped on, for a failed
/// part whose run recorded one; the row ignores it for any other state.</param>
public sealed record ScenarioChecklistPart(
    string Title,
    string State,
    string? Stem,
    string? LastRun,
    string? Reference,
    int? FailedStep = null)
{
    internal string Key => Reference ?? $"{Stem}#{Title}";
}
