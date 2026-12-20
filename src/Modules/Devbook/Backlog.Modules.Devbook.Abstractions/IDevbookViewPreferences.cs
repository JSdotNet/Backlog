namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// How this reader last had the Devbook pane drawn, where a choice about the view has to
/// outlive the pane. Per device and never synced, as the roadmap's view choices are (local ADR 0096 §11). A host that composes
/// none holds the choice for the life of the pane.
/// </summary>
public interface IDevbookViewPreferences
{
    /// <summary>Whether the reader dismissed the ways-to-move hint the C4 zoom navigation shows
    /// the first time it opens.</summary>
    bool C4ZoomHintDismissed { get; }

    /// <summary>Remembers the hint as dismissed on this device.</summary>
    void DismissC4ZoomHint();
}
