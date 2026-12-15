namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A remark as a thread: the note, its replies under it, one resolve toggle, and
/// the header that counts the remarks and removes the resolved ones behind an
/// inline confirm.
/// </summary>
public sealed class MarkdownCommentThreadTests
{
    private static readonly IReadOnlyList<MdBlock> Blocks =
        MarkdownPreview.ParseDocument("# A heading\n\nA paragraph.\n\n- A bullet");

    private static readonly MarkdownCommentReply AgentReply = new(
        "claude/handle-remarks",
        "See [the chapter](https://example.com/c) and `domain.md`.\nA second line.",
        "2026-12-05T09:15:00Z",
        "5 Dec 2026, 10:15",
        "5 December 2026, 10:15:00 UTC+01:00");

    private static readonly MarkdownCommentReply OwnReply = new("You", "Agreed.", "2026-12-06", "6 Dec 2026", "6 December 2026");

    private static IRenderedComponent<MarkdownView> Render(
        BunitContext context,
        Action<ComponentParameterCollectionBuilder<MarkdownView>> parameters)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render(parameters);
    }

    private static MarkdownComment Threaded(bool resolved = false) =>
        new("c1", 1, "Is this the word?", "You", "today", resolved, Replies: [AgentReply, OwnReply]);

    [Fact]
    public void A_remark_draws_its_replies_oldest_first_under_the_note()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() }));

        Assert.Equal("Is this the word?", view.Find(".md-comment__body").TextContent);

        var list = view.Find("ol[aria-label='Replies']");
        var replies = list.QuerySelectorAll("li");
        Assert.Equal(2, replies.Length);
        Assert.Equal("markdown-comment-reply-c1-0", replies[0].GetAttribute("data-testid"));
        Assert.Equal("markdown-comment-reply-c1-1", replies[1].GetAttribute("data-testid"));

        // A tool's slug reads as a name and keeps the slug on its title.
        var author = replies[0].QuerySelector(".md-comment__author")!;
        Assert.Equal("claude/handle-remarks", author.GetAttribute("title"));
        Assert.Equal("You", replies[1].QuerySelector(".md-comment__author")!.TextContent);
        Assert.NotNull(replies[0].QuerySelector("svg[aria-hidden='true']"));
    }

    [Fact]
    public void A_reply_time_carries_the_stored_instant_and_shows_the_readable_one()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() }));

        var time = view.Find("[data-testid='markdown-comment-reply-c1-0'] time");
        Assert.Equal("2026-12-05T09:15:00Z", time.GetAttribute("datetime"));
        Assert.Equal("5 December 2026, 10:15:00 UTC+01:00", time.GetAttribute("title"));
        Assert.Equal("5 Dec 2026, 10:15", time.TextContent);
        Assert.DoesNotContain("2026-12-05T", view.Find("ol[aria-label='Replies']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reply_body_is_inline_markdown_with_its_lines_kept()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() }));

        var body = view.Find("[data-testid='markdown-comment-reply-c1-0'] .md-comment__reply-body");
        Assert.Equal("https://example.com/c", body.QuerySelector("a")!.GetAttribute("href"));
        Assert.Equal("domain.md", body.QuerySelector("code")!.TextContent);
        Assert.Contains("\nA second line.", body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_remark_without_replies_draws_no_thread()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new MarkdownComment[] { new("c1", 1, "Alone"), new("c2", 1, "Empty list", Replies: []) }));

        Assert.Empty(view.FindAll("ol"));
    }

    [Fact]
    public async Task Editing_a_threaded_remark_edits_the_note_alone_and_hands_its_replies_back()
    {
        using var context = new BunitContext();
        MarkdownComment? edited = null;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() })
            .Add(v => v.OnEditComment, c => edited = c));

        view.Find("[data-testid='markdown-comment-edit-c1']").Click();
        Assert.Equal("Is this the word?", view.Find("textarea").GetAttribute("value") ?? view.Find("textarea").TextContent);

        view.Find("textarea").Input("Is this the right word?");
        await view.Find("textarea").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Is this the right word?", edited?.Body);
        Assert.Equal(new[] { AgentReply, OwnReply }, edited!.Replies!);
    }

    [Fact]
    public void An_open_remark_offers_a_toggle_that_is_not_pressed()
    {
        using var context = new BunitContext();
        string? toggled = null;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() })
            .Add(v => v.OnResolveComment, id => toggled = id));

        var toggle = view.Find("button[data-testid='markdown-comment-resolve-c1']");
        Assert.Equal("false", toggle.GetAttribute("aria-pressed"));
        Assert.Equal("○ Resolve", Normalised(toggle.TextContent));
        Assert.Equal("true", toggle.QuerySelector(".md-comment__toggle-glyph")!.GetAttribute("aria-hidden"));
        Assert.DoesNotContain("md-comment--resolved", view.Find("[data-testid='markdown-comment-body-c1']").ClassList);

        toggle.Click();

        Assert.Equal("c1", toggled);
    }

    [Fact]
    public void A_resolved_remark_offers_the_same_toggle_pressed()
    {
        using var context = new BunitContext();
        string? toggled = null;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnResolveComment, id => toggled = id));

        var toggle = view.Find("button[data-testid='markdown-comment-resolve-c1']");
        Assert.Equal("true", toggle.GetAttribute("aria-pressed"));
        Assert.Equal("✓ Resolved", Normalised(toggle.TextContent));
        Assert.Contains("md-comment--resolved", view.Find("[data-testid='markdown-comment-body-c1']").ClassList);

        // One control: no static label and no separate Reopen beside it.
        Assert.Empty(view.FindAll(".md-comment__resolved"));
        Assert.DoesNotContain("Reopen", view.Find("[data-testid='markdown-comment-body-c1']").TextContent, StringComparison.Ordinal);

        toggle.Click();

        Assert.Equal("c1", toggled);
    }

    [Fact]
    public void Without_a_listener_a_resolved_remark_has_no_toggle_and_still_reads_as_resolved()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) }));

        Assert.Empty(view.FindAll("[aria-pressed]"));
        Assert.Contains("md-comment--resolved", view.Find("[data-testid='markdown-comment-body-c1']").ClassList);
    }

    [Theory]
    [InlineData(1, 0, "1 remark · 0 resolved")]
    [InlineData(2, 1, "2 remarks · 1 resolved")]
    [InlineData(3, 3, "3 remarks · 3 resolved")]
    public void The_header_counts_the_remarks_and_the_resolved_ones(int remarks, int resolved, string expected)
    {
        using var context = new BunitContext();
        var comments = Enumerable.Range(0, remarks)
            .Select(i => new MarkdownComment($"c{i}", 1, $"Remark {i}", Resolved: i < resolved))
            // A draft nobody typed into is not a remark, and is not counted.
            .Append(new MarkdownComment("draft", 2, string.Empty))
            .ToArray();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, comments));

        Assert.Equal(expected, view.Find("[data-testid='markdown-remarks-count']").TextContent);
    }

    [Fact]
    public void No_remark_draws_no_header()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new MarkdownComment[] { new("draft", 1, string.Empty) })
            .Add(v => v.OnAddComment, _ => { })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        Assert.Empty(view.FindAll("[data-testid='markdown-remarks-header']"));
    }

    [Fact]
    public void Remove_resolved_is_offered_only_with_a_listener_and_something_resolved()
    {
        using var context = new BunitContext();

        var unbound = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) }));
        Assert.Empty(unbound.FindAll("[data-testid='markdown-remove-resolved']"));

        var noneResolved = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded() })
            .Add(v => v.OnRemoveResolvedComments, () => { }));
        Assert.Empty(noneResolved.FindAll("[data-testid='markdown-remove-resolved']"));

        var offered = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true), new MarkdownComment("c2", 2, "Open") })
            .Add(v => v.OnRemoveResolvedComments, () => { }));
        var button = offered.Find("[data-testid='markdown-remove-resolved']");
        Assert.Equal("Remove resolved (1)", Normalised(button.TextContent));
        Assert.NotNull(button.QuerySelector("svg[aria-hidden='true']"));
    }

    [Fact]
    public void Remove_resolved_asks_in_place_and_cancel_raises_nothing()
    {
        using var context = new BunitContext();
        var removals = 0;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[]
            {
                Threaded(resolved: true),
                new MarkdownComment("c2", 2, "Also resolved", Resolved: true),
                new MarkdownComment("c3", 2, "Open")
            })
            .Add(v => v.OnRemoveResolvedComments, () => removals++));

        view.Find("[data-testid='markdown-remove-resolved']").Click();

        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved']"));
        Assert.Contains(
            "Remove 2 resolved remarks on this chapter? This can't be undone.",
            view.Find("[data-testid='markdown-remarks-header']").TextContent,
            StringComparison.Ordinal);
        Assert.Equal("Remove", view.Find("[data-testid='markdown-remove-resolved-confirm']").TextContent);

        view.Find("[data-testid='markdown-remove-resolved-cancel']").Click();

        Assert.Equal(0, removals);
        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved-confirm']"));
        Assert.NotNull(view.Find("[data-testid='markdown-remove-resolved']"));
    }

    [Fact]
    public void Confirming_remove_resolved_raises_the_callback_once()
    {
        using var context = new BunitContext();
        var removals = 0;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => removals++));

        view.Find("[data-testid='markdown-remove-resolved']").Click();
        view.Find("[data-testid='markdown-remove-resolved-confirm']").Click();

        Assert.Equal(1, removals);
        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved-confirm']"));
    }

    [Fact]
    public void Removing_hands_focus_to_the_count_the_confirm_leaves_behind()
    {
        using var context = new BunitContext();
        IRenderedComponent<MarkdownView>? view = null;

        view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true), new MarkdownComment("c2", 2, "Open") })
            .Add(v => v.OnRemoveResolvedComments, () => view!.Render(p => p
                .Add(v => v.Comments, new[] { new MarkdownComment("c2", 2, "Open") }))));

        // bUnit writes an element reference's id only on the render that first
        // captured it, so it is read before anything re-renders the header.
        var countReference = view.Find("[data-testid='markdown-remarks-count']").GetAttribute("blazor:elementReference");
        Assert.False(string.IsNullOrEmpty(countReference));

        view.Find("[data-testid='markdown-remove-resolved']").Click();
        view.Find("[data-testid='markdown-remove-resolved-confirm']").Click();

        var count = view.Find("[data-testid='markdown-remarks-count']");
        Assert.Equal("-1", count.GetAttribute("tabindex"));
        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved']"));
        // Cancel took focus when the confirm opened; the count takes it last.
        var focused = Assert.IsType<ElementReference>(context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2)[^1].Arguments[0]);
        Assert.Equal(countReference, focused.Id);
    }

    [Fact]
    public void Removing_every_remark_keeps_the_count_to_hand_focus_to()
    {
        using var context = new BunitContext();
        IRenderedComponent<MarkdownView>? view = null;

        view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true), new MarkdownComment("c2", 2, "Also resolved", Resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => view!.Render(p => p
                .Add(v => v.Comments, Array.Empty<MarkdownComment>()))));

        // Read before anything re-renders the header, as the reference id is
        // written only on the render that first captured it.
        var countReference = view.Find("[data-testid='markdown-remarks-count']").GetAttribute("blazor:elementReference");
        Assert.False(string.IsNullOrEmpty(countReference));

        view.Find("[data-testid='markdown-remove-resolved']").Click();
        view.Find("[data-testid='markdown-remove-resolved-confirm']").Click();

        var count = view.Find("[data-testid='markdown-remarks-count']");
        Assert.Equal("0 remarks · 0 resolved", count.TextContent);
        Assert.Equal("-1", count.GetAttribute("tabindex"));
        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved']"));
        var focused = Assert.IsType<ElementReference>(context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2)[^1].Arguments[0]);
        Assert.Equal(countReference, focused.Id);
    }

    [Fact]
    public void An_emptied_count_goes_when_the_view_is_handed_another_document()
    {
        using var context = new BunitContext();
        IRenderedComponent<MarkdownView>? view = null;

        view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => view!.Render(p => p
                .Add(v => v.Comments, Array.Empty<MarkdownComment>()))));

        view.Find("[data-testid='markdown-remove-resolved']").Click();
        view.Find("[data-testid='markdown-remove-resolved-confirm']").Click();
        Assert.NotNull(view.Find("[data-testid='markdown-remarks-header']"));

        view.Render(p => p.Add(v => v.Blocks, MarkdownPreview.ParseDocument("# Another chapter")));

        Assert.Empty(view.FindAll("[data-testid='markdown-remarks-header']"));
    }

    /// <summary>
    /// The header's buttons are 44 × 44 px boxes themselves (design accessibility,
    /// target sizes) rather than small pills with an overhanging press square, so
    /// no press meant for the count or the question beside them lands on one.
    /// Asserted against the stylesheet for the reason IntegrationActionBarTests
    /// gives: bUnit brings no layout engine.
    /// </summary>
    [Theory]
    [InlineData("md-remarks-header__remove")]
    [InlineData("md-remarks-header__cancel")]
    public void The_header_buttons_are_44px_boxes_of_their_own(string block)
    {
        var css = File.ReadAllText(RepositoryRoot.File(
            "src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");

        var start = css.IndexOf($"\n.{block} {{", StringComparison.Ordinal);
        Assert.True(start >= 0, $"components.css has no rule for .{block}.");
        var close = css.IndexOf('}', start);
        var rule = css[start..close];

        Assert.Matches(@"min-width:\s*2\.75rem", rule);
        Assert.Matches(@"min-height:\s*2\.75rem", rule);
        Assert.DoesNotContain($".{block}::before", css, StringComparison.Ordinal);
    }

    [Fact]
    public void The_confirms_cancel_is_a_header_button()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        view.Find("[data-testid='markdown-remove-resolved']").Click();

        Assert.Contains("md-remarks-header__cancel", view.Find("[data-testid='markdown-remove-resolved-cancel']").ClassList);
    }

    [Fact]
    public void A_confirm_left_open_closes_when_the_remarks_become_another_chapters()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        view.Find("[data-testid='markdown-remove-resolved']").Click();
        Assert.NotNull(view.Find("[data-testid='markdown-remove-resolved-confirm']"));

        view.Render(p => p.Add(v => v.Comments, new[]
        {
            new MarkdownComment("b1", 1, "Another chapter's remark", Resolved: true),
            new MarkdownComment("b2", 2, "And another", Resolved: true)
        }));

        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved-confirm']"));
        Assert.Equal("Remove resolved (2)", Normalised(view.Find("[data-testid='markdown-remove-resolved']").TextContent));
    }

    [Fact]
    public void A_confirm_does_not_come_back_with_the_resolved_remarks_it_lost()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        view.Find("[data-testid='markdown-remove-resolved']").Click();

        view.Render(p => p.Add(v => v.Comments, new[] { Threaded(resolved: false) }));
        view.Render(p => p.Add(v => v.Comments, new[] { Threaded(resolved: true) }));

        Assert.Empty(view.FindAll("[data-testid='markdown-remove-resolved-confirm']"));
        Assert.NotNull(view.Find("[data-testid='markdown-remove-resolved']"));
    }

    [Fact]
    public void The_header_sits_above_the_remarks_in_the_margin_layout_too()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Layout, MarkdownCommentLayout.Margin)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        Assert.Equal("1 remark · 1 resolved", view.Find("[data-testid='markdown-remarks-count']").TextContent);
        Assert.NotNull(view.Find("[data-testid='markdown-remove-resolved']"));
    }

    /// <summary>
    /// In the margin layout the whole header — the count, Remove resolved and its
    /// confirm — is the remark column's, drawn at the top of that column in the
    /// view's own grid, never as a line across the document column.
    /// </summary>
    [Fact]
    public void In_the_margin_layout_the_whole_header_sits_in_the_remark_column()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Layout, MarkdownCommentLayout.Margin)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        var column = view.Find(".md-view--margin > .md-remarks-row:first-child > .md-remarks-row__notes");
        Assert.NotNull(column.QuerySelector("[data-testid='markdown-remarks-header']"));
        Assert.NotNull(column.QuerySelector("[data-testid='markdown-remarks-count']"));
        Assert.NotNull(column.QuerySelector("[data-testid='markdown-remove-resolved']"));
        Assert.Single(view.FindAll("[data-testid='markdown-remarks-header']"));

        view.Find("[data-testid='markdown-remove-resolved']").Click();

        column = view.Find(".md-view--margin > .md-remarks-row > .md-remarks-row__notes");
        Assert.NotNull(column.QuerySelector(".md-remarks-header__question"));
        Assert.NotNull(column.QuerySelector("[data-testid='markdown-remove-resolved-cancel']"));
        Assert.NotNull(column.QuerySelector("[data-testid='markdown-remove-resolved-confirm']"));
    }

    [Fact]
    public void Inline_the_header_stays_above_the_view_with_no_column()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { Threaded(resolved: true) })
            .Add(v => v.OnRemoveResolvedComments, () => { }));

        Assert.Empty(view.FindAll(".md-remarks-row"));
        var header = view.Find("[data-testid='markdown-remarks-header']");
        Assert.Contains("md-view", header.NextElementSibling!.ClassList);
    }

    /// <summary>
    /// The column the header sits in is the margin grid's second track, and is
    /// not given the status column's reservation as the view's other non-row
    /// children are, so its left edge is the remark column's.
    /// </summary>
    [Fact]
    public void The_remark_column_header_row_is_laid_out_as_a_margin_row()
    {
        var css = File.ReadAllText(RepositoryRoot.File(
            "src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");

        Assert.Contains(".md-view--margin .md-block-row,\n.md-view--margin .md-remarks-row {", css, StringComparison.Ordinal);
        Assert.Contains(".md-view--margin .md-remarks-row__notes {\n    grid-column: 2;", css, StringComparison.Ordinal);
        Assert.Contains(".md-view--status-column > .md-remarks-row {\n    padding-inline-end: 0;", css, StringComparison.Ordinal);
    }

    private static string Normalised(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
