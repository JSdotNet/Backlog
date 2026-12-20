using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Backlog.SharedKernel.Markdown;

namespace Backlog.UI.Components.Markdown;

/// <summary>
/// The inline half of the read view — emphasis, code spans, <c>#tags</c> and links —
/// shared so a sub-item's title, rendered outside the block tree, reads the same.
/// Everything goes through the render tree's escaping and link URLs are filtered by
/// scheme (<see cref="LinkSchemes.IsNavigable"/>), so nothing typed injects markup or behaviour.
/// </summary>
public static partial class MarkdownRender
{
    /// <summary>
    /// The inlines as flat text, for the places that need a label rather than a
    /// rendering — an <c>aria-label</c> that has to name the item it acts on.
    /// </summary>
    public static string PlainText(IReadOnlyList<MdInline> parts) => string.Concat(parts.Select(part => part switch
    {
        MdText text => text.Text,
        MdStrong strong => strong.Text,
        MdEm em => em.Text,
        MdStrike strike => strike.Text,
        MdCodeSpan codeSpan => codeSpan.Text,
        MdTag tag => $"#{tag.Tag}",
        MdLink link => link.Text,
        // The alt text is the whole of what an image says to something that
        // cannot see it, which is exactly what this is for.
        MdImage image => image.Alt,
        // A label that names an item in a list somewhere below is noise in a
        // label; the mark itself carries nothing a reader needs here.
        MdFootnoteRef => string.Empty,
        _ => string.Empty
    }));

    /// <summary>
    /// A second reading of what an inline points at, offered before the default
    /// rendering: handed the target — a code span's text, or a link's or an image's
    /// URL — the words the author wrote (an image's alt text) and the inline's kind, it
    /// returns the fragment to draw instead, or <see langword="null"/> to render it as usual.
    /// </summary>
    /// <remarks>A hook, because only the caller knows its document: a chapter path in a code
    /// span opens in a devbook and is a quoted path in an entry. The kind travels because a link
    /// is written to be followed, a code span to be read, and an image is fetched unasked.</remarks>
    public delegate RenderFragment? MarkdownInlineTarget(string target, string text, MarkdownInlineKind kind);

    public static RenderFragment Inlines(IReadOnlyList<MdInline> parts) => Inlines(parts, null);

    public static RenderFragment Inlines(IReadOnlyList<MdInline> parts, MarkdownInlineTarget? target) => builder =>
    {
        var seq = 0;
        foreach (var part in parts)
        {
            switch (part)
            {
                case MdText text:
                    builder.AddContent(seq++, text.Text);
                    break;

                // All three hooked cases come first so the caller gets the refusal —
                // returning null — rather than having to reproduce the default it
                // is declining to replace.
                case MdCodeSpan codeSpan when target?.Invoke(codeSpan.Text, codeSpan.Text, MarkdownInlineKind.CodeSpan) is { } replacement:
                    builder.AddContent(seq++, replacement);
                    break;
                case MdLink hooked when target?.Invoke(hooked.Url, hooked.Text, MarkdownInlineKind.Link) is { } replacement:
                    builder.AddContent(seq++, replacement);
                    break;
                // The alt text is what an image says when the picture is not there,
                // which makes it the right thing to hand a hook that may decide the
                // picture should not be fetched at all.
                case MdImage hooked when target?.Invoke(hooked.Url, hooked.Alt, MarkdownInlineKind.Image) is { } replacement:
                    builder.AddContent(seq++, replacement);
                    break;

                case MdStrong strong:
                    Wrap(builder, ref seq, "strong", null, strong.Text);
                    break;
                case MdEm em:
                    Wrap(builder, ref seq, "em", null, em.Text);
                    break;
                case MdStrike strike:
                    Wrap(builder, ref seq, "s", null, strike.Text);
                    break;
                case MdCodeSpan codeSpan:
                    Wrap(builder, ref seq, "code", "md-inline-code", codeSpan.Text);
                    break;
                case MdTag tag:
                    Wrap(builder, ref seq, "span", "tag-chip", $"#{tag.Tag}");
                    break;
                case MdLink link when LinkSchemes.IsNavigable(link.Url):
                    builder.OpenElement(seq++, "a");
                    builder.AddAttribute(seq++, "class", "md-link");
                    builder.AddAttribute(seq++, "href", link.Url);
                    builder.AddAttribute(seq++, "target", "_blank");
                    builder.AddAttribute(seq++, "rel", "noopener noreferrer");
                    builder.AddContent(seq++, LinkWords(link.Text));
                    builder.CloseElement();
                    break;
                case MdLink link:
                    // Not a scheme we will navigate to. The text stays — the
                    // author wrote it — but it is not clickable.
                    builder.OpenElement(seq++, "span");
                    builder.AddAttribute(seq++, "class", "md-link--inert");
                    builder.AddContent(seq++, LinkWords(link.Text));
                    builder.CloseElement();
                    break;

                case MdImage image when LinkSchemes.IsNavigable(image.Url):
                    builder.OpenElement(seq++, "img");
                    builder.AddAttribute(seq++, "class", "md-image");
                    builder.AddAttribute(seq++, "src", image.Url);
                    builder.AddAttribute(seq++, "alt", image.Alt);
                    // Nothing here knows how big the picture is, and a body that
                    // reflows when one arrives is worse than one that waits.
                    builder.AddAttribute(seq++, "loading", "lazy");
                    builder.CloseElement();
                    break;

                case MdImage image:
                    // Same allow-list as a link, and for a stronger reason: a
                    // `src` fetches on its own, with no click to consent to it.
                    // The alt text is what the author meant, so it is what shows.
                    Wrap(builder, ref seq, "span", "md-image--inert", image.Alt);
                    break;

                case MdFootnoteRef reference:
                    // A real anchor, so the mark is reachable and announced, and
                    // the note it points at is one keystroke away.
                    builder.OpenElement(seq++, "sup");
                    builder.AddAttribute(seq++, "class", "md-fnref");
                    builder.AddAttribute(seq++, "id", $"fnref-{reference.Label}");
                    builder.OpenElement(seq++, "a");
                    builder.AddAttribute(seq++, "href", $"#fn-{reference.Label}");
                    builder.AddAttribute(seq++, "aria-label", $"Footnote {reference.Number}");
                    builder.AddContent(seq++, reference.Number);
                    builder.CloseElement();
                    builder.CloseElement();
                    break;
            }
        }
    };

    /// <summary>
    /// A link's words, with each code span among them drawn as inline code. The parser keeps
    /// the words as the author typed them, backticks included.
    /// </summary>
    public static RenderFragment LinkWords(string words) => builder =>
    {
        var seq = 0;
        var cursor = 0;
        foreach (Match code in CodeInWords().Matches(words))
        {
            if (code.Index > cursor) builder.AddContent(seq++, words[cursor..code.Index]);
            Wrap(builder, ref seq, "code", "md-inline-code", code.Groups[1].Value);
            cursor = code.Index + code.Length;
        }

        if (cursor < words.Length) builder.AddContent(seq, words[cursor..]);
    };

    [GeneratedRegex("`([^`\\n]+)`")]
    private static partial Regex CodeInWords();

    private static void Wrap(RenderTreeBuilder builder, ref int seq, string element, string? className, string text)
    {
        builder.OpenElement(seq++, element);
        if (className is not null) builder.AddAttribute(seq++, "class", className);
        builder.AddContent(seq++, text);
        builder.CloseElement();
    }
}

/// <summary>
/// Which inline a <see cref="MarkdownRender.MarkdownInlineTarget"/> is being asked
/// about. Three members and no more, because those are all the inlines that carry
/// a target at all: two a reader may follow, and one the browser follows for them.
/// </summary>
public enum MarkdownInlineKind
{
    /// <summary>A code span, whose target is its own text. The convention writes a
    /// reference this way, but so does everything else that wants monospace, so a
    /// caller reading one is looking at a path far less often than at a command or
    /// a single word.</summary>
    CodeSpan,

    /// <summary>A markdown link, whose target is its URL. The author wrote the
    /// syntax of a thing to be followed, which is the difference that lets a
    /// caller resolve it against the document around it.</summary>
    Link,

    /// <summary>An image, whose target is its URL and whose words are its alt
    /// text. Resolved against the document like a link is, because the author
    /// wrote a path meaning the file beside them — but the answer a caller gives
    /// is not a link's answer: a picture it cannot place is a request nobody asked
    /// for, so refusing it leaves the alt text and no <c>src</c> at all.</summary>
    Image
}
