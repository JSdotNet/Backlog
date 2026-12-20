namespace Backlog.Modules.Brain.Abstractions;

/// <summary>Show hidden: the person's per-device choice to see the Brain's ignored and dot-folders as tabs marked hidden; it never changes which
/// folders are areas. A host that composes none leaves the pane on the default, off.</summary>
/// <remarks>Rule: local ADR 0092 §2. Not on <see cref="IBrainSettings"/>, whose change reloads the Brain: the host keeps it in its per-device shell navigation file.</remarks>
public interface IBrainShowHidden
{
    /// <summary>Whether the hidden folders are shown: off until turned on on this
    /// device.</summary>
    bool Shown { get; }

    /// <summary>Remembers the choice on this device. Raises <see cref="Changed"/>
    /// only when it is a change.</summary>
    void SetShown(bool shown);

    /// <summary>Raised after <see cref="Shown"/> changed, and only then.</summary>
    event Action? Changed;
}
