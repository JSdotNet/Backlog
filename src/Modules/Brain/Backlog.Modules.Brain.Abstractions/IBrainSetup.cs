namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// What the Brain setup popover shows and the one write it offers
/// (<c>.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</c>): the
/// note templates in <c>_templates/</c>, whether <c>CONVENTIONS.md</c> is there,
/// the collections and the hidden folders — and <b>Create conventions</b> for a
/// Brain without one. Nothing else here changes a file.
/// </summary>
public interface IBrainSetup
{
    /// <summary>What the Brain folder holds now; <see cref="BrainSetupSummary.None"/>
    /// while no folder is set. Reads the disk off the caller's thread. Never
    /// throws for a folder that cannot be read: it reads as holding nothing.</summary>
    Task<BrainSetupSummary> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the shipped convention into the Brain folder, never
    /// overwriting a file there (<b>Create conventions</b>). Null once written;
    /// otherwise why not.</summary>
    Task<string?> CreateConventionsAsync(CancellationToken cancellationToken = default);
}

/// <summary>The Brain setup popover's reading of the folder.</summary>
/// <param name="Templates">The note templates, by file name.</param>
/// <param name="HasConventions">Whether <c>CONVENTIONS.md</c> is at the Brain's root.</param>
/// <param name="Collections">The collections the Brain has, in tab order.</param>
/// <param name="DefaultCollections">Whether they are the defaults
/// (<see cref="BrainConventions.DefaultCollections"/>) rather than declared.</param>
/// <param name="HiddenFolders">The folders <c>CONVENTIONS.md</c> lists under
/// <c>Ignore</c>, or the default ones without that section.</param>
public sealed record BrainSetupSummary(
    IReadOnlyList<BrainNoteTemplate> Templates,
    bool HasConventions,
    IReadOnlyList<BrainCollection> Collections,
    bool DefaultCollections,
    IReadOnlyList<string> HiddenFolders)
{
    /// <summary>No folder set: nothing to list.</summary>
    public static BrainSetupSummary None { get; } = new([], false, [], false, []);
}

/// <summary>One note template in the Brain's templates folder.</summary>
/// <param name="Name">The file's title heading, else its file name without the extension.</param>
/// <param name="FileName">Its file name.</param>
/// <param name="Path">Its path from the Brain's root, as the pane opens it.</param>
/// <param name="UsedBy">The collection whose type the template's <c>type</c>
/// names, which creates notes from it; null for none.</param>
public sealed record BrainNoteTemplate(string Name, string FileName, string Path, string? UsedBy);
