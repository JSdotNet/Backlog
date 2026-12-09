namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// The Events collection over the Brain folder
/// (<c>.devbook/domain/brain/features.md#events</c>, local ADR 0076 §3): every
/// <c>conference-session</c> note wherever it is filed and the <c>conference</c>
/// notes they name. Read only: it changes no file.
/// </summary>
public interface IBrainEvents
{
    /// <summary>Every conference note and session in the Brain, the hidden ones —
    /// under a deeper ignored folder such as <c>archive/processed</c> — marked so,
    /// none from a top folder <c>CONVENTIONS.md</c> ignores. Empty while the Brain
    /// is not set up.</summary>
    Task<BrainEventsRead> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>The image <paramref name="target"/> names relative to the session
    /// note at <paramref name="sessionPath"/>, as a <c>data:</c> URI; null when the
    /// path leaves the Brain, names no image there, or cannot be read now, so the
    /// view draws the placeholder.</summary>
    Task<string?> ReadPhotoAsync(string sessionPath, string target, CancellationToken cancellationToken = default);

    /// <summary>Opens that image outside the app, in what the machine opens images
    /// with. Null when it opened; else why not, in words.</summary>
    Task<string?> OpenPhotoAsync(string sessionPath, string target, CancellationToken cancellationToken = default);
}
