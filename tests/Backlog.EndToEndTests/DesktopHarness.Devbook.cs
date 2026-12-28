using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Backlog.EndToEndTests;

/// <summary>
/// A repository's devbook in a Devbook window: an Architecture chapter, and the
/// remarks a reader leaves on that chapter's blocks.
///
/// <para>Remarks are the person's own data, kept in the app's database (local ADR
/// 0087 §8) and never in the chapter file, so leaving one changes no file in any
/// repository. The database is the shared <c>Backlog.Debug</c> workspace, so a
/// scenario only ever touches the remarks it created.</para>
/// </summary>
internal sealed partial class DesktopHarness
{
    /// <summary>Shows a repository's devbook in a Devbook window, which here is this tab
    /// on its address: the window opens on no repository, and its chip picks one.</summary>
    /// <remarks>Decision: local ADR 0098 §9</remarks>
    public async Task ShowDevbookAsync(string alias)
    {
        await OpenWindowAsync("devbook");
        await PressScopeChipAsync(
            Page.GetByTestId("surface-window-scope-option").Filter(new LocatorFilterOptions { HasTextRegex = new Regex($"^\\s*{Regex.Escape(alias)}\\s*$") }));
        await DevbookPane.WaitForAsync();
    }

    /// <summary>The Architecture chapter the Devbook shows.</summary>
    public ILocator ArchitectureChapter => Page.GetByTestId("arc42-chapter-file");

    /// <summary>Waits until the open Architecture chapter has shown a sentence at every look for
    /// three seconds, and fails when that takes longer than thirty.</summary>
    /// <remarks>One look is not enough: the window can draw the right chapter and then fall back
    /// to another. A look without the sentence starts the three seconds again rather than
    /// failing, since a redraw may blank the chapter for a moment.</remarks>
    public async Task ExpectArchitectureChapterStaysOnAsync(string sentence)
    {
        var showing = ArchitectureChapter.Filter(new LocatorFilterOptions { HasText = sentence });
        var name = ArchitectureChapter.Locator(".file-view__name");
        var held = new Stopwatch();
        var open = "no chapter";
        await Polling.WaitUntilAsync(
            async () =>
            {
                // AllInnerTexts, because InnerText waits for a chapter that is not there.
                open = (await name.AllInnerTextsAsync()).FirstOrDefault() ?? "no chapter";
                if (await showing.CountAsync() == 0) held.Reset();
                else held.Start();
                return held.Elapsed >= TimeSpan.FromSeconds(3);
            },
            () => $"The open chapter did not stay on '{sentence}'. Open at the last look: '{open}'.",
            TimeSpan.FromSeconds(30));
    }

    /// <summary>Opens one Architecture chapter of the shown repository the way a
    /// reader does: from the architecture surface's left navigation, by the title it
    /// lists the chapter under. The surface owns the navigation for this section, so
    /// the pane draws no menu of its own there (local ADR 0090 §1). Its arc42 group lists
    /// every chapter under its heading, so the line is there to press.</summary>
    public async Task OpenArchitectureChapterAsync(Regex title)
    {
        await OpenAreaAsync("Architecture");

        var chapter = DevbookPane.GetByTestId("arc42-surface-chapter").Filter(new LocatorFilterOptions { HasTextRegex = title }).First;
        await Interactive.ClickAsync(chapter, ArchitectureChapter.Filter(new LocatorFilterOptions { HasTextRegex = title }));
    }

    /// <summary>The ids of the remarks drawn on the open chapter.</summary>
    public async Task<IReadOnlySet<string>> RemarkIdsAsync() =>
        (await ArchitectureChapter.Locator("[data-testid^='markdown-comment-body-']")
            .EvaluateAllAsync<string[]>("items => items.map(i => i.dataset.testid.substring('markdown-comment-body-'.length))"))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>One remark, by its id.</summary>
    public ILocator Remark(string id) => ArchitectureChapter.Locator($"[data-testid='markdown-comment-body-{id}']");

    /// <summary>One of a remark's controls — <c>edit</c>, <c>resolve</c>,
    /// <c>ai-resolve</c>, <c>delete</c>. The box a remark is written in has none:
    /// Enter, Tab or leaving it keeps the text, Escape abandons it.</summary>
    public ILocator RemarkControl(string id, string control) =>
        ArchitectureChapter.Locator($"[data-testid='markdown-comment-{control}-{id}']");

    /// <summary>The comment button components.js floats beside a selection. It
    /// is put on the page itself rather than inside the chapter, so it is found
    /// on the page.</summary>
    public ILocator SelectionCommentButton => Page.GetByTestId("markdown-selection-comment");

    /// <summary>Selects the text of one block of the open chapter, the way a
    /// reader dragging across it would leave the selection.</summary>
    public Task SelectBlockTextAsync(int block) =>
        ArchitectureChapter.Locator($".md-block-row[data-block='{block}'] > .md-block").EvaluateAsync(
            """
            el => {
                const range = document.createRange();
                range.selectNodeContents(el.firstElementChild ?? el);
                const selection = window.getSelection();
                selection.removeAllRanges();
                selection.addRange(range);
            }
            """);

    /// <summary>The selection as a remark keeps it for its quote: read the way
    /// components.js reads it, each item, cell or paragraph apart from the next,
    /// then shaped as <c>DevbookAnnotation.QuoteOf</c> shapes it — whitespace
    /// collapsed, trimmed, and cut to 299 characters and an ellipsis past 300,
    /// never between a surrogate pair.</summary>
    public Task<string> SelectedQuoteAsync() =>
        Page.EvaluateAsync<string>(
            """
            () => {
                const selection = window.getSelection();
                if (!selection || selection.rangeCount === 0) return '';
                const fragment = selection.getRangeAt(0).cloneContents();
                fragment.querySelectorAll('p, li, dt, dd, h1, h2, h3, h4, h5, h6, tr, td, th, pre, blockquote, div, br')
                    .forEach(node => node.after(' '));
                const text = (fragment.textContent ?? '').replace(/\s+/g, ' ').trim();
                if (text.length <= 300) return text;
                const cut = text.charCodeAt(298) >= 0xD800 && text.charCodeAt(298) <= 0xDBFF ? 298 : 299;
                return text.slice(0, cut) + '…';
            }
            """);

    /// <summary>What is on top at the centre of an element — the element itself
    /// or something inside it, unless another element intercepts the pointer
    /// there. Logged beside a failure, so it names the interceptor.</summary>
    public async Task<string> TopmostAtCentreAsync(ILocator target) =>
        await target.EvaluateAsync<string>(
            """
            el => {
                const box = el.getBoundingClientRect();
                const top = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                if (!top) return 'nothing (off screen)';
                const owner = top.closest('[data-testid]');
                return (top === el || el.contains(top) ? 'itself' : 'INTERCEPTED by') + ' <' + top.tagName.toLowerCase()
                    + ' class="' + top.className + '"> in [data-testid=' + (owner ? owner.dataset.testid : '-') + ']';
            }
            """);

    /// <summary>The widths that decide the margin layout, for the run log.</summary>
    public Task<string> RemarkLayoutAsync() =>
        ArchitectureChapter.EvaluateAsync<string>(
            """
            view => {
                const row = view.querySelector('.md-view--margin .md-block-row');
                return 'file-view ' + Math.round(view.getBoundingClientRect().width) + 'px'
                    + (row ? ', row ' + getComputedStyle(row).display + ' ' + getComputedStyle(row).gridTemplateColumns : ', no margin row');
            }
            """);
}
