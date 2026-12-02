using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Infrastructure.Brain;

/// <summary>
/// The Brain's corpus profile: how Devbook's builder reads the Brain folder
/// (local ADR 0040 §2 — Devbook supplies the hook, the Brain conforms). It reads
/// the folders its conventions file declares and discovers, writes a
/// <c>brain</c> fingerprint line, lists placeholders, applies no devbook folder
/// convention, keeps <c>repo:</c> links, and adds the note fields.
/// </summary>
public sealed class BrainCorpusProfile : DevbookCorpusProfile
{
    public static BrainCorpusProfile Instance { get; } = new();

    private BrainCorpusProfile()
    {
    }

    /// <summary>The tag, and with it the profile's version: changing it rebuilds
    /// every Brain database once, so a field the profile starts storing reaches
    /// notes nobody touched. <c>-2</c> added <c>life</c> (local ADR 0076 §1);
    /// <c>-3</c> gave a lens folder's notes its life whatever its name (§2).</summary>
    public override string? FingerprintTag => "brain-3";

    private readonly Lock _lensGate = new();
    private (string Root, DateTime Written, IReadOnlyList<BrainLensFolder> Lens)? _lens;

    public override bool ReadsCloudPlaceholders => true;

    public override bool HasFolderConventions => false;

    public override bool ReadsCrossCorpusLinks => true;

    /// <summary>The lists a note names its links in, read in either list style:
    /// the link writer keeps a block list one (local ADR 0052 §1), so the index
    /// reads it back — <c>BLOCK_LIST_FIELDS</c> in <c>tools/devbook/brain.mjs</c>.</summary>
    public override IReadOnlyCollection<string> BlockListFields { get; } = ["repos", "tasks", "roadmap"];

    /// <summary>The areas <see cref="BrainConventions.Read"/> resolves, in tab
    /// order, of those that are folders on disk — the set the pane's tabs show and
    /// <c>tools/devbook/brain.mjs</c> reads.</summary>
    public override IReadOnlyList<string>? Folders(string root) =>
        BrainConventions.Read(root)
            .Select(area => area.Folder)
            .Where(folder => Directory.Exists(Path.Combine(root, folder)))
            .ToArray();

    /// <summary>The conventions file: declaring an area changes what is read
    /// before any file under it does.</summary>
    public override IEnumerable<string> ExtraInputs(string root) => [BrainConventions.FileName];

    /// <summary>
    /// A note's <c>para</c> — its folder unless the block names one, and then the
    /// block's, so a block naming an empty one gets none rather than the folder; a
    /// heading carries one only when its block says so — and the <c>repos</c> and
    /// <c>tasks</c> it names — and, on a file, the <c>review</c> date its top block
    /// names (local ADR 0054 §6), kept as written: whether it reads as a date is
    /// <see cref="BrainReviewDateReader"/>'s question, which reports one that does
    /// not as a warning, so the build never refuses it — and, on a file, its
    /// <c>life</c> (<see cref="BrainLife.Of(string, string, IReadOnlyList{BrainLensFolder})"/>),
    /// resolved from the field, the lens folder the Brain's <c>CONVENTIONS.md</c>
    /// lists or the folders, when any gives one.
    /// </summary>
    public override void ApplyNodeFields(IDevbookNodeFields node, string? folder)
    {
        ArgumentNullException.ThrowIfNull(node);

        var para = node.Has("para") ? node.Scalar("para") : folder;
        if (!string.IsNullOrEmpty(para)) node.AddAttribute("para", [para]);

        foreach (var name in (string[])["repos", "tasks"])
        {
            var values = node.List(name);
            if (values.Count > 0) node.AddAttribute(name, values);
        }

        if (node.IsFile && node.Scalar(BrainReviewDate.Field) is { Length: > 0 } review)
        {
            node.AddAttribute(BrainReviewDate.Field, [review]);
        }

        // A file's life, its field else its folders (local ADR 0076 §1), stored
        // resolved so the lens asks the database one question per note.
        if (node.IsFile && BrainLife.Of(node.Scalar(BrainLife.Field), node.Path, LensOf(node.Root)) is { } life)
        {
            node.AddAttribute(BrainLife.Field, [life]);
        }
    }

    /// <summary>The lens folders the Brain at <paramref name="root"/> lists, read
    /// once per build rather than once per note: held while its
    /// <c>CONVENTIONS.md</c> keeps its write time.</summary>
    private IReadOnlyList<BrainLensFolder> LensOf(string? root)
    {
        if (string.IsNullOrEmpty(root)) return [];

        var written = ConventionsWritten(root);
        lock (_lensGate)
        {
            if (_lens is { } held && held.Written == written && string.Equals(held.Root, root, StringComparison.Ordinal)) return held.Lens;

            var lens = BrainConventions.ReadLens(root);
            _lens = (root, written, lens);
            return lens;
        }
    }

    private static DateTime ConventionsWritten(string root)
    {
        try
        {
            return File.GetLastWriteTimeUtc(Path.Combine(root, BrainConventions.FileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return DateTime.MinValue;
        }
    }
}
