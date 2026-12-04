using System.Runtime.CompilerServices;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Brain.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// The Brain's corpus profile: how Devbook's builder reads the Brain folder
/// (local ADR 0040 §2 — Devbook supplies the hook, the Brain conforms). It reads
/// the folders its conventions file declares and discovers, writes a
/// <c>brain</c> fingerprint line, lists placeholders, applies no devbook folder
/// convention, keeps <c>repo:</c> links, and adds the note fields.
/// </summary>
public sealed class BrainCorpusProfile : DevbookCorpusProfile
{
    private static readonly IReadOnlyCollection<string> LinkLists = Array.AsReadOnly(["repos", "tasks", "roadmap"]);

    /// <summary>
    /// A <c>tasks</c>, <c>roadmap</c> or <c>repos</c> list holds the same values in the
    /// Brain's database whether the note writes it as a flow list or as a block list
    /// (<c>.devbook/domain/brain/domain.invariants.md#cross-linking</c>, local ADR 0079).
    /// The effect is those three named in <see cref="BlockListFields"/>, which Devbook's
    /// builder hands its parse to read block items for.
    /// </summary>
    public static readonly Effect LinkIsReadBackInEitherListStyle =
        Rule.Effect("brain.cross-linking.link-is-read-back-in-either-list-style");

    /// <summary>
    /// A note sits in exactly one area: the <c>para</c> its block names instead, else
    /// the top folder it sits in; a heading carries one only when its own block names
    /// one (<c>.devbook/domain/brain/domain.invariants.md#knowledge-note</c>). The effect
    /// is the block's area taking the folder's place, in <see cref="ApplyNodeFields"/>,
    /// which stores one <c>para</c> per node.
    /// </summary>
    public static readonly Effect NoteSitsInOneArea =
        Rule.Effect("brain.knowledge-note.note-sits-in-one-area");

    // Declared after the rules, so a constructor that one day reads them finds them set.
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
    public override IReadOnlyCollection<string> BlockListFields
    {
        get
        {
            var fields = new StrongBox<IReadOnlyCollection<string>>([]);
            LinkIsReadBackInEitherListStyle.Apply(fields, LinkLists, static (read, lists) => read.Value = lists);
            return fields.Value!;
        }
    }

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

        var para = new StrongBox<string?>(folder);
        NoteSitsInOneArea.Apply(para, node, static (area, named) =>
        {
            if (named.Has("para")) area.Value = named.Scalar("para");
        });
        if (!string.IsNullOrEmpty(para.Value)) node.AddAttribute("para", [para.Value]);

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
