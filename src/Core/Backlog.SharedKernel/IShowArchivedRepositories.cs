namespace Backlog.SharedKernel;

/// <summary>
/// Show archived (local ADR 0029, §3): the person's choice, kept on this device and never
/// synced, to see archived repositories where they are otherwise hidden — the header's
/// repository scope, the Board's columns and the repository pickers. It changes what is
/// shown, never what is archived.
/// A host that composes no answer leaves the readers on the default, off.
/// </summary>
public interface IShowArchivedRepositories
{
    /// <summary>Whether archived repositories are shown: off until turned on on this
    /// device.</summary>
    bool Shown { get; }

    /// <summary>Remembers the choice on this device. Raises <see cref="Changed"/> only
    /// when it is a change.</summary>
    void SetShown(bool shown);

    /// <summary>Raised after <see cref="Shown"/> changed, and only then.</summary>
    event Action? Changed;
}
