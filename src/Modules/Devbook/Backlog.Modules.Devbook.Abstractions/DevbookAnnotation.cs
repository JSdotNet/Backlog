using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// A remark a person left against one block of a Devbook chapter — the record behind
/// the <c>MarkdownComment</c> a read view draws — addressed by repository alias and
/// chapter path, anchored by block index and <see cref="BlockHash"/>. An empty
/// <see cref="Body"/> is a draft; <see cref="Branch"/> is null for the default branch;
/// <see cref="Quote"/> is the selected passage (<see cref="QuoteOf"/>), context only, never the anchor.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#remark (local ADR 0087 §8)</remarks>
public sealed record DevbookAnnotation(
    Guid Id,
    string RepositoryAlias,
    string ChapterPath,
    int BlockIndex,
    string Body,
    string Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool Resolved = false,
    DateTimeOffset? DeletedAt = null,
    string? BlockHash = null,
    DevbookAnnotationKind Kind = DevbookAnnotationKind.Comment,
    string? Branch = null,
    string? Quote = null) : IAggregateRoot
{
    /// <summary>The longest <see cref="Quote"/> a remark keeps, the ellipsis included: about
    /// three lines of a remark card, which is all the card shows of it.</summary>
    public const int QuoteLength = 300;

    /// <summary>
    /// The one shape a quote is kept in, whatever a view sent: whitespace runs collapse to a
    /// single space, the ends are trimmed, and text past <see cref="QuoteLength"/> is cut to
    /// one character short of it with an ellipsis added. A selection with no words in it is
    /// no quote at all.
    /// </summary>
    public static string? QuoteOf(string? selected)
    {
        if (string.IsNullOrWhiteSpace(selected)) return null;

        var quote = string.Join(' ', selected.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (quote.Length <= QuoteLength) return quote;

        // Never between the two halves of a surrogate pair: a lone half is not text,
        // and the wire refuses it.
        var cut = QuoteLength - 1;
        if (char.IsHighSurrogate(quote[cut - 1])) cut--;

        return string.Concat(quote.AsSpan(0, cut), "…");
    }

    /// <summary>One spelling for "the default branch": a blank name is none, and a
    /// named one is trimmed. Every store keys a remark's branch through this, so a
    /// caller holding <c>""</c> and one holding null ask the same question.</summary>
    public static string? BranchKey(string? branch) =>
        string.IsNullOrWhiteSpace(branch) ? null : branch.Trim();

    /// <summary>Whether this remark can be re-anchored at all.
    /// <para>
    /// A remark made before anchoring carried a hash — and one on a block with
    /// no text to digest — has none, and can only be believed rather than
    /// checked. That is exactly the behaviour it already had, so nothing on
    /// disk or on another device needs migrating for the hash to be safe to
    /// add.
    /// </para>
    /// </summary>
    public bool IsAnchored => !string.IsNullOrEmpty(BlockHash);

    /// <summary>A remark nobody has typed into yet.</summary>
    public bool IsDraft => DeletedAt is null && string.IsNullOrWhiteSpace(Body);

    /// <summary>Not deleted. Drafts count as live: they are on screen.</summary>
    public bool IsLive => DeletedAt is null;
}
