namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// Replying to a remark in the read view: a Reply on every remark said, a box under its
/// replies with the edit box's keys, and one <see cref="MarkdownView.OnReplyComment"/>
/// per post. The view stores nothing; the host hands the remark back with the reply.
/// </summary>
public sealed class MarkdownCommentReplyTests
{
    // Three blocks: 0 the heading, 1 the paragraph, 2 the list.
    private static readonly IReadOnlyList<MdBlock> Blocks =
        MarkdownPreview.ParseDocument("# A heading\n\nA paragraph.\n\n- A bullet");

    private static readonly KeyboardEventArgs Enter = new() { Key = "Enter" };
    private static readonly KeyboardEventArgs CtrlEnter = new() { Key = "Enter", CtrlKey = true };
    private static readonly KeyboardEventArgs ShiftEnter = new() { Key = "Enter", ShiftKey = true };
    private static readonly KeyboardEventArgs Tab = new() { Key = "Tab" };
    private static readonly KeyboardEventArgs Escape = new() { Key = "Escape" };

    private static readonly MarkdownCommentReply AgentReply =
        new("agent via MCP", "Reworded.", "2026-12-05T09:15:00Z", "5 Dec 2026");

    private static IRenderedComponent<MarkdownView> Render(
        BunitContext context,
        Action<ComponentParameterCollectionBuilder<MarkdownView>> parameters)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render(parameters);
    }

    private static string ReplyStart(string id) => $"[data-testid='markdown-comment-reply-start-{id}']";

    private static string ReplyBox(string id) => $"[data-testid='markdown-comment-reply-editor-{id}']";

    /// <summary>Scenario: The person replies to an open remark.</summary>
    [Fact]
    public void The_person_replies_to_an_open_remark()
    {
        using var context = new BunitContext();
        var posted = new List<MarkdownCommentReplied>();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?", "Reviewer") })
            .Add(v => v.OnReplyComment, posted.Add));

        view.Find(ReplyStart("c1")).Click();

        var box = view.Find(ReplyBox("c1"));
        Assert.Equal("Reply to comment", box.GetAttribute("aria-label"));
        Assert.Equal("", box.GetAttribute("value") ?? box.TextContent);

        box.Input("  Yes, it is.  ");
        box.KeyDown(Enter);

        Assert.Equal([new MarkdownCommentReplied("c1", "Yes, it is.")], posted);
        Assert.Empty(view.FindAll("textarea"));
    }

    /// <summary>Scenario: The person replies under a reply from an agent on a resolved,
    /// orphaned remark — inline, in the orphans' group, and in the margin.</summary>
    [Theory]
    [InlineData(MarkdownCommentLayout.Inline)]
    [InlineData(MarkdownCommentLayout.Margin)]
    public void The_person_replies_under_a_reply_from_an_agent_on_a_resolved_orphaned_remark(MarkdownCommentLayout layout)
    {
        using var context = new BunitContext();
        var posted = new List<MarkdownCommentReplied>();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Layout, layout)
            .Add(v => v.Comments, new[]
            {
                new MarkdownComment("o1", 99, "Still true?", "Reviewer", Resolved: true, Replies: [AgentReply])
            })
            .Add(v => v.OnReplyComment, posted.Add));

        view.Find(ReplyStart("o1")).Click();

        // Under the thread it joins: the replies come first.
        var card = view.Find("[data-testid='markdown-comment-body-o1']");
        Assert.Equal(
            ["md-comment__replies", "md-comment__edit md-comment__edit--reply"],
            card.Children.Where(child => child.ClassName is "md-comment__replies" || child.ClassList.Contains("md-comment__edit")).Select(child => child.ClassName));

        view.Find(ReplyBox("o1")).Input("Still true.");
        view.Find(ReplyBox("o1")).KeyDown(Tab);

        Assert.Equal([new MarkdownCommentReplied("o1", "Still true.")], posted);
    }

    /// <summary>Scenario: Escape or an empty reply raises nothing. Escape keeps
    /// nothing typed; a blank box closes on Enter; neither ever raises a delete.</summary>
    [Theory]
    [InlineData("Half a thought", "escape")]
    [InlineData("   ", "enter")]
    [InlineData("", "tab")]
    public void Escape_or_an_empty_reply_raises_nothing(string typed, string key)
    {
        using var context = new BunitContext();
        var replies = 0;
        var deletes = 0;
        var edits = 0;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?") })
            .Add(v => v.OnReplyComment, _ => replies++)
            .Add(v => v.OnEditComment, _ => edits++)
            .Add(v => v.OnDeleteComment, _ => deletes++));

        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input(typed);
        view.Find(ReplyBox("c1")).KeyDown(key switch { "escape" => Escape, "enter" => Enter, _ => Tab });

        Assert.Equal((0, 0, 0), (replies, edits, deletes));
        Assert.Empty(view.FindAll("textarea"));
        Assert.Equal("Is this the word?", view.Find(".md-comment__body").TextContent);
    }

    [Fact]
    public void Ctrl_enter_posts_and_shift_enter_is_a_newline()
    {
        using var context = new BunitContext();
        var posted = new List<MarkdownCommentReplied>();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?") })
            .Add(v => v.OnReplyComment, posted.Add));

        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input("First line.\nSecond line.");
        view.Find(ReplyBox("c1")).KeyDown(ShiftEnter);

        Assert.Empty(posted);
        Assert.Single(view.FindAll(ReplyBox("c1")));

        view.Find(ReplyBox("c1")).KeyDown(CtrlEnter);

        Assert.Equal([new MarkdownCommentReplied("c1", "First line.\nSecond line.")], posted);
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("Enter")]
    [InlineData("Tab")]
    public void A_key_an_ime_is_composing_with_leaves_the_reply_box_open(string key)
    {
        using var context = new BunitContext();
        var replies = 0;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?") })
            .Add(v => v.OnReplyComment, _ => replies++));

        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input("返事");
        view.Find(ReplyBox("c1")).KeyDown(new KeyboardEventArgs { Key = key, IsComposing = true });

        Assert.Equal(0, replies);
        Assert.Single(view.FindAll(ReplyBox("c1")));
    }

    /// <summary>A reply cannot be taken back, so focus leaving the box — here for the
    /// remark's own Resolve — posts nothing, and the draft waits in the open box.</summary>
    [Fact]
    public void Focus_leaving_the_reply_box_posts_nothing_and_keeps_the_draft()
    {
        using var context = new BunitContext();
        var replies = 0;
        var resolved = 0;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?") })
            .Add(v => v.OnReplyComment, _ => replies++)
            .Add(v => v.OnResolveComment, _ => resolved++));

        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input("Not yet sent");
        view.Find("[data-testid='markdown-comment-resolve-c1']").Click();

        Assert.Equal((0, 1), (replies, resolved));
        var box = view.Find(ReplyBox("c1"));
        Assert.Equal("Not yet sent", box.GetAttribute("value") ?? box.TextContent);
    }

    /// <summary>A post arriving twice — a key, then a late second press on the same
    /// render — raises the callback once.</summary>
    [Fact]
    public void A_reply_box_already_closed_by_a_key_posts_once()
    {
        using var context = new BunitContext();
        var replies = 0;
        AngleSharp.Dom.IElement? box = null;

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Is this the word?") })
            .Add(v => v.OnReplyComment, _ =>
            {
                replies++;
                box!.KeyDown(Enter);
            }));

        view.Find(ReplyStart("c1")).Click();
        box = view.Find(ReplyBox("c1"));
        box.Input("Once.");
        box.KeyDown(Enter);

        Assert.Equal(1, replies);
    }

    [Fact]
    public void One_box_is_open_at_a_time()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[]
            {
                new MarkdownComment("c1", 1, "First remark"),
                new MarkdownComment("c2", 2, "Second remark")
            })
            .Add(v => v.OnEditComment, _ => { })
            .Add(v => v.OnReplyComment, _ => { }));

        view.Find("[data-testid='markdown-comment-edit-c1']").Click();
        view.Find(ReplyStart("c2")).Click();

        Assert.Single(view.FindAll("textarea"));
        Assert.Single(view.FindAll(ReplyBox("c2")));

        view.Find("[data-testid='markdown-comment-edit-c1']").Click();

        Assert.Single(view.FindAll("textarea"));
        Assert.Single(view.FindAll("[data-testid='markdown-comment-editor-c1']"));
    }

    /// <summary>The reply box's keys are its own: the Escape that closes it must not
    /// close the Devbook surface around it with the same press.</summary>
    [Fact]
    public void A_key_pressed_in_a_reply_box_does_not_reach_the_host()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var hostHeard = 0;

        var host = context.Render(builder =>
        {
            builder.OpenElement(0, "main");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, () => hostHeard++));
            builder.OpenComponent<MarkdownView>(2);
            builder.AddComponentParameter(3, nameof(MarkdownView.Blocks), Blocks);
            builder.AddComponentParameter(4, nameof(MarkdownView.Comments), new MarkdownComment[] { new("c1", 1, "Before") });
            builder.AddComponentParameter(5, nameof(MarkdownView.OnReplyComment), EventCallback.Factory.Create<MarkdownCommentReplied>(this, _ => { }));
            builder.CloseComponent();
            builder.CloseElement();
        });

        host.Find(ReplyStart("c1")).Click();
        host.Find(ReplyBox("c1")).KeyDown(Escape);

        Assert.Equal(0, hostHeard);
        Assert.Empty(host.FindAll("textarea"));
    }

    [Fact]
    public void Reply_is_offered_only_when_the_host_listens_and_never_on_a_draft()
    {
        using var context = new BunitContext();

        var unbound = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said") })
            .Add(v => v.OnEditComment, _ => { }));

        Assert.Empty(unbound.FindAll(ReplyStart("c1")));

        // A draft drawn outside a box: c1's edit box is open, so the draft that
        // arrives waits as a note with its action row rather than its own editor.
        var bound = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said") })
            .Add(v => v.OnEditComment, _ => { })
            .Add(v => v.OnReplyComment, _ => { }));
        bound.Find("[data-testid='markdown-comment-edit-c1']").Click();
        bound.Render(p => p.Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said"), new MarkdownComment("draft", 2, "") }));

        Assert.Single(bound.FindAll("[data-testid='markdown-comment-edit-draft']"));
        Assert.Empty(bound.FindAll(ReplyStart("draft")));
    }

    /// <summary>A reply box waits for its post, so a remark started meanwhile — the
    /// affordance, the selection's button, Ctrl+Alt+M — opens straight into its own
    /// editor in its place rather than as a blank note.</summary>
    [Fact]
    public void A_new_draft_takes_over_an_open_reply_box()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said") })
            .Add(v => v.OnReplyComment, _ => { }));
        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input("Half a reply");

        view.Render(p => p.Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said"), new MarkdownComment("draft", 2, "") }));

        var box = Assert.Single(view.FindAll("textarea"));
        Assert.Equal("markdown-comment-editor-draft", box.GetAttribute("data-testid"));
    }

    /// <summary>Reply is not offered again on the remark whose reply box is open: a
    /// second press would empty what was typed.</summary>
    [Fact]
    public void An_open_reply_box_keeps_what_was_typed()
    {
        using var context = new BunitContext();

        var view = Render(context, p => p
            .Add(v => v.Blocks, Blocks)
            .Add(v => v.Comments, new[] { new MarkdownComment("c1", 1, "Said"), new MarkdownComment("c2", 2, "Also said") })
            .Add(v => v.OnReplyComment, _ => { }));
        view.Find(ReplyStart("c1")).Click();
        view.Find(ReplyBox("c1")).Input("Typed so far");

        Assert.Empty(view.FindAll(ReplyStart("c1")));
        Assert.Single(view.FindAll(ReplyStart("c2")));
        var box = view.Find(ReplyBox("c1"));
        Assert.Equal("Typed so far", box.GetAttribute("value") ?? box.TextContent);
    }
}
