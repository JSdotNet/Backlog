namespace Backlog.Modules.Brain.Abstractions;

/// <summary>Where the person's Brain lives: one folder per user, outside every repository (local ADR 0092 §1). <see cref="BrainFolder"/> is null
/// until somebody picks one, and every reader treats null as "the Brain is not set up yet", not as an error.</summary>
/// <remarks>Setting: .devbook/domain/brain/context.md#brain-folder (no default; kept out of the folder it names).</remarks>
public interface IBrainSettings
{
    /// <summary>The Brain folder's full path, or null while none is set.</summary>
    string? BrainFolder { get; }

    /// <summary>Whether a Brain folder has been set.</summary>
    bool IsSet => BrainFolder is not null;

    /// <summary>Points the Brain at <paramref name="path"/>, or clears it when the
    /// path is blank. Answers why the path cannot be used rather than throwing: a
    /// path typed into a settings field is an ordinary thing to get wrong.</summary>
    string? TrySetBrainFolder(string? path);

    /// <summary>Raised after <see cref="BrainFolder"/> changes, so the chip that
    /// reads <see cref="BrainSetup.SetUpLabel"/> and the Devbook pane on the Brain
    /// can follow without a restart.</summary>
    event Action? Changed;
}
