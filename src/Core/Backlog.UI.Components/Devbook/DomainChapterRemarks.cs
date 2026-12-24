using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

using Microsoft.AspNetCore.Components;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// The person's remarks on the chapter files a Domain view page draws, and the host's
/// ways to write them, so a card shows and takes its chapter's remarks without reading a
/// store. The host reads each file's remarks once and cascades this beside
/// <see cref="DomainChapterLinks"/>. Unset, or with no callbacks, the cards only read.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
public sealed class DomainChapterRemarks
{
    private readonly IReadOnlyList<DomainRemarkedFile> _files = [];
    private readonly Dictionary<string, DomainRemarkedFile> _byKey = new(StringComparer.Ordinal);

    /// <summary>No files, no remarks, nothing to write with.</summary>
    public static DomainChapterRemarks None { get; } = new();

    /// <summary>The chapter files and the remarks shown on each, the first entry for a
    /// path standing when two spell it alike.</summary>
    public IReadOnlyList<DomainRemarkedFile> Files
    {
        get => _files;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _files = value;
            foreach (var file in value) _byKey.TryAdd(Key(file.Path), file);
        }
    }

    /// <summary>Raised with the file, the block a remark is started on and the words it
    /// quotes. Unset while the repository is archived.</summary>
    public EventCallback<DomainRemarkStart> OnAdd { get; init; }

    /// <summary>Raised with the id of a remark resolved or reopened.</summary>
    public EventCallback<string> OnResolve { get; init; }

    /// <summary>Raised with an edited remark; the host edits by id and body alone, its
    /// index being its place on the card, not in the file.</summary>
    public EventCallback<MarkdownComment> OnEdit { get; init; }

    /// <summary>Raised with a reply a reader posts.</summary>
    public EventCallback<MarkdownCommentReplied> OnReply { get; init; }

    /// <summary>Raised with the id of a remark deleted.</summary>
    public EventCallback<string> OnDelete { get; init; }

    /// <summary>Whether the cards only read: the host bound no way to add a remark.</summary>
    public bool ReadOnly => !OnAdd.HasDelegate;

    /// <summary>The remarks on the chapter <paramref name="reference"/> names, in either
    /// spelling of the domain folder; null when its file or heading is not here, or when
    /// an excluded chapter is the whole file asked for.</summary>
    /// <param name="reference">The chapter, as <c>path#anchor</c>, or a file's path alone
    /// for the whole file, its title included.</param>
    /// <param name="excluding">Chapters inside it whose remarks are left out, because
    /// their own threads stand on the same page; a reference to the chapter itself, to
    /// another file or to a heading outside it leaves nothing out.</param>
    public DomainChapterRemarksOn? On(string? reference, IEnumerable<string>? excluding = null)
    {
        if (Chapter(reference) is not var (file, range)) return null;

        // A chapter is not inside itself, but one that starts a file is inside the file.
        var apart = Inside(file, range, excluding, own: reference!.Contains('#', StringComparison.Ordinal) ? range.Heading : null);
        if (apart.Contains(range)) return null;

        // An orphan anchors nowhere, so it is on no card; As written still shows it. A
        // read-only card leaves an empty draft out: MarkdownView would open it in an
        // editor whose save goes nowhere.
        var comments = file.Comments
            .Where(comment => !ReadOnly || DomainChapterRemarksOn.IsSaid(comment))
            .Where(comment => MarkdownRemarkedPassages.AnchorOf(file.Blocks, comment) is { } index
                && range.Contains(index)
                && !apart.Any(sub => sub.Contains(index)))
            .ToList();

        return new DomainChapterRemarksOn(file.Path, file.Blocks, range.Heading, comments);
    }

    /// <summary>A remark started on the chapter <paramref name="reference"/> names, quoting
    /// <paramref name="words"/>: on the block that holds them
    /// (<see cref="DomainChapterRange.BlockHolding"/>), or on the heading with no words.
    /// Null when the chapter is not here.</summary>
    public DomainRemarkStart? StartOn(string? reference, string? words = null)
    {
        if (Chapter(reference) is not var (file, range)) return null;

        var quote = string.IsNullOrWhiteSpace(words) ? null : words;
        return new DomainRemarkStart(file.Path, new MarkdownCommentStart(range.BlockHolding(file.Blocks, quote), quote));
    }

    /// <summary>What the element a card stands on wears as <c>data-remark-chapter</c>, the
    /// scope of its add icon and of a selection in it: <paramref name="reference"/>, or null
    /// when no remark can be started on that chapter.</summary>
    public string? RegionOf(string? reference) => !ReadOnly && Chapter(reference) is not null ? reference : null;

    /// <summary>The file and blocks of the chapter <paramref name="reference"/> names.</summary>
    private (DomainRemarkedFile File, DomainChapterRange Range)? Chapter(string? reference)
    {
        if (reference is not { Length: > 0 }) return null;

        var hash = reference.IndexOf('#');
        if (!_byKey.TryGetValue(Key(hash < 0 ? reference : reference[..hash]), out var file)) return null;

        var range = hash < 0 ? DomainChapterRange.Whole(file.Blocks) : DomainChapterRange.In(file.Blocks, reference[(hash + 1)..], file.Lines);
        return range is { } found ? (file, found) : null;
    }

    /// <summary>The ranges of <paramref name="excluding"/> that are sub-chapters of
    /// <paramref name="range"/> in <paramref name="file"/>, without the one headed at
    /// <paramref name="own"/>.</summary>
    private static List<DomainChapterRange> Inside(DomainRemarkedFile file, DomainChapterRange range, IEnumerable<string>? excluding, int? own)
    {
        var inside = new List<DomainChapterRange>();
        if (excluding is null) return inside;

        var key = Key(file.Path);
        foreach (var each in excluding)
        {
            var hash = each?.IndexOf('#') ?? -1;
            if (hash < 0 || !string.Equals(Key(each![..hash]), key, StringComparison.Ordinal)) continue;
            if (DomainChapterRange.In(file.Blocks, each[(hash + 1)..], file.Lines) is { } sub
                && sub.Heading != own
                && range.Contains(sub.Heading))
            {
                inside.Add(sub);
            }
        }

        return inside;
    }

    private static string Key(string path) => DomainUnits.Normalize(path);
}

/// <summary>One chapter file of the page and the remarks shown on it.</summary>
/// <param name="Path">The file as the host's store keys its remarks; handed back on
/// <see cref="DomainChapterRemarks.OnAdd"/> as it is.</param>
/// <param name="Blocks">The whole file's blocks, the list a remark's index counts in.</param>
/// <param name="Comments">The remarks on the file, anchored to <paramref name="Blocks"/>.</param>
/// <param name="Text">The text <paramref name="Blocks"/> were parsed from, or null: given,
/// a chapter is found by the anchor its heading has as written, the one a card's
/// reference carries.</param>
public sealed record DomainRemarkedFile(string Path, IReadOnlyList<MdBlock> Blocks, IReadOnlyList<MarkdownComment> Comments, string? Text = null)
{
    /// <summary><see cref="Text"/> split into lines as the Markdown parser splits it, so a
    /// block's source line indexes it; null without a text.</summary>
    internal IReadOnlyList<string>? Lines { get; } = Text?.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}

/// <summary>A remark a card starts.</summary>
/// <param name="Path">The file's <see cref="DomainRemarkedFile.Path"/>.</param>
/// <param name="Start">The block it goes against, by its index in the whole file.</param>
public sealed record DomainRemarkStart(string Path, MarkdownCommentStart Start);

/// <summary>The remarks on one chapter, as its card shows them.</summary>
/// <param name="Path">The chapter's file, as the store keys it.</param>
/// <param name="FileBlocks">The whole file's blocks.</param>
/// <param name="HeadingIndex">The chapter heading's index in <paramref name="FileBlocks"/>,
/// where a remark started on the card goes unless a block holds the words selected.</param>
/// <param name="Comments">The remarks whose block lies in the chapter, file-indexed.</param>
public sealed record DomainChapterRemarksOn(
    string Path,
    IReadOnlyList<MdBlock> FileBlocks,
    int HeadingIndex,
    IReadOnlyList<MarkdownComment> Comments)
{
    /// <summary>How many said remarks are open; a draft nobody has typed into yet is not
    /// a remark, as in the read view's header and the Devbook menu's tally.</summary>
    public int Open => Comments.Count(comment => IsSaid(comment) && !comment.Resolved);

    /// <summary>How many said remarks are resolved.</summary>
    public int Resolved => Comments.Count(comment => IsSaid(comment) && comment.Resolved);

    /// <summary>Whether <paramref name="comment"/> has something said in it.</summary>
    internal static bool IsSaid(MarkdownComment comment) => !string.IsNullOrWhiteSpace(comment.Body);
}

/// <summary>What a card's remark control draws where it stands.</summary>
public enum DomainCardRemarksShape
{
    /// <summary>The remark mark alone, where the card's Brain notes badge sits: beside
    /// a card that is a button, never inside it.</summary>
    Mark,

    /// <summary>The remarked passages with their threads, where the card's From your
    /// Brain box sits; nothing while the chapter has no remark.</summary>
    Thread,

    /// <summary>The icon that starts a remark, beside the card's heading or its first text
    /// and never inside another button; nothing while the cards only read.</summary>
    Add
}
