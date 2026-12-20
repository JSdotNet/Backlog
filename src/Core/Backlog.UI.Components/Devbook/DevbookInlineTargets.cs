using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

using Microsoft.AspNetCore.Components;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// What a reference written in the prose of a knowledge document renders as, as one
/// answer the whole product shares.
/// <para>Here rather than in <c>MarkdownView</c> because the arc42 fallback and the design
/// sections render through <see cref="MarkdownRender"/> too; a panel supplies only the
/// document on screen and what to do when a reader follows a reference.</para>
/// </summary>
public static class DevbookInlineTargets
{
    /// <summary>
    /// The hook for a document at <paramref name="documentPath"/>. Never null: whether this
    /// is a knowledge document is the caller's call, made once in <c>MarkdownView</c>.
    /// </summary>
    /// <param name="documentPath">The repository-relative path of the document, carrying its
    /// area folder, which relative links resolve against; a host whose path is area-relative
    /// normalises it first. Null leaves relative links unfollowable rather than guessed.</param>
    /// <param name="hrefFor">The host's route for a reference, when it has one.</param>
    /// <param name="onNavigate">Raised with the reference a reader followed.</param>
    /// <param name="images">What draws a chapter's addressed images, when the host has it.</param>
    /// <param name="reviewFolder">The review folder the document is read in, whose own pages
    /// its links may then reach; null for a document read in a devbook section.</param>
    public static MarkdownRender.MarkdownInlineTarget For(
        string? documentPath,
        Func<DevbookReference, string?>? hrefFor,
        EventCallback<DevbookReference> onNavigate,
        IDevbookImageSource? images = null,
        string? reviewFolder = null) =>
        (target, text, kind) => Draw(target, text, kind, documentPath, hrefFor, onNavigate, images, reviewFolder);

    /// <summary>
    /// What one code span, link or image draws. Null leaves it to <see cref="MarkdownRender"/>'s
    /// own rule: a span that names no chapter, and a link, or an image <paramref name="images"/>
    /// does not claim, whose target names a scheme. The image file is never read here: that would
    /// put a disk read inside a render pass.
    /// </summary>
    /// <remarks>Rule: .devbook/design/content-editing.md#references-in-a-devbook-chapter</remarks>
    private static RenderFragment? Draw(
        string target,
        string text,
        MarkdownInlineKind kind,
        string? documentPath,
        Func<DevbookReference, string?>? hrefFor,
        EventCallback<DevbookReference> onNavigate,
        IDevbookImageSource? images,
        string? reviewFolder)
    {
        // Asked and answered before a reference is looked for at all, because an
        // image never becomes one. `![the model](domain.md)` is an author writing
        // one syntax and meaning the other, and turning it into the control a link
        // would have become would be this deciding what they meant.
        if (kind is MarkdownInlineKind.Image)
        {
            // A host that resolves scenario screenshots answers first; every image
            // it does not claim keeps the rule below.
            if (images?.Image(target, text, documentPath) is { } image) return image;

            return LinkSchemes.NamesScheme(target) ? null : Inert(builder => builder.AddContent(0, text), "md-image--inert");
        }

        var reference = kind is MarkdownInlineKind.Link
            ? DevbookReference.ParseDevbookPath(target, documentPath, reviewFolder)
            : DevbookReference.ParseDevbookPath(target);

        if (reference is not null)
        {
            // The author's own wording wherever they wrote any: a link brings words
            // chosen to read in the sentence, and printing the path over them would
            // lose what they were saying. A code span is its own path, and so is a
            // link whose words are its target: neither brings words of its own, so
            // it reads as the chapter's name, with the path on the tooltip a
            // reader can still check. Only when it can be followed, though — an
            // inert reference has no tooltip to hover onto, and a name would hide
            // the one thing a reader could look up.
            var href = hrefFor?.Invoke(reference);
            var followable = !string.IsNullOrWhiteSpace(href) || onNavigate.HasDelegate;
            var label = !string.Equals(target, text, StringComparison.Ordinal) ? text
                : followable ? reference.Name
                : null;
            return Link(reference, label, href, onNavigate);
        }

        if (kind is not MarkdownInlineKind.Link || LinkSchemes.NamesScheme(target)) return null;

        return Inert(MarkdownRender.LinkWords(text), "md-link--inert");
    }

    private static RenderFragment Link(
        DevbookReference reference,
        string? text,
        string? href,
        EventCallback<DevbookReference> onNavigate) => builder =>
    {
        builder.OpenComponent<DevbookReferenceLink>(0);
        builder.AddComponentParameter(1, nameof(DevbookReferenceLink.Reference), reference);
        builder.AddComponentParameter(2, nameof(DevbookReferenceLink.Text), text);
        builder.AddComponentParameter(3, nameof(DevbookReferenceLink.Href), href);
        builder.AddComponentParameter(4, nameof(DevbookReferenceLink.OnNavigate), onNavigate);
        builder.CloseComponent();
    };

    /// <summary>The words with no destination behind them. The class is the
    /// caller's because <see cref="MarkdownRender"/> already draws both shapes —
    /// <c>md-link--inert</c> for a link it will not follow, <c>md-image--inert</c>
    /// for a picture it will not fetch — and a reader should meet the same two
    /// here rather than a third of this file's own.</summary>
    private static RenderFragment Inert(RenderFragment words, string className) => builder =>
    {
        builder.OpenElement(0, "span");
        builder.AddAttribute(1, "class", className);
        builder.AddContent(2, words);
        builder.CloseElement();
    };
}
