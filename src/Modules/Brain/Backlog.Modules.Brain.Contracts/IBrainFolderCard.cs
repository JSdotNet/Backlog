namespace Backlog.Modules.Brain.Contracts;

/// <summary>
/// The Brain card on Settings › Storage (local ADR 0092 §1, local ADR 0085 §5): what a chosen folder
/// holds, and <b>Create conventions</b> for it. The Brain answers it over its folder setup, so the
/// shell's page reads and writes no file of the Brain's itself.
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#brain-folder-setup</remarks>
public interface IBrainFolderCard
{
    /// <summary>What <paramref name="folder"/> holds right now.</summary>
    BrainFolderReading Inspect(string folder);

    /// <summary>Writes whatever of the shipped convention is missing from <paramref name="folder"/>,
    /// never overwriting a file there.</summary>
    BrainConventionsWritten CreateConventions(string folder);
}

/// <summary>What the Brain card says about a folder.</summary>
/// <param name="SyncedBy">The sync product that carries it, or null for none this app recognises.</param>
/// <param name="HasReadme">Whether <c>README.md</c> is in it.</param>
/// <param name="HasConventions">Whether <c>CONVENTIONS.md</c> is in it.</param>
public sealed record BrainFolderReading(string? SyncedBy, bool HasReadme, bool HasConventions);

/// <summary>What <b>Create conventions</b> did: the files and folders it wrote (a folder ends in
/// <c>/</c>, a note template sits under <see cref="NoteTemplatesFolder"/>), the ones it left alone,
/// and why it stopped, if it did.</summary>
public sealed record BrainConventionsWritten(
    IReadOnlyList<string> Written,
    IReadOnlyList<string> Kept,
    string? Error = null)
{
    /// <summary>The folder the note templates are written into, at the Brain's root.</summary>
    public const string NoteTemplatesFolder = "_templates";
}
