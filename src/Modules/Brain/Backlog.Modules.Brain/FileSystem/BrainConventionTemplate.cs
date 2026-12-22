using Backlog.Modules.Brain.Contracts;

namespace Backlog.Modules.Brain.FileSystem;

/// <summary>The convention the app ships for a new Brain: the <c>README.md</c> and <c>CONVENTIONS.md</c> that <b>Create conventions</b> writes, and the
/// areas the second declares; reading it back is <see cref="BrainConventions"/>'s.</summary>
/// <remarks>Rule: local ADR 0092 §2. Both files are embedded (<c>Brain/Templates/</c>) rather than built from strings, so what lands in the person's
/// folder can be reviewed as the Markdown it is.</remarks>
public static class BrainConventionTemplate
{
    /// <summary>The file that marks the Brain's root, with <c>index: root</c>.</summary>
    public const string ReadmeFileName = "README.md";

    /// <summary>The file that declares the Brain's areas.</summary>
    public const string ConventionsFileName = "CONVENTIONS.md";

    private const string ResourcePrefix = "Backlog.Brain.";

    /// <summary>The PARA set, in tab order: what a Brain has when its
    /// <c>CONVENTIONS.md</c> declares no areas (local ADR 0092 §2).</summary>
    public static IReadOnlyList<BrainArea> ParaAreas => BrainConventions.Para;

    /// <summary>The shipped <c>README.md</c>.</summary>
    public static string Readme { get; } = ReadResource(ReadmeFileName);

    /// <summary>The shipped <c>CONVENTIONS.md</c>, declaring <see cref="ParaAreas"/>
    /// and listing <c>_templates</c> under <c>## Ignore</c>, the folder note
    /// templates usually live in and a Brain ignores without that section too
    /// (<see cref="BrainConventions.DefaultIgnored"/>).</summary>
    public static string Conventions { get; } = ReadResource(ConventionsFileName);

    /// <summary>The folder the note templates are written into, which the shipped
    /// <c>CONVENTIONS.md</c> lists under <c>## Ignore</c>.</summary>
    public const string NoteTemplatesFolder = BrainConventionsWritten.NoteTemplatesFolder;

    /// <summary>The note templates the app ships (local ADR 0092 §2): a meeting note,
    /// a book and a journal day, each by its file name in
    /// <see cref="NoteTemplatesFolder"/>, with a fenced <c>meta</c> block holding
    /// the fields its type carries.</summary>
    public static IReadOnlyList<(string FileName, string Content)> NoteTemplates { get; } =
    [
        .. ((string[])["meeting-note.md", "book.md", "journal.md"])
            .Select(fileName => (fileName, ReadResource(NoteTemplatesFolder + "." + fileName)))
    ];

    /// <summary>The areas a <c>CONVENTIONS.md</c> declares, in its order, or <see cref="ParaAreas"/> when it declares none (<see cref="BrainConventions.Parse"/>):
    /// the Markdown alone, with no folder discovered and nothing ignored.</summary>
    /// <remarks>A row that is not one plain folder name is skipped, not refused, so a half-typed row does not cost the rest
    /// (.devbook/domain/brain/domain.invariants.md#invariant-an-area-is-one-plain-folder-declared-once).</remarks>
    public static IReadOnlyList<BrainArea> ReadDeclaredAreas(string? conventionsMarkdown) =>
        BrainConventions.Parse(conventionsMarkdown);

    private static string ReadResource(string fileName)
    {
        var assembly = typeof(BrainConventionTemplate).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourcePrefix + fileName)
            ?? throw new InvalidOperationException($"The Brain template '{fileName}' is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);

        // One line ending, whatever the checkout used, so a scaffolded file reads
        // the same on every machine that writes one.
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
