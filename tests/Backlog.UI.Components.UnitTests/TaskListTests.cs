namespace Backlog.UI.Components.UnitTests;

public sealed class TaskListTests
{
    private static readonly IReadOnlyList<TaskRow> Three =
    [
        new("a", "First", Group: "Tasks"),
        new("b", "Second", Group: "Tasks"),
        new("c", "Third", Group: "Tasks")
    ];

    [Fact]
    public void The_circle_is_a_checkbox_to_anything_that_is_listening()
    {
        // Round is this shape's one convention, and it is not worth losing the
        // semantics over.
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.OnToggle, _ => { })
            .Add(t => t.TestId, "row"));

        var check = view.Find("[data-testid='row-check']");

        Assert.Equal("checkbox", check.GetAttribute("role"));
        Assert.Equal("false", check.GetAttribute("aria-checked"));

        // Named by the act, the way every other control on the row is: the line
        // beside this one is already called after the task, and two controls
        // answering to one name is a row a screen reader cannot navigate.
        Assert.Equal("Complete Write it down", check.GetAttribute("aria-label"));
    }

    [Fact]
    public void With_nothing_listening_the_circle_is_state_rather_than_a_control()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Already done", Done: true))
            .Add(t => t.TestId, "row"));

        var check = view.Find("[data-testid='row-check']");

        Assert.Equal("img", check.GetAttribute("role"));
        Assert.Equal("Done", check.GetAttribute("aria-label"));
        Assert.Empty(view.FindAll("button[role='checkbox']"));
    }

    [Fact]
    public void A_row_offers_to_copy_its_own_text()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down", Group: "Tasks", Due: "Today"))
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-copy']").Click();

        // The title, not the row. "Tasks · Today" is this list's furniture, and
        // pasting it into a message says nothing.
        var invocation = Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]);
        Assert.Equal("Write it down", invocation.Arguments[0]);
    }

    [Fact]
    public void What_a_row_copies_can_be_replaced_by_the_host()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.CopyValue, "- [ ] Write it down")
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-copy']").Click();

        Assert.Equal("- [ ] Write it down", Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]);
    }

    /// <summary>
    /// Copying several rows one after another is the reason a row copies at all,
    /// and the check is what says which of them are done — so it stands for a
    /// minute rather than the few seconds a one-off confirmation needs.
    /// </summary>
    [Fact]
    public void A_copied_row_keeps_its_check_for_a_minute()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.TestId, "row"));

        Assert.Equal(TimeSpan.FromMinutes(1), view.FindComponent<CopyButton>().Instance.ConfirmationDuration);
    }

    [Fact]
    public void A_row_can_be_told_not_to_offer_a_copy_at_all()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "No copy"))
            .Add(t => t.AllowCopy, false)
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll("[data-testid='row-copy']"));
    }

    [Fact]
    public void Everything_known_about_a_task_rides_on_one_metadata_line_in_order()
    {
        var row = new TaskRow("a", "T", Group: "Tasks", Due: "Today", Reminder: "09:00", StepsDone: 2, StepCount: 5);

        Assert.Equal(["Tasks", "2 of 5", "Today", "09:00"], row.Details.Select(d => d.Text));
        Assert.Equal(
            [TaskDetailKind.Group, TaskDetailKind.Steps, TaskDetailKind.Due, TaskDetailKind.Reminder],
            row.Details.Select(d => d.Kind));
    }

    /// <summary>An agenda time rides beside My Day — it is a time within that day —
    /// with its own glyph and name, on a row with a kind and one without.</summary>
    [Fact]
    public void An_agenda_time_sits_straight_after_my_day()
    {
        var plain = new TaskRow("a", "T", InMyDay: true, Due: "Today") { Agenda = "10:45–11:30" };
        var kinded = new TaskRow("a", "T", InMyDay: true, Due: "Today", Kind: new TaskKind("✨", "prompt")) { Agenda = "10:45–11:30" };

        Assert.Equal(
            [TaskDetailKind.MyDay, TaskDetailKind.Agenda, TaskDetailKind.Due],
            plain.Details.Select(d => d.Kind));
        Assert.Equal(
            [TaskDetailKind.Kind, TaskDetailKind.MyDay, TaskDetailKind.Agenda, TaskDetailKind.Due],
            kinded.Details.Select(d => d.Kind));

        var agenda = plain.Details.Single(d => d.Kind is TaskDetailKind.Agenda);
        Assert.Equal("10:45–11:30", agenda.Text);
        Assert.Equal("Agenda time", agenda.Name);
        Assert.NotEqual(new TaskDetail(TaskDetailKind.Reminder, "x").Glyph, agenda.Glyph);
        Assert.DoesNotContain(new TaskRow("a", "T", InMyDay: true).Details, d => d.Kind is TaskDetailKind.Agenda);
    }

    [Fact]
    public void What_is_not_known_is_left_out_rather_than_filled_in()
    {
        Assert.Empty(new TaskRow("a", "T").Details);
        Assert.DoesNotContain(new TaskRow("a", "T", Group: "Tasks").Details, d => d.Text.Contains("0 of 0", StringComparison.Ordinal));
    }

    [Fact]
    public void A_due_date_and_a_reminder_are_told_apart_by_more_than_their_words()
    {
        // "Friday" and "09:00" side by side are two dates until something says
        // one is a deadline and the other an alarm.
        var row = new TaskRow("a", "T", Due: "Friday", Reminder: "09:00", Repeats: true);

        var due = row.Details.Single(d => d.Kind is TaskDetailKind.Due);
        var reminder = row.Details.Single(d => d.Kind is TaskDetailKind.Reminder);
        var repeat = row.Details.Single(d => d.Kind is TaskDetailKind.Repeat);

        Assert.Equal("🗓", due.Glyph);
        Assert.Equal("⏰", reminder.Glyph);
        Assert.Equal("🔁", repeat.Glyph);
        Assert.Equal(["Due", "Reminder", "Repeats"], new[] { due, reminder, repeat }.Select(d => d.Name));
    }

    [Fact]
    public void A_repeat_says_how_often_when_the_caller_knows()
    {
        Assert.Equal("Repeats", new TaskRow("a", "T", Repeats: true).Details.Single().Text);
        Assert.Equal("Weekly", (new TaskRow("a", "T", Repeats: true) { RepeatLabel = "Weekly" }).Details.Single().Text);
    }

    [Fact]
    public void The_glyph_is_decoration_and_the_name_is_the_part_that_is_read_out()
    {
        // A screen reader announcing "alarm clock emoji" says less than
        // "Reminder".
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Reminder: "09:00")));

        Assert.Equal("true", view.Find(".task-item__glyph").GetAttribute("aria-hidden"));
        Assert.Contains(view.FindAll(".sr-only"), e => e.TextContent == "Reminder");
    }

    [Fact]
    public void Tags_are_chips_rather_than_more_of_the_metadata_line()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["ui", "storybook"])));

        Assert.Equal(["#ui", "#storybook"], view.FindAll(".task-item__tag").Select(t => t.TextContent));
        Assert.Empty(new TaskRow("a", "T").TagList);

        // Text, and nothing more: no button, no name of its own, and the line still
        // inside the button that opens the row. This is what every list that has no
        // answer for a tag keeps, and the case below is the exception to it.
        Assert.Empty(view.FindAll(".task-item__tag button"));
        Assert.Empty(view.FindAll(".task-item__line"));
        Assert.NotNull(view.Find(".task-item__body .task-item__meta"));
    }

    /// <summary>
    /// A host that is listening turns the tags into controls, and the row pays for
    /// it in one place: the metadata line moves out of the button that opens the
    /// row, because a button cannot hold a button.
    /// </summary>
    [Fact]
    public async Task A_listening_host_gets_tags_that_lead_somewhere()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var pressed = new List<string>();
        var opened = 0;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["ui", "storybook"]))
            .Add(t => t.OnSelected, _ => opened++)
            .Add(t => t.OnTagSelected, tag => pressed.Add(tag)));

        var chips = view.FindAll(".task-item__tag .tag-chip__label");

        Assert.Equal(["button", "button"], chips.Select(chip => chip.LocalName));

        // The word drawn is the tag; the name read out is what pressing it does.
        Assert.Equal("Filter by #ui", chips[0].GetAttribute("aria-label"));

        await chips[0].ClickAsync(new());

        // The bare tag, with no leading hash: that is stored, the hash is drawn.
        Assert.Equal(["ui"], pressed);

        // And filtering by a tag is not opening the row it was on.
        Assert.Equal(0, opened);

        Assert.Null(view.Find(".task-item").QuerySelector(".task-item__body .task-item__meta"));
        Assert.NotNull(view.Find(".task-item__meta"));
    }

    // --- Person and plan tags ---------------------------------------------
    //
    // A person tag keeps its `@` in the stored value and a plan tag its `+`, so
    // the row cannot assume a tag is drawn with a hash in front of it. Three
    // kinds of tag, one sigil each.

    [Fact]
    public void A_person_tag_is_drawn_with_its_own_sigil_rather_than_a_hash()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["@bob", "deploy"])));

        // Not "#@bob": the stored value already carries the sigil that says which
        // kind of tag it is, and a hash bolted on to it names nothing.
        Assert.Equal(["@bob", "#deploy"], view.FindAll(".task-item__tag").Select(t => t.TextContent));
    }

    [Fact]
    public void A_person_chip_is_distinguishable_from_a_general_chip()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["@bob", "deploy"])));

        var chips = view.FindAll(".task-item__tag");

        Assert.Contains("tag-chip--person", chips[0].ClassName);
        Assert.DoesNotContain("tag-chip--person", chips[1].ClassName);
    }

    [Fact]
    public void A_plan_chip_is_distinguishable_from_a_person_chip_and_a_general_chip()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["@bob", "+release-q4", "deploy"])));

        var chips = view.FindAll(".task-item__tag");

        // Drawn as stored, sigil and all — a hash bolted on to `+release-q4`
        // would name nothing, the same way `#@bob` names nothing.
        Assert.Equal(["@bob", "+release-q4", "#deploy"], chips.Select(c => c.TextContent));

        // Each kind wears its own modifier and nobody else's: the plan chip is not
        // a person pill, and the general chip is neither.
        Assert.Contains("tag-chip--plan", chips[1].ClassName);
        Assert.DoesNotContain("tag-chip--person", chips[1].ClassName);
        Assert.DoesNotContain("tag-chip--plan", chips[0].ClassName);
        Assert.DoesNotContain("tag-chip--plan", chips[2].ClassName);
        Assert.DoesNotContain("tag-chip--person", chips[2].ClassName);
    }

    [Fact]
    public async Task A_listening_host_gets_a_person_tag_by_its_stored_value()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var pressed = new List<string>();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["@bob"]))
            .Add(t => t.OnTagSelected, tag => pressed.Add(tag)));

        var chip = view.Find(".task-item__tag .tag-chip__label");

        Assert.Equal("Filter by @bob", chip.GetAttribute("aria-label"));

        await chip.ClickAsync(new());

        // The sigil is part of the stored tag here, unlike a general tag whose
        // hash is only ever drawn.
        Assert.Equal(["@bob"], pressed);
    }

    // --- Tags typed in the title ------------------------------------------

    [Fact]
    public void The_title_draws_its_tags_as_chips_without_losing_a_character_of_it()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship the installer @bob #deploy")));

        var title = view.Find(".task-item__title");

        // Nothing is stripped and nothing is rewritten: the chips are drawn in
        // place, so the accessible name still reads as the whole title.
        Assert.Equal("Ship the installer @bob #deploy", title.TextContent);

        var chips = title.QuerySelectorAll(".task-item__title-tag");

        Assert.Equal(["@bob", "#deploy"], chips.Select(c => c.TextContent));
        Assert.Contains("tag-chip--person", chips[0].ClassName);
        Assert.DoesNotContain("tag-chip--person", chips[1].ClassName);
    }

    [Fact]
    public void A_title_chip_is_never_a_control_because_the_title_is_already_one()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it @bob"))
            .Add(t => t.OnSelected, _ => { })
            .Add(t => t.OnTagSelected, _ => { }));

        // A button cannot hold a button, and the title is the button that opens
        // the row — so a chip inside it stays the span it is even when a host is
        // listening for tags.
        Assert.Empty(view.FindAll(".task-item__title button"));
    }

    [Fact]
    public void A_title_with_nothing_taggable_in_it_is_drawn_as_plain_text()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Mail bob@example.com about C# 14")));

        var title = view.Find(".task-item__title");

        Assert.Equal("Mail bob@example.com about C# 14", title.TextContent);
        Assert.Empty(title.QuerySelectorAll(".task-item__title-tag"));
    }

    /// <summary>The plan sigil in a title, on both sides of the guard. The pair of
    /// examples is the one <c>EntryTextParserTests</c> names — that is the promise
    /// <c>TagText</c> makes for restating the parser's grammar rather than
    /// referencing it.</summary>
    [Fact]
    public void A_plan_tag_in_the_title_is_a_chip_and_a_plus_inside_a_word_is_not()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Fix the c++ compiler for +release-q4")));

        var title = view.Find(".task-item__title");

        Assert.Equal("Fix the c++ compiler for +release-q4", title.TextContent);

        var chip = Assert.Single(title.QuerySelectorAll(".task-item__title-tag"));

        Assert.Equal("+release-q4", chip.TextContent);
        Assert.Contains("tag-chip--plan", chip.ClassName);
    }

    /// <summary>
    /// The row stays one line whether or not the tags lead anywhere.
    /// <para>
    /// This is the test that was missing. Moving the metadata line out of the button
    /// is right — a control cannot nest in one — but the first attempt promoted it
    /// to a second item on the row's own flex line and wrapped the row to fit it,
    /// which pushed everything after it in source order onto a third line: the
    /// title's right-hand side went empty, the tags landed flush against the card's
    /// left edge, and the pencil, the host's actions and the copy button dropped
    /// below them. The row came out about two and a half times its height, at every
    /// width, and every behavioural test still passed.
    /// </para>
    /// <para>
    /// So what is pinned here is the arrangement rather than the behaviour: the
    /// displaced line is inside a box that stands where the button stood, and the
    /// controls after it are still the row's own children — siblings of that box,
    /// not of the line inside it.
    /// </para>
    /// </summary>
    [Fact]
    public void Moving_the_metadata_line_does_not_move_anything_else()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var tagged = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["ui"], Reminder: "09:00"))
            .Add(t => t.OnRename, _ => { })
            .Add(t => t.OnDelete, _ => { })
            .Add(t => t.OnTagSelected, _ => { }));

        var row = tagged.Find(".task-item");
        var line = tagged.Find(".task-item__line");

        // The box stands where the button stood: a child of the row, holding the
        // button and the line under it and nothing else.
        Assert.Contains("task-item", line.ParentElement!.ClassList);
        Assert.NotNull(line.QuerySelector(".task-item__body"));
        Assert.NotNull(line.QuerySelector(".task-item__meta"));

        // The pencil goes with the title it sits beside, in the head the box holds.
        Assert.NotNull(line.QuerySelector(".task-item__head > .task-item__edit"));

        // And the controls after it are still the row's, so they stay on the row's
        // one flex line rather than following the metadata onto another.
        foreach (var control in new[] { ".task-item__copy", ".task-item__delete" })
        {
            var element = row.QuerySelector(control);

            Assert.True(element is not null, $"{control} should be on the row.");
            Assert.Null(element!.Closest(".task-item__line"));
        }

        // The row itself is told nothing. It wore a modifier at one point and the
        // modifier was the bug — it wrapped the row — so the whole difference is
        // the box, and the row's class list is what it is for any other list.
        var plain = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Tags: ["ui"], Reminder: "09:00"))
            .Add(t => t.OnRename, _ => { })
            .Add(t => t.OnDelete, _ => { }));

        Assert.Equal(plain.Find(".task-item").ClassName, row.ClassName);
    }

    /// <summary>The stylesheet's half of the same fact. The box has to be the item
    /// that flexes and it must not wrap the row — those two together are what keeps
    /// the pickers on the first line.</summary>
    [Fact]
    public void The_displaced_line_is_stacked_rather_than_wrapped()
    {
        // No line-ending normalisation: every assertion below is a substring of one
        // declaration, and Rule() reads from a brace to the next one.
        var css = File.ReadAllText(ComponentsCss());

        var line = Rule(css, ".task-item__line {");

        Assert.Contains("flex-direction: column;", line, StringComparison.Ordinal);

        // The button's job on the row, taken over verbatim.
        Assert.Contains("flex: 1 1 auto;", line, StringComparison.Ordinal);
        Assert.Contains("min-width: 0;", line, StringComparison.Ordinal);

        // Never this: wrapping the row is what sent the controls to a third line.
        Assert.DoesNotContain("flex-wrap: wrap;", line, StringComparison.Ordinal);
        Assert.DoesNotContain(".task-item--tag-links", css, StringComparison.Ordinal);

        // Tokens only, and the one the button's own 2px gap is worth.
        Assert.Contains("gap: var(--spacing-2xs);", line, StringComparison.Ordinal);
        Assert.DoesNotContain("px", line, StringComparison.Ordinal);
    }

    /// <summary>A name on the "waiting for" line that can be followed says so at
    /// rest, and says it with more than colour: the link ink and a dotted
    /// underline, which is the pair inline links wear everywhere else. It is one
    /// of the words in the sentence, so it wears no box of its own.</summary>
    [Fact]
    public void A_dependency_that_can_be_followed_is_marked_at_rest_and_not_by_colour_alone()
    {
        var css = File.ReadAllText(ComponentsCss());

        var link = Rule(css, ".task-item__dependency {");

        Assert.Contains("color: var(--color-text-link);", link, StringComparison.Ordinal);
        Assert.Contains("text-decoration: underline dotted;", link, StringComparison.Ordinal);
        Assert.Contains("font: inherit;", link, StringComparison.Ordinal);
        Assert.Contains("padding: 0;", link, StringComparison.Ordinal);
        Assert.Contains("border: none;", link, StringComparison.Ordinal);

        var focus = Rule(css, ".task-item__dependency:focus-visible {");
        Assert.Contains("outline: var(--border-width-2) solid var(--color-border-focus);", focus, StringComparison.Ordinal);
    }

    private static string ComponentsCss()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);

        while (at is not null && !Directory.Exists(Path.Combine(at.FullName, "src")))
        {
            at = at.Parent;
        }

        Assert.True(at is not null, "The repository root should be above the test assembly.");

        return Path.Combine(at!.FullName, "src", "Core", "Backlog.UI.Components", "wwwroot", "components.css");
    }

    private static string Rule(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);

        Assert.True(start >= 0, $"{opening} should exist.");

        return css[start..css.IndexOf('}', start)];
    }

    /// <summary>A row with no tags is untouched by a host that is listening: there
    /// is nothing to make a control of, so the line stays where every other list
    /// draws it.</summary>
    [Fact]
    public void A_row_with_no_tags_keeps_its_line_inside_the_button()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Reminder: "09:00"))
            .Add(t => t.OnTagSelected, _ => { }));

        Assert.DoesNotContain("task-item--tag-links", view.Find(".task-item").ClassName);
        Assert.NotNull(view.Find(".task-item__body .task-item__meta"));
    }

    [Fact]
    public void My_day_reads_as_one_more_fact_on_the_same_line()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", InMyDay: true, Group: "Tasks")));

        var meta = view.Find(".task-item__meta").TextContent;

        Assert.Contains("My Day", meta, StringComparison.Ordinal);
        Assert.Contains("Tasks", meta, StringComparison.Ordinal);
    }

    /// <summary>A task a person marked blocked says so with a chip of its own and
    /// a modifier on the row, and is still a task that can be ticked off: the mark
    /// is a note to the reader, not a lock on the circle. The modifier is not the
    /// derived <c>task-item--blocked</c> a waiting row wears — that one dashes the
    /// circle and takes the control away.</summary>
    [Fact]
    public void A_row_marked_blocked_wears_its_chip_and_can_still_be_ticked()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        string? toggled = null;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Wait for the vendor", Group: "Tasks", MarkedBlocked: true))
            .Add(t => t.OnToggle, id => toggled = id)
            .Add(t => t.TestId, "row"));

        var classes = view.Find(".task-item").ClassList;
        Assert.Contains("task-item--blocked-flag", classes);
        Assert.DoesNotContain("task-item--blocked", classes);

        var chip = view.Find(".task-item__detail--markedblocked");
        Assert.Equal("⛔", chip.QuerySelector(".task-item__glyph")!.TextContent);

        // The visible word once, and a screen reader does not hear it twice: the
        // hidden prefix says what kind of fact this is, not the fact again.
        var prefix = chip.QuerySelector(".sr-only")!.TextContent;
        Assert.NotEqual("Blocked", prefix);
        Assert.DoesNotContain("Blocked", prefix, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Blocked", chip.TextContent, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(chip.TextContent, "Blocked"));

        var check = view.Find("[data-testid='row-check']");
        Assert.Equal("checkbox", check.GetAttribute("role"));

        check.Click();
        Assert.Equal("a", toggled);
    }

    /// <summary>The hand-set chip and the chain's wait are two marks, so a reader
    /// can tell "somebody said this is blocked" from "this waits for another
    /// row" without opening it.</summary>
    [Fact]
    public void The_hand_set_chip_does_not_wear_the_waiting_glyph()
    {
        Assert.NotEqual(
            new TaskDetail(TaskDetailKind.Blocked, "x").Glyph,
            new TaskDetail(TaskDetailKind.MarkedBlocked, "x").Glyph);
    }

    [Fact]
    public void A_row_that_is_not_marked_has_neither_the_chip_nor_the_modifier()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T", Group: "Tasks")));

        Assert.DoesNotContain("task-item--blocked-flag", view.Find(".task-item").ClassList);
        Assert.Empty(view.FindAll(".task-item__detail--markedblocked"));
    }

    /// <summary>A row marked blocked keeps its copy button where it was — so the
    /// row does not shift — but disabled, with the reason on the pointer's route
    /// and the screen reader's. Pressing it copies nothing.</summary>
    [Fact]
    public void A_row_marked_blocked_offers_its_copy_disabled_with_the_reason()
    {
        using var context = new BunitContext();
        var copy = context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true);
        copy.SetResult(true);

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Wait for the vendor", Group: "Tasks", MarkedBlocked: true))
            .Add(t => t.TestId, "row"));

        var button = view.Find("[data-testid='row-copy']");
        Assert.True(button.HasAttribute("disabled"));
        Assert.Equal("true", button.GetAttribute("aria-disabled"));

        var wrapper = view.Find(".task-item__copy");
        Assert.Equal("Blocked — unblock to copy", wrapper.GetAttribute("title"));
        Assert.Contains(
            "Blocked — unblock to copy",
            view.Find($"#{button.GetAttribute("aria-describedby")}").TextContent,
            StringComparison.Ordinal);

        button.Click();
        Assert.Empty(copy.Invocations);
    }

    /// <summary>
    /// A refused copy says so with the cursor on the row and on the open entry's
    /// heading alike. The rules are scoped under their wrappers on purpose:
    /// <c>.btn:disabled</c> sets <c>cursor: default</c> with the same specificity
    /// as a bare <c>.task-item__copy-button:disabled</c> and comes later in the
    /// file, so an unscoped rule lost and the two surfaces disagreed.
    /// </summary>
    [Theory]
    [InlineData(".task-item__copy .task-item__copy-button:disabled")]
    [InlineData(".task-panel__copy .task-panel__copy-button:disabled")]
    public void A_refused_copy_wears_the_not_allowed_cursor_on_both_surfaces(string selector)
    {
        var css = File.ReadAllText(ComponentsCss());
        var start = css.IndexOf(selector, StringComparison.Ordinal);

        Assert.True(start >= 0, $"{selector} should be styled.");

        var rule = css[start..css.IndexOf('}', start)];
        Assert.Contains("cursor: not-allowed;", rule, StringComparison.Ordinal);
    }

    /// <summary>The chain's wait is not the hand-set mark: a row waiting for
    /// another row copies the way it always has.</summary>
    [Fact]
    public void A_row_waiting_on_another_keeps_its_copy()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyList<TaskRow> rows =
        [
            new("a", "First"),
            new("b", "Second", DependsOn: ["a"])
        ];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, rows)
            .Add(l => l.OnToggle, _ => { }));

        var waiting = view.Find("[data-task-id='b']");
        Assert.Contains("task-item--blocked", waiting.ClassList);

        var button = waiting.QuerySelector(".task-item__copy-button")!;
        Assert.False(button.HasAttribute("disabled"));
        Assert.Null(button.GetAttribute("aria-disabled"));
    }

    /// <summary>The hand-set mark is the person's fact and the derived Blocked is
    /// the chain's: a marked row still counts as ready to the rows after it, and a
    /// marked row nothing is waiting on is itself ready. Marking never changes what
    /// TaskChain derives.</summary>
    [Fact]
    public void Marking_a_row_blocked_changes_nothing_the_chain_derives()
    {
        IReadOnlyList<TaskRow> rows =
        [
            new("a", "First", MarkedBlocked: true),
            new("b", "Second", DependsOn: ["a"])
        ];

        IReadOnlyList<TaskRow> unmarked =
        [
            new("a", "First"),
            new("b", "Second", DependsOn: ["a"])
        ];

        var marked = TaskChain.Resolve(rows);
        var plain = TaskChain.Resolve(unmarked);

        Assert.Equal(plain.Select(status => status.Readiness), marked.Select(status => status.Readiness));
        Assert.Equal(TaskReadiness.Ready, marked.Single(status => status.Id == "a").Readiness);
        Assert.Contains(TaskChain.Ready(rows), row => row.Id == "a");
    }

    /// <summary>The mark's paint comes from the palette the product already has,
    /// never a colour of its own.</summary>
    [Fact]
    public void The_hand_set_blocked_chip_is_painted_with_existing_tokens()
    {
        var css = File.ReadAllText(ComponentsCss());
        var rule = Rule(css, ".task-item__detail--markedblocked {");

        Assert.Contains("var(--color-", rule, StringComparison.Ordinal);
        Assert.DoesNotMatch("#[0-9a-fA-F]{3,8}\\b", rule);
    }

    [Fact]
    public void Toggling_and_opening_report_the_row_they_happened_on()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        string? toggled = null;
        string? opened = null;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T"))
            .Add(t => t.OnToggle, id => toggled = id)
            .Add(t => t.OnSelected, id => opened = id)
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-check']").Click();
        view.Find("[data-testid='row-open']").Click();

        Assert.Equal("a", toggled);
        Assert.Equal("a", opened);
    }

    [Fact]
    public async Task While_a_row_is_dragged_the_list_shows_where_it_would_land()
    {
        // Previewing rather than drawing an insertion line: the reader is
        // already looking at the list, so moving it is the cheapest possible
        // answer to "where would this go".
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));

        Assert.Equal(["Second", "Third", "First"], view.FindAll(".task-item__title").Select(t => t.TextContent));

        // A preview and nothing more: nothing was reported, and the source list
        // is untouched.
        Assert.Equal(["First", "Second", "Third"], Three.Select(t => t.Title));
    }

    [Fact]
    public async Task Abandoning_a_drag_puts_the_preview_back()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragCancel);

        Assert.Equal(["First", "Second", "Third"], view.FindAll(".task-item__title").Select(t => t.TextContent));
    }

    [Fact]
    public async Task A_cancelled_drag_reports_nothing_however_far_the_preview_had_moved()
    {
        // Escape, a cancelled pointer, or the window losing focus. The reader let
        // go of the idea rather than the row, so a move here would be one they
        // have to notice before they can undo it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => raised++));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragCancel);

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task Dragging_over_the_moving_row_itself_is_ignored()
    {
        // In the previewed order that row is already under the pointer, so
        // honouring it would mean "put it back" — and the two would trade places
        // for as long as the reader held still.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));

        // The moved row now sits last; dragging over it must not undo the move.
        await view.InvokeAsync(() => view.Instance.PointerDragOver("a"));

        Assert.Equal(["Second", "Third", "First"], view.FindAll(".task-item__title").Select(t => t.TextContent));
    }

    [Fact]
    public async Task Dragging_a_row_off_the_list_keeps_the_place_it_was_last_over()
    {
        // Pinned rather than newly decided. The script learned to say "over no row
        // at all" so that a link drop could stop being aimed at a row the pointer
        // had left — see TaskChainLinkTests — and this is the other gesture
        // declining to hear it. A reorder preview that retracted every time the
        // pointer crossed the gap between two rows would flicker, and the drop has
        // always reported the last row the reader was shown the answer for rather
        // than whatever the release technically landed on.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        TaskMove? move = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver(null));

        Assert.Equal(["Second", "Third", "First"], view.FindAll(".task-item__title").Select(t => t.TextContent));

        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal("a", move?.Id);
        Assert.Equal("c", move?.TargetId);
    }

    [Fact]
    public async Task The_list_says_when_a_drag_is_in_flight_so_the_rest_can_make_room()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true));

        Assert.DoesNotContain("task-list--dragging", view.Find("ul.task-list").ClassList);

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));

        Assert.Contains("task-list--dragging", view.Find("ul.task-list").ClassList);
        Assert.Contains("task-item--dragging", view.FindAll("li.task-item")[0].ClassList);
    }

    [Fact]
    public async Task A_list_reports_where_a_row_was_dropped_and_reorders_nothing_itself()
    {
        // Only the host knows whether the new order is saved anywhere.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        TaskMove? move = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m)
            .Add(l => l.TestId, "list"));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal("a", move?.Id);
        Assert.Equal("c", move?.TargetId);

        // The component reordered nothing: with the drag over, it is back to
        // showing exactly what it was given.
        Assert.Equal(["First", "Second", "Third"], view.FindAll(".task-item__title").Select(t => t.TextContent));
    }

    [Fact]
    public void A_row_carries_the_handles_the_pointer_gesture_finds_it_by()
    {
        // The gesture is driven from document-level pointer listeners rather than
        // from anything bound on the row, so these two attributes are the whole
        // contract between the markup and components.js: one says the row may be
        // picked up, the other says which task it is. A row that lost them would
        // be a row the pointer walks straight past — and nothing would fail until
        // somebody tried to drag it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true));

        var row = view.FindAll("li.task-item")[0];

        Assert.Equal("true", row.GetAttribute("data-draggable"));
        Assert.Equal("a", row.GetAttribute("data-task-id"));

        // And the row is deliberately not the browser's kind of draggable: native
        // drag is what the desktop head's WebView2 aborts five milliseconds in.
        Assert.False(row.HasAttribute("draggable"));
        Assert.False(view.Find(".task-item__grip").HasAttribute("draggable"));
    }

    [Fact]
    public void A_list_that_is_not_reorderable_marks_no_row_as_draggable()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p.Add(l => l.Tasks, Three));

        Assert.All(view.FindAll("li.task-item"), row => Assert.False(row.HasAttribute("data-draggable")));
    }

    [Fact]
    public async Task A_row_dropped_on_itself_is_a_drag_thought_better_of_not_a_move()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => raised++));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("b"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void A_list_that_is_not_reorderable_offers_no_grip()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p.Add(l => l.Tasks, Three));

        Assert.Empty(view.FindAll(".task-item__grip"));
        Assert.All(view.FindAll("li.task-item"), row => Assert.False(row.HasAttribute("draggable")));
    }

    [Theory]
    [InlineData("a", "c", new[] { "Second", "Third", "First" })]
    [InlineData("c", "a", new[] { "Third", "First", "Second" })]
    [InlineData("b", "c", new[] { "First", "Third", "Second" })]
    public void ApplyTo_puts_the_moved_row_where_the_target_was(string id, string target, string[] expected)
    {
        var moved = new TaskMove(id, target).ApplyTo(Three, t => t.Id);

        Assert.Equal(expected, moved.Select(t => t.Title));
    }

    [Fact]
    public void ApplyTo_does_nothing_when_either_row_has_gone()
    {
        // The list moved under the drag. Doing nothing is honest; guessing a
        // position is not.
        Assert.Same(Three, new TaskMove("a", "gone").ApplyTo(Three, t => t.Id));
        Assert.Same(Three, new TaskMove("gone", "a").ApplyTo(Three, t => t.Id));
    }

    [Fact]
    public void A_rename_is_reported_once_when_it_settles_and_not_per_keystroke()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Before"))
            .Add(t => t.OnRename, r => renames.Add(r))
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-edit']").Click();
        view.Find("input").Input("After");

        // Typing has raised nothing yet.
        Assert.Empty(renames);

        view.Find("input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        var rename = Assert.Single(renames);
        Assert.Equal("a", rename.Id);
        Assert.Equal("After", rename.Title);
    }

    [Fact]
    public void Escape_abandons_a_rename_and_reports_nothing()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = 0;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Before"))
            .Add(t => t.OnRename, _ => renames++)
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-edit']").Click();
        view.Find("input").Input("After");
        view.Find("input").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(0, renames);
        Assert.Equal("Before", view.Find(".task-item__title").TextContent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Before")]
    public void An_empty_or_unchanged_title_is_not_a_rename(string typed)
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = 0;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Before"))
            .Add(t => t.OnRename, _ => renames++)
            .Add(t => t.TestId, "row"));

        view.Find("[data-testid='row-edit']").Click();
        view.Find("input").Input(typed);
        view.Find("input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(0, renames);
    }

    [Fact]
    public void A_row_with_nothing_listening_offers_no_way_to_rename_it()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T"))
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll("[data-testid='row-edit']"));
    }

    [Fact]
    public void Tab_commits_the_rename_and_opens_the_field_on_the_next_row()
    {
        // The spreadsheet bargain: the keystroke that finishes one rename is the
        // one that starts the next, so retitling six rows costs six titles rather
        // than six trips back to the pencil.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input("First, renamed");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        var rename = Assert.Single(renames);
        Assert.Equal("a", rename.Id);
        Assert.Equal("First, renamed", rename.Title);

        // The row it left is a row again, and the next one is the field.
        Assert.Empty(view.FindAll("[data-testid='list-a-rename']"));
        var field = view.Find("[data-testid='list-b-rename']");

        // And the caret is in it: an editor that opened somewhere the typing does
        // not go is worse than not opening one.
        Assert.Equal(field.Id, context.JSInterop.Invocations["backlogFocus"].Last().Arguments[0]);
        Assert.Equal(field.Id, context.JSInterop.Invocations["backlogGuardTab"].Last().Arguments[0]);
    }

    [Fact]
    public void Shift_Tab_commits_the_rename_and_walks_back_up_the_list()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-b-edit']").Click();
        view.Find("[data-testid='list-b-rename']").Input("Second, renamed");
        view.Find("[data-testid='list-b-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab", ShiftKey = true });

        Assert.Equal("Second, renamed", Assert.Single(renames).Title);
        Assert.Empty(view.FindAll("[data-testid='list-b-rename']"));

        var field = view.Find("[data-testid='list-a-rename']");
        Assert.Equal(field.Id, context.JSInterop.Invocations["backlogFocus"].Last().Arguments[0]);
    }

    [Theory]
    [InlineData("c", false, "Third, renamed")]
    [InlineData("a", true, "First, renamed")]
    public void Tab_off_either_end_commits_and_stops_rather_than_wrapping(string id, bool back, string typed)
    {
        // Coming out of the bottom of the list is what says the list is finished.
        // Starting again from the top would retitle the row the reader began with.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find($"[data-testid='list-{id}-edit']").Click();
        view.Find($"[data-testid='list-{id}-rename']").Input(typed);
        view.Find($"[data-testid='list-{id}-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab", ShiftKey = back });

        Assert.Equal(typed, Assert.Single(renames).Title);
        Assert.Empty(view.FindAll("input"));
    }

    [Fact]
    public void Escape_in_a_rename_abandons_the_title_and_ends_the_chain()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input("First, renamed");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        view.Find("[data-testid='list-b-rename']").Input("Second, abandoned");
        view.Find("[data-testid='list-b-rename']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Only the row that settled is reported, and nothing is left open.
        Assert.Equal(["First, renamed"], renames.Select(r => r.Title));
        Assert.Empty(view.FindAll("input"));
    }

    [Fact]
    public void Enter_commits_the_row_it_is_in_and_moves_on_to_nothing()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-b-edit']").Click();
        view.Find("[data-testid='list-b-rename']").Input("Second, renamed");
        view.Find("[data-testid='list-b-rename']").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Second, renamed", Assert.Single(renames).Title);
        Assert.Empty(view.FindAll("input"));
    }

    [Fact]
    public void Finished_rows_are_not_part_of_the_chain()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[]
            {
                new("a", "Open"),
                new("b", "Finished", Done: true),
                new("c", "Also open")
            })
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input("Open, renamed");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Straight past the finished row, which is not in the list the reader is
        // tabbing down at all.
        Assert.Empty(view.FindAll("[data-testid='list-b-rename']"));
        Assert.NotNull(view.Find("[data-testid='list-c-rename']"));
    }

    [Fact]
    public void Without_quick_edit_Tab_is_still_the_browsers_to_answer()
    {
        // Opt-in, because Tab means "the next control" everywhere else.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = new List<TaskRename>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.OnRename, r => renames.Add(r))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input("First, renamed");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Nothing was committed by the key and nothing opened: leaving the field
        // is what commits, exactly as it did before quick edit existed.
        Assert.Empty(renames);
        Assert.NotNull(view.Find("[data-testid='list-a-rename']"));
        Assert.Empty(view.FindAll("[data-testid='list-b-rename']"));
        Assert.Empty(context.JSInterop.Invocations["backlogGuardTab"]);
    }

    [Fact]
    public void Quick_edit_offers_no_editor_on_a_row_nobody_is_listening_to()
    {
        // A field whose rename nobody would hear is worse than no field, and a
        // list asking for one does not change that.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "T"))
            .Add(t => t.QuickEdit, true)
            .Add(t => t.Editing, true)
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll("input"));
        Assert.Empty(view.FindAll("[data-testid='row-edit']"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("First")]
    public void Tab_moves_the_edit_on_even_when_there_was_no_rename_to_report(string typed)
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var renames = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => renames++)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input(typed);
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Tabbing through a row is how a reader skips it, so it reports nothing —
        // and still lands where they were going.
        Assert.Equal(0, renames);
        Assert.Empty(view.FindAll("[data-testid='list-a-rename']"));
        Assert.NotNull(view.Find("[data-testid='list-b-rename']"));
    }

    [Fact]
    public void The_add_row_is_on_the_list_before_anybody_has_started_a_chain()
    {
        // The decision this round turns on. A field that only exists part-way
        // through a keystroke chain is a field nobody who is not already mid-chain
        // can find, so the place you add tasks is drawn from the start and sits in
        // the tab order like any other control.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, _ => { })
            .Add(l => l.TestId, "list"));

        var field = view.Find("[data-testid='list-add-input']");

        // Named twice over, because it has no title to borrow: the label is what a
        // screen reader says and the placeholder is what everybody else reads.
        Assert.Equal("New task", field.GetAttribute("aria-label"));
        Assert.Equal("New task", field.GetAttribute("placeholder"));
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));

        // Last in the open rows, so Tab from the row before it arrives here.
        var rows = view.FindAll(".task-list > li");
        Assert.Equal("list-add", rows[^1].GetAttribute("data-testid"));
    }

    [Fact]
    public void A_list_nobody_is_listening_to_for_new_tasks_has_no_add_row()
    {
        // Whether a list offers to add tasks is the host's answer, and a field whose
        // title nobody would hear is the same broken promise as a pencil with no
        // OnRename behind it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.TestId, "list"));

        Assert.Empty(view.FindAll("[data-testid='list-add']"));
        Assert.Empty(view.FindAll("input"));
    }

    [Fact]
    public void Tab_off_the_last_row_lands_in_the_add_row_that_was_already_there()
    {
        // Nothing opens — the field was there before the chain started. This is only
        // the list doing by hand what the browser would have done had the rename not
        // taken the key off it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-c-edit']").Click();
        view.Find("[data-testid='list-c-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        var field = view.Find("[data-testid='list-add-input']");

        Assert.Equal(field.Id, context.JSInterop.Invocations["backlogFocus"].Last().Arguments[0]);

        // Arriving is not adding: nothing has been reported, and the row the reader
        // left is a row again.
        Assert.Empty(added);
        Assert.Empty(view.FindAll("[data-testid='list-c-rename']"));
    }

    [Fact]
    public void Tab_off_the_last_row_still_ends_the_chain_when_nobody_is_listening_for_new_tasks()
    {
        // Whether the list offers to add tasks is the host's answer, and a list that
        // was not asked does not start offering.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-c-edit']").Click();
        view.Find("[data-testid='list-c-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Empty(view.FindAll("[data-testid='list-add']"));
        Assert.Empty(view.FindAll("input"));
    }

    [Fact]
    public void A_title_and_Tab_adds_it_and_leaves_the_field_empty_and_still_focused()
    {
        // Type a title, Tab, type a title, Tab. One report per title, and the field
        // is waiting for the next one before the reader has stopped typing.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        var before = context.JSInterop.Invocations["backlogFocus"].Count;

        view.Find("[data-testid='list-add-input']").Input("  Fourth  ");
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Trimmed on the way out, on the rule the rename already follows.
        Assert.Equal("Fourth", Assert.Single(added));

        var field = view.Find("[data-testid='list-add-input']");
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));

        // And the caret is asked for again. The render that emptied the field is the
        // same render that grew the list above it, so staying put is stated rather
        // than left to the diff.
        Assert.True(context.JSInterop.Invocations["backlogFocus"].Count > before);
        Assert.Equal(field.Id, context.JSInterop.Invocations["backlogFocus"].Last().Arguments[0]);
    }

    [Fact]
    public void Tab_on_an_empty_add_field_is_left_to_the_browser()
    {
        // The way out of the chain, and the reason it is not a dead end any more:
        // nothing is suppressed and nothing is handled, so the browser moves the
        // focus on to whatever follows the list. It is also what stops a held-down
        // Tab from filling the list with rows nobody named.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        var before = context.JSInterop.Invocations["backlogFocus"].Count;

        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Empty(added);

        // Still there, still empty, and the list did not chase the caret back into
        // it — the reader is on their way somewhere else.
        var field = view.Find("[data-testid='list-add-input']");
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));
        Assert.Equal(before, context.JSInterop.Invocations["backlogFocus"].Count);
    }

    [Fact]
    public void Enter_adds_the_task_and_leaves_the_field_open_for_the_next_one()
    {
        // A permanent field has nothing to close, so the only honest difference
        // between Enter and Tab here is that Tab is also allowed to leave.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-add-input']").Input("Fourth");
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Fourth", Assert.Single(added));

        var field = view.Find("[data-testid='list-add-input']");
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));
    }

    [Fact]
    public void Enter_on_an_empty_add_field_does_nothing_at_all()
    {
        // There is no task in an empty field, and Enter is not a way out of anywhere.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Empty(added);
        Assert.NotNull(view.Find("[data-testid='list-add-input']"));
    }

    [Fact]
    public void Escape_clears_the_add_field_and_reports_nothing()
    {
        // Nothing to close, so Escape means the one thing left for it to mean. The
        // reader stays where they were: abandoning a title is not leaving the list.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-add-input']").Input("Never mind");
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(added);

        var field = view.Find("[data-testid='list-add-input']");
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));
    }

    [Fact]
    public void Leaving_the_add_field_settles_what_was_typed_into_it()
    {
        // The same promise the rename directly above it makes. Two fields side by
        // side with opposite blur rules would be worse than either rule, and a
        // permanent composer never closes — so there is no moment you could point at
        // and call abandonment, only "parked while I check something".
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-add-input']").Input("Fourth");
        view.Find("[data-testid='list-add-input']").Blur();

        Assert.Equal("Fourth", Assert.Single(added));

        var field = view.Find("[data-testid='list-add-input']");
        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));
    }

    [Fact]
    public void A_title_settled_by_a_key_is_not_settled_again_by_the_blur_behind_it()
    {
        // The keys clear the field before they report, so a blur that follows a
        // commit finds nothing left to commit. One title, one task.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var added = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, title => added.Add(title))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-add-input']").Input("Fourth");
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        view.Find("[data-testid='list-add-input']").Blur();

        Assert.Equal(["Fourth"], added);
    }

    [Fact]
    public void The_add_row_offers_nothing_to_complete_copy_or_rename()
    {
        // There is no task on it yet. A circle would offer to finish something that
        // does not exist, the copy button would copy nothing, and the pencil would
        // open the editor that is already open.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, _ => { })
            .Add(l => l.TestId, "list"));

        var row = view.Find("[data-testid='list-add']");

        Assert.Empty(row.QuerySelectorAll("button"));
        Assert.Single(row.QuerySelectorAll("input"));
    }

    [Fact]
    public void The_row_a_Tab_lands_on_arrives_with_its_title_selected()
    {
        // Arriving in the field has to be arriving ready to type. Focus alone puts
        // the caret after the old title, so the first keystroke would extend the
        // title the reader came to replace.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        var field = view.Find("[data-testid='list-b-rename']");
        var focus = context.JSInterop.Invocations["backlogFocus"].Last();

        Assert.Equal(field.Id, focus.Arguments[0]);
        Assert.Equal(true, focus.Arguments[1]);
    }

    [Fact]
    public void A_rename_takes_every_Tab_and_the_add_field_takes_only_a_filled_one()
    {
        // The browser has to be told before the first keystroke, because a keydown
        // that has reached .NET is one it has already acted on — so the two fields
        // ask for different guards rather than answering per key.
        //
        // A rename owns Tab outright, both ways: forward hands the editor down the
        // list and Shift+Tab hands it back up. The add field owns far less, because
        // Tab out of an empty one is how a reader leaves the list at all.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, _ => { })
            .Add(l => l.TestId, "list"));

        // Armed as soon as there is a field to arm, chain or no chain: a reader who
        // clicks straight into the composer gets the same bargain as one who tabbed
        // down to it.
        var add = view.Find("[data-testid='list-add-input']");
        var guardAdd = context.JSInterop.Invocations["backlogGuardTab"].Single();

        Assert.Equal(add.Id, guardAdd.Arguments[0]);
        Assert.Equal("filled", guardAdd.Arguments[1]);

        view.Find("[data-testid='list-a-edit']").Click();

        var rename = view.Find("[data-testid='list-a-rename']");
        var guardRename = context.JSInterop.Invocations["backlogGuardTab"].Last();

        Assert.Equal(rename.Id, guardRename.Arguments[0]);
        Assert.Single(guardRename.Arguments);
    }

    [Fact]
    public void Escape_in_a_rename_puts_the_focus_ring_back_on_that_rows_pencil()
    {
        // A dismissal restores the focus to its trigger. Without it the field that
        // had the focus is simply gone, the ring lands on the document body, and a
        // keyboard reader has to tab in from the top of the page to get back to the
        // row they were standing on.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.QuickEdit, true)
            .Add(l => l.OnRename, _ => { })
            .Add(l => l.OnAdd, _ => { })
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Escaped from the row the chain handed the editor to, which is the case the
        // pencil was never clicked in — the trigger is still the pencil.
        view.Find("[data-testid='list-b-rename']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        var pencil = view.Find("[data-testid='list-b-edit']");
        var focus = context.JSInterop.Invocations["backlogFocus"].Last();

        Assert.Equal(pencil.Id, focus.Arguments[0]);

        // Nothing selected: it is a button, and there is nothing on it to select.
        Assert.Equal(false, focus.Arguments[1]);
    }

    [Fact]
    public void Finished_rows_move_to_a_section_of_their_own()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[]
            {
                new("a", "Open"),
                new("b", "Finished", Done: true),
                new("c", "Also finished", Done: true)
            })
            .Add(l => l.TestId, "list"));

        // The open list holds only the unfinished one.
        Assert.Equal(["Open"], view.Find("ul.task-list").QuerySelectorAll(".task-item__title").Select(t => t.TextContent));

        var completed = view.Find("[data-testid='list-completed']");
        Assert.Contains("2", completed.QuerySelector(".task-list__completed-count")!.TextContent);

        // Folded to start with: the reason to open it is usually to undo one.
        Assert.Equal("false", view.Find("[data-testid='list-completed-toggle']").GetAttribute("aria-expanded"));

        view.Find("[data-testid='list-completed-toggle']").Click();

        Assert.Equal("true", view.Find("[data-testid='list-completed-toggle']").GetAttribute("aria-expanded"));
        Assert.Equal(2, view.Find("[data-testid='list-completed']").QuerySelectorAll(".task-item").Length);
    }

    /// <summary>
    /// The host's own content goes between the open rows and the Completed section.
    /// <para>
    /// It exists because "add one more" belongs at the end of the work, and the list
    /// owns the Completed section: a control the host rendered after the whole
    /// component landed underneath a fold of things already done — the one place in
    /// the list where nothing new is ever going to appear. Asserted by document
    /// position rather than by presence, because presence is what was already true
    /// and wrong.
    /// </para>
    /// </summary>
    [Fact]
    public void The_hosts_own_content_sits_above_the_completed_section()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[] { new("a", "Open"), new("b", "Finished", Done: true) })
            .Add(l => l.AfterOpenRows, (RenderFragment)(builder =>
            {
                builder.OpenElement(0, "button");
                builder.AddAttribute(1, "data-testid", "add-one-more");
                builder.AddContent(2, "New entry");
                builder.CloseElement();
            }))
            .Add(l => l.TestId, "list"));

        // Read off the rendered markup, because the assertion is about order rather
        // than about presence — presence was already true and still wrong.
        var markup = view.Markup;
        var slot = markup.IndexOf("add-one-more", StringComparison.Ordinal);
        var completed = markup.IndexOf("list-completed", StringComparison.Ordinal);

        Assert.True(slot >= 0 && completed >= 0);
        Assert.True(slot < completed, "The Completed section should come after the host's own content.");
    }

    /// <summary>An unfilled slot renders nothing, so the markup is exactly what it was
    /// before the slot existed.</summary>
    [Fact]
    public void An_unfilled_slot_leaves_the_list_as_it_was()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[] { new("a", "Open") })
            .Add(l => l.TestId, "list"));

        Assert.Empty(view.FindAll("[data-testid='add-one-more']"));
        Assert.Single(view.FindAll("li.task-item"));
    }

    [Fact]
    public void A_finished_row_cannot_be_dragged_because_its_place_stopped_meaning_anything()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[] { new("a", "Open"), new("b", "Finished", Done: true) })
            .Add(l => l.Reorderable, true)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-completed-toggle']").Click();

        var rows = view.FindAll("li.task-item");
        Assert.Equal("true", rows[0].GetAttribute("data-draggable"));
        Assert.False(rows[1].HasAttribute("data-draggable"));
    }

    [Fact]
    public void Grouping_can_be_turned_off_for_a_list_that_wants_them_in_place()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, new TaskRow[] { new("a", "Open"), new("b", "Finished", Done: true) })
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.TestId, "list"));

        Assert.Empty(view.FindAll("[data-testid='list-completed']"));
        Assert.Equal(["Open", "Finished"], view.FindAll(".task-item__title").Select(t => t.TextContent));
    }

    [Fact]
    public void An_empty_list_says_so_in_whatever_words_the_caller_chose()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Array.Empty<TaskRow>())
            .Add(l => l.EmptyMessage, "Nothing due today."));

        Assert.Equal("Nothing due today.", view.Find(".task-list__empty").TextContent);
    }

    /// <summary>And says nothing when the caller has nothing to say. A list that
    /// draws its own add row already shows empty as an empty field, and the line
    /// above it would be the second answer to a question nobody asked.</summary>
    [Fact]
    public void An_empty_list_says_nothing_when_the_caller_left_the_words_out()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Array.Empty<TaskRow>())
            .Add(l => l.EmptyMessage, string.Empty));

        Assert.Empty(view.FindAll(".task-list__empty"));
    }

    [Fact]
    public void An_action_that_is_set_says_what_to_and_offers_to_clear_it()
    {
        using var context = new BunitContext();
        var cleared = false;

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "⏰")
            .Add(a => a.Label, "Remind me")
            .Add(a => a.Value, "Monday · 09:00")
            .Add(a => a.Set, true)
            .Add(a => a.OnClear, () => cleared = true)
            .Add(a => a.TestId, "remind"));

        Assert.Equal("Monday · 09:00", view.Find(".task-action__value").TextContent);

        view.Find("[data-testid='remind-clear']").Click();
        Assert.True(cleared);
    }

    [Fact]
    public void An_action_that_is_not_set_says_what_it_would_do_and_offers_no_clear()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "⏰")
            .Add(a => a.Label, "Remind me")
            .Add(a => a.Value, "Monday · 09:00")
            .Add(a => a.OnClear, () => { })
            .Add(a => a.TestId, "remind"));

        Assert.Empty(view.FindAll(".task-action__value"));
        Assert.Empty(view.FindAll("[data-testid='remind-clear']"));
    }

    [Fact]
    public void A_toggling_action_says_which_way_it_is_and_never_offers_a_clear()
    {
        // Pressing it again is how it comes off, so an ✕ would be a second way
        // to do the one thing the button already does.
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "☀")
            .Add(a => a.Label, "Added to My Day")
            .Add(a => a.Set, true)
            .Add(a => a.Togglable, true)
            .Add(a => a.TestId, "myday"));

        Assert.Equal("true", view.Find("[data-testid='myday-set']").GetAttribute("aria-pressed"));
        Assert.Empty(view.FindAll("[data-testid='myday-clear']"));
    }

    [Fact]
    public void A_disabled_action_keeps_its_slot_and_carries_its_reason()
    {
        // Both routes, because neither one reaches everybody: the sentence hangs
        // off the wrapper for the pointer, since a disabled button fires no hover
        // of its own, and off the button through aria-describedby for a reader
        // that never hovers anything.
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "↳")
            .Add(a => a.Label, "Create follow-up")
            .Add(a => a.Disabled, true)
            .Add(a => a.DisabledReason, "Save this task first, so something can wait for it.")
            .Add(a => a.TestId, "followup"));

        Assert.Equal(
            "Save this task first, so something can wait for it.",
            view.Find("[data-testid='followup']").GetAttribute("title"));

        var reason = view.Find("[data-testid='followup-reason']");
        Assert.Equal("Save this task first, so something can wait for it.", reason.TextContent);
        Assert.Equal(
            reason.Id,
            view.Find("[data-testid='followup-set']").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void A_reason_on_an_action_that_is_not_disabled_says_nothing()
    {
        // The row is pressable, so there is nothing to explain — and a title on a
        // working control would offer the excuse for refusing an act it performs.
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "↳")
            .Add(a => a.Label, "Create follow-up")
            .Add(a => a.DisabledReason, "Save this task first.")
            .Add(a => a.TestId, "followup")
            .Add(a => a.OnSet, () => { }));

        Assert.Null(view.Find("[data-testid='followup']").GetAttribute("title"));
        Assert.Empty(view.FindAll("[data-testid='followup-reason']"));
        Assert.Null(view.Find("[data-testid='followup-set']").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void A_compact_action_carries_its_label_as_the_accessible_name_instead_of_text()
    {
        // An icon alone says nothing to a screen reader, so the label that would
        // otherwise sit beside it becomes the button's name instead of vanishing.
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "↳")
            .Add(a => a.Label, "Create follow-up")
            .Add(a => a.Compact, true)
            .Add(a => a.OnSet, () => { })
            .Add(a => a.TestId, "followup"));

        var button = view.Find("[data-testid='followup-set']");
        Assert.Equal("Create follow-up", button.GetAttribute("aria-label"));
        Assert.Empty(view.FindAll(".task-action__label"));
        Assert.DoesNotContain("Create follow-up", button.TextContent);
    }

    [Fact]
    public void A_compact_action_ignores_its_value_because_there_is_no_line_left_to_put_it_on()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "⏰")
            .Add(a => a.Label, "Remind me")
            .Add(a => a.Value, "Monday · 09:00")
            .Add(a => a.Set, true)
            .Add(a => a.Compact, true)
            .Add(a => a.TestId, "remind"));

        Assert.Empty(view.FindAll(".task-action__value"));
        Assert.DoesNotContain("Monday · 09:00", view.Find("[data-testid='remind-set']").TextContent);
    }

    [Fact]
    public void A_compact_disabled_action_still_carries_its_reason_through_both_routes()
    {
        // Compact only changes what the button says it is; it does not change what
        // it owes a reader when it refuses to run.
        using var context = new BunitContext();

        var view = context.Render<TaskAction>(p => p
            .Add(a => a.Icon, "↳")
            .Add(a => a.Label, "Create follow-up")
            .Add(a => a.Compact, true)
            .Add(a => a.Disabled, true)
            .Add(a => a.DisabledReason, "Save this task first, so something can wait for it.")
            .Add(a => a.TestId, "followup"));

        Assert.Equal(
            "Save this task first, so something can wait for it.",
            view.Find("[data-testid='followup']").GetAttribute("title"));

        var reason = view.Find("[data-testid='followup-reason']");
        Assert.Equal("Save this task first, so something can wait for it.", reason.TextContent);

        var button = view.Find("[data-testid='followup-set']");
        Assert.Equal(reason.Id, button.GetAttribute("aria-describedby"));
        Assert.Equal("Create follow-up", button.GetAttribute("aria-label"));
    }

    [Fact]
    public void Alt_arrow_down_moves_the_focused_row_and_reports_where_it_went()
    {
        // A drag is a pointer gesture with no keyboard equivalent, so a list that
        // only dragged would be a list some people cannot reorder at all.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);
        TaskMove? move = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m)
            .Add(l => l.TestId, "list"));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        Assert.Equal("a", move?.Id);
        Assert.Equal("b", move?.TargetId);

        // Reported, not applied — the host owns the order, exactly as with a drop.
        Assert.Equal(["First", "Second", "Third"], view.FindAll(".task-item__title").Select(t => t.TextContent));
    }

    [Fact]
    public void Alt_arrow_up_moves_the_row_the_other_way()
    {
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);
        TaskMove? move = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m));

        view.FindAll(".task-item__body")[2].KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });

        Assert.Equal("c", move?.Id);
        Assert.Equal("b", move?.TargetId);
    }

    [Fact]
    public void A_plain_arrow_is_left_alone_so_a_long_list_can_still_be_read()
    {
        // Swallowing ArrowDown to reorder would take away scrolling to add moving.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => raised++));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void A_row_at_either_end_does_not_wrap_around()
    {
        // A row at the top that jumped to the bottom on one more press would be a
        // move nobody asked for.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => raised++));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });
        view.FindAll(".task-item__body")[2].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void A_list_that_is_not_reorderable_does_not_move_on_the_keyboard_either()
    {
        // Parity runs both ways: no grip, no Alt+Arrow.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.OnReorder, _ => raised++));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void A_finished_row_cannot_be_moved_by_key_any_more_than_it_can_be_dragged()
    {
        // Its place in the order stopped meaning anything when it left the list.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var raised = 0;

        IReadOnlyList<TaskRow> tasks =
        [
            new("a", "First"),
            new("done", "Finished", Done: true)
        ];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.Reorderable, true)
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.OnReorder, _ => raised++));

        var finished = view.FindAll("li.task-item")[1];
        Assert.Contains("task-item--done", finished.ClassList);

        finished.QuerySelector(".task-item__body")!.KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void The_focus_follows_the_row_that_moved()
    {
        // After the host applies the move the row is a different element, so the
        // focus ring is gone and the next press would move whatever slid into the
        // old slot. The id is the only handle that survives the re-render.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => { }));

        var ids = view.FindAll(".task-item__body").Select(b => b.GetAttribute("id")).ToList();

        Assert.All(ids, id => Assert.False(string.IsNullOrWhiteSpace(id)));
        Assert.Equal(3, ids.Distinct(StringComparer.Ordinal).Count());

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        // The row that moved, not the position it left.
        var invocation = Assert.Single(context.JSInterop.Invocations["backlogFocus"]);
        Assert.Equal(ids[0], Assert.Single(invocation.Arguments) as string);
    }

    [Fact]
    public void A_move_that_goes_nowhere_does_not_disturb_the_focus()
    {
        // Nothing moved, so there is nothing to follow — and stealing the focus
        // back to a row the reader is already on would be a change they did not ask
        // for.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => { }));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });

        Assert.Empty(context.JSInterop.Invocations["backlogFocus"]);
    }

    [Fact]
    public void Two_lists_on_one_page_do_not_mint_the_same_row_ids()
    {
        // An open list and an archive of the same work can hold the same task ids,
        // and an id belongs to the document rather than to the component. Sharing
        // them would let a move in one list put the focus in the other.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var first = context.Render<TaskListView>(p => p.Add(l => l.Tasks, Three).Add(l => l.Reorderable, true));
        var second = context.Render<TaskListView>(p => p.Add(l => l.Tasks, Three).Add(l => l.Reorderable, true));

        var firstIds = first.FindAll(".task-item__body").Select(b => b.GetAttribute("id")!).ToList();
        var secondIds = second.FindAll(".task-item__body").Select(b => b.GetAttribute("id")!).ToList();

        Assert.Empty(firstIds.Intersect(secondIds, StringComparer.Ordinal));
    }

    [Fact]
    public void A_keyboard_move_says_where_the_row_landed()
    {
        // The visible answer to "where did it go" is the row having moved, which
        // is no answer at all to somebody who cannot see the list.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => { })
            .Add(l => l.TestId, "list"));

        var live = view.Find("[data-testid='list-announcement']");

        // In the DOM before it changes, or the first announcement is the one
        // nobody hears.
        Assert.Equal("status", live.GetAttribute("role"));
        Assert.Equal("polite", live.GetAttribute("aria-live"));
        Assert.Equal(string.Empty, live.TextContent.Trim());

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        Assert.Equal(
            "Moved First to 2 of 3.",
            view.Find("[data-testid='list-announcement']").TextContent.Trim());
    }

    [Fact]
    public async Task A_dragged_row_says_where_it_landed_as_a_keyboard_move_does()
    {
        // Two ways of making the same move, and only one of them used to say so.
        // A reader who dropped a row heard nothing, or heard the last keyboard
        // move's sentence still sitting in the region.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);
        TaskMove? move = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m)
            .Add(l => l.TestId, "list"));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal(
            "Moved First to 3 of 3.",
            view.Find("[data-testid='list-announcement']").TextContent.Trim());

        // The sentence and the move are one answer: the position read out is
        // where the host applying the move puts the row.
        var applied = move!.ApplyTo(Three, task => task.Id);
        Assert.Equal(3, applied.ToList().FindIndex(task => task.Id == "a") + 1);

        // Said, not focused: a pointer drop leaves the focus where the reader put it.
        Assert.Empty(context.JSInterop.Invocations["backlogFocus"]);
    }

    [Fact]
    public async Task A_drag_after_a_keyboard_move_replaces_its_sentence()
    {
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => { })
            .Add(l => l.TestId, "list"));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });
        Assert.Equal("Moved First to 2 of 3.", view.Find("[data-testid='list-announcement']").TextContent.Trim());

        await view.InvokeAsync(() => view.Instance.PointerDragStart("c"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("a"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal("Moved Third to 1 of 3.", view.Find("[data-testid='list-announcement']").TextContent.Trim());
    }

    public static TheoryData<string> DragsThatMoveNothing => ["released on itself", "released over no row", "cancelled"];

    [Theory]
    [MemberData(nameof(DragsThatMoveNothing))]
    public async Task A_drag_that_moves_nothing_says_nothing(string how)
    {
        // An abandoned drag is not a move, so it neither raises one nor claims
        // one: the region keeps whatever it last said.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);
        var raised = 0;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => raised++)
            .Add(l => l.TestId, "list"));

        view.FindAll(".task-item__body")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });
        raised = 0;

        await view.InvokeAsync(() => view.Instance.PointerDragStart("b"));

        switch (how)
        {
            case "released on itself":
                await view.InvokeAsync(() => view.Instance.PointerDragOver("b"));
                await view.InvokeAsync(view.Instance.PointerDragEnd);
                break;
            case "released over no row":
                await view.InvokeAsync(view.Instance.PointerDragEnd);
                break;
            default:
                await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
                await view.InvokeAsync(view.Instance.PointerDragCancel);
                break;
        }

        Assert.Equal(0, raised);
        Assert.Equal("Moved First to 2 of 3.", view.Find("[data-testid='list-announcement']").TextContent.Trim());
    }

    [Fact]
    public async Task A_link_drag_says_only_what_it_linked()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, _ => { })
            .Add(l => l.OnLink, (TaskLink _) => { })
            .Add(l => l.TestId, "list"));

        await view.InvokeAsync(() => view.Instance.PointerLinkStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        var said = view.Find("[data-testid='list-announcement']").TextContent.Trim();
        Assert.Equal("First now waits for Third.", said);
        Assert.DoesNotContain("Moved", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dragged_row_counts_only_the_rows_the_reader_can_see()
    {
        // With finished rows folded away the position and the total are the open
        // list's, as they are for a keyboard move.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        TaskMove? move = null;

        IReadOnlyList<TaskRow> tasks =
        [
            new("a", "First"),
            new("done", "Finished", Done: true),
            new("c", "Third"),
            new("d", "Fourth")
        ];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.GroupCompleted, true)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m)
            .Add(l => l.TestId, "list"));

        await view.InvokeAsync(() => view.Instance.PointerDragStart("a"));
        await view.InvokeAsync(() => view.Instance.PointerDragOver("c"));
        await view.InvokeAsync(view.Instance.PointerDragEnd);

        Assert.Equal("Moved First to 2 of 3.", view.Find("[data-testid='list-announcement']").TextContent.Trim());

        var open = move!.ApplyTo(tasks, task => task.Id).Where(task => !task.Done).ToList();
        Assert.Equal(2, open.FindIndex(task => task.Id == "a") + 1);
    }

    [Fact]
    public void A_row_moved_by_key_swaps_with_the_row_the_reader_can_see()
    {
        // The neighbour comes from the order on screen, not from Tasks. With
        // finished rows folded away those two differ, and using the underlying one
        // would move a row past something invisible.
        using var context = new BunitContext();
        context.JSInterop.SetupVoid("backlogFocus", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.register", _ => true);
        context.JSInterop.SetupVoid("taskListDrag.unregister", _ => true);
        TaskMove? move = null;

        IReadOnlyList<TaskRow> tasks =
        [
            new("a", "First"),
            new("done", "Finished", Done: true),
            new("c", "Third")
        ];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.Reorderable, true)
            .Add(l => l.OnReorder, m => move = m));

        // The open list is First then Third; the finished row is in its own
        // section, so moving First down must land it on Third.
        view.FindAll("ul.task-list")[0].QuerySelectorAll(".task-item__body")[0]
            .KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        Assert.Equal("a", move?.Id);
        Assert.Equal("c", move?.TargetId);
    }


    // --- The status on a row -----------------------------------------------



    /// <summary>

    /// A status reads on the title's line rather than in the metadata line under

    /// it, drawn by the same <c>StatusBadge</c> the panel puts beside its heading.

    /// <para>

    /// The line under a title says when the task happens and how far through it

    /// is; a status says what the task currently <em>is</em>, which is what the

    /// title is doing. Same fact, same shape, same place in a row and in the panel

    /// that row opens into — so a reader is not made to look for it twice.

    /// </para>

    /// </summary>

    [Fact]

    public void A_status_is_a_badge_beside_the_title_and_not_a_detail()

    {

        using var context = new BunitContext();



        var view = context.Render<TaskItem>(p => p

            .Add(t => t.Task, new TaskRow("a", "Ship it", Group: "Tasks", Status: "in progress"))
            .Add(t => t.TestId, "row"));



        var badge = view.Find("[data-testid='row-status']");



        Assert.Contains("task-item__status", badge.ClassList);

        Assert.Contains("badge--status-inprogress", badge.ClassList);

        Assert.Equal("in progress", badge.TextContent);



        // Not on the metadata line, which is a different kind of fact.

        Assert.DoesNotContain("in progress", view.Find(".task-item__meta").TextContent, StringComparison.Ordinal);

    }



    [Fact]

    public void A_row_with_no_status_draws_no_badge()

    {

        // Not every list of tasks has a lifecycle — a checklist of sub-items has

        // none — and a row drawing an empty badge would claim a state nobody set.

        using var context = new BunitContext();



        var view = context.Render<TaskItem>(p => p

            .Add(t => t.Task, new TaskRow("a", "Ship it", Group: "Tasks"))
            .Add(t => t.TestId, "row"));



        Assert.Empty(view.FindAll(".task-item__status"));

        Assert.Null(new TaskRow("a", "Ship it").Status);

    }



    /// <summary>A row whose title is a field keeps its status, for the reason it

    /// keeps its metadata line: the same facts must not be dropped by a decision

    /// about how the title is edited.</summary>

    [Fact]

    public void A_row_being_renamed_still_says_where_it_has_got_to()

    {

        using var context = new BunitContext();

        context.JSInterop.Mode = JSRuntimeMode.Loose;



        var view = context.Render<TaskItem>(p => p

            .Add(t => t.Task, new TaskRow("a", "Ship it", Status: "ready"))
            .Add(t => t.OnRename, (TaskRename _) => { })

            .Add(t => t.DirectRename, true)
            .Add(t => t.TestId, "row"));



        Assert.NotNull(view.Find("[data-testid='row-rename']"));

        Assert.Equal("ready", view.Find("[data-testid='row-status']").TextContent);

    }

    /// <summary>What a list's rows copy, decided per row by the host.
    /// <para>
    /// The same shape as <c>RowCssClass</c>, and for the same reason: a
    /// <c>TaskRow</c> is a task, so the text a host would rather hand over — an
    /// entry's whole markdown, a step's chapter — is not on it and can only come
    /// from the surface that has the document.
    /// </para></summary>
    [Fact]
    public void A_list_can_say_what_each_of_its_rows_copies()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.RowCopyValue, task => $"{task.Title}\n\nas a prompt")
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-b-copy']").Click();

        Assert.Equal(
            "Second\n\nas a prompt",
            Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]);
    }

    /// <summary>The host's answer can cost a parse per row, so a draw never asks for it:
    /// only the press does, for its own row, and it copies the answer as of then.</summary>
    [Fact]
    public void Drawing_a_list_never_asks_what_its_rows_copy()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var asked = new List<string>();
        var answer = "as drawn";

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.RowCopyValue, task => { asked.Add(task.Id); return answer; })
            .Add(l => l.TestId, "list"));

        view.Render(p => p.Add(l => l.SelectedId, "a"));
        Assert.Empty(asked);

        answer = "as of the press";
        view.Find("[data-testid='list-b-copy']").Click();

        Assert.Equal(["b"], asked);
        Assert.Equal(
            "as of the press",
            Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]);
    }

    /// <summary>A row the host said nothing about copies what it always copied.
    /// The hook is per row, so a list that answers for some rows and not others
    /// must not lose the default on the rest.</summary>
    [Fact]
    public void A_row_the_host_has_no_answer_for_still_copies_itself()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.RowCopyValue, task => task.Id == "a" ? "replaced" : null)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-c-copy']").Click();

        Assert.Equal(
            "Third",
            Assert.Single(context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]);
    }

    /// <summary>Where the copy button sits on the row: after the state, after the
    /// host's own slot, and still ahead of the bin.
    /// <para>
    /// The order is the assertion, not the presence. Everything from the circle to
    /// the actions slot says what the task is and where it has got to — a host puts
    /// its status picker in that slot — and copying is the one act that takes the
    /// task away with you, so it reads once the row has finished answering. The bin
    /// stays last, because it is the only control whose result is that there is no
    /// row.
    /// </para></summary>
    [Fact]
    public void The_copy_button_reads_after_the_state_and_before_the_bin()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it"))
            .Add(t => t.OnDelete, (string _) => { })
            .Add(t => t.Actions, (RenderFragment<TaskRow>)(task => builder =>
            {
                builder.OpenElement(0, "span");
                builder.AddAttribute(1, "data-testid", "host-state");
                builder.AddContent(2, "ready");
                builder.CloseElement();
            }))
            .Add(t => t.TestId, "row"));

        var row = view.Find(".task-item");
        var order = row.Children.Select(c => c.ClassName ?? string.Empty).ToList();

        int IndexOf(string cssClass) => order.FindIndex(c => c.Split(' ').Contains(cssClass));

        var state = IndexOf("task-item__actions");
        var copy = IndexOf("task-item__copy");
        var bin = IndexOf("task-item__delete");

        var drawn = string.Join(", ", order);
        Assert.True(state >= 0 && copy >= 0 && bin >= 0, $"Missing a control: {drawn}");
        Assert.True(state < copy, $"Copy must follow the state, but the order was: {drawn}");
        Assert.True(copy < bin, $"The bin must stay last, but the order was: {drawn}");
    }

    // --- A wider universe to resolve against --------------------------------

    /// <summary>A row this list draws can wait on an id that names no row in
    /// <c>Tasks</c> at all — a host scoping the drawn rows to one repository,
    /// say — and still say the true thing about it, provided the host also hands
    /// over a wider <c>Universe</c> to look the id up in.</summary>
    [Fact]
    public void A_dependency_outside_tasks_resolves_against_the_universe()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyList<TaskRow> tasks = [new("here", "In view", DependsOn: ["elsewhere"])];
        IReadOnlyList<TaskRow> universe = [.. tasks, new("elsewhere", "Out of view", Done: true)];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.Universe, universe)
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.TestId, "list"));

        // Ready rather than blocked, because the row it named turned out to be
        // finished — not merely absent from this narrower view. The row still
        // carries its own "next" outline; no badge names it any more.
        Assert.Empty(view.FindAll(".task-item__detail--blocked"));
        Assert.Contains("task-item--next", view.Find("[data-testid='list-here']").ClassList);
    }

    /// <summary>The other half of the same proof: unfinished in the universe
    /// still blocks, and is named by the title the universe carries for it
    /// rather than by the bare id — the row is unknown to <c>Tasks</c>, not
    /// unknown altogether.</summary>
    [Fact]
    public void An_outstanding_dependency_in_the_universe_still_blocks_and_is_named()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyList<TaskRow> tasks = [new("here", "In view", DependsOn: ["elsewhere"])];
        IReadOnlyList<TaskRow> universe = [.. tasks, new("elsewhere", "Out of view, unfinished")];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.Universe, universe)
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.TestId, "list"));

        var waiting = view.Find("[data-testid='list-here'] .task-item__detail--blocked");

        Assert.Contains("Out of view, unfinished", waiting.TextContent, StringComparison.Ordinal);
    }

    /// <summary>Left unset, a list resolves against the rows it was handed and
    /// nothing wider.</summary>
    [Fact]
    public void With_no_universe_supplied_a_dependency_outside_tasks_is_unknown()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyList<TaskRow> tasks = [new("here", "In view", DependsOn: ["elsewhere"])];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, tasks)
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.TestId, "list"));

        var waiting = view.Find("[data-testid='list-here'] .task-item__detail--blocked");

        Assert.Contains("elsewhere", waiting.TextContent, StringComparison.Ordinal);
    }
    // --- Picking more than one row -----------------------------------------

    /// <summary>A list that never asked for selection is the list it always was.
    /// The gutter is additive, and every surface rendered before it existed keeps
    /// exactly the controls it had.</summary>
    [Fact]
    public void A_row_offers_no_selection_box_unless_it_was_made_selectable()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.OnToggle, _ => { })
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll("[data-testid='row-select']"));
    }

    /// <summary>Selectable, but with nobody listening, is still no box. The same
    /// rule the circle, the pencil and the bin follow: a row does not offer a
    /// control whose result would go nowhere.</summary>
    [Fact]
    public void A_selection_box_nobody_is_listening_to_is_not_drawn()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.Selectable, true)
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll("[data-testid='row-select']"));
    }

    /// <summary>
    /// The two boxes on one row are two different controls and say so.
    /// <para>
    /// The circle finishes the task; the gutter box picks the row out to be acted
    /// on with others. A reader — and a screen reader especially — that could not
    /// tell them apart would complete a task while trying to select it, which is
    /// the one mistake this gutter must not make possible.
    /// </para>
    /// </summary>
    [Fact]
    public void The_selection_box_is_not_the_done_circle()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.OnToggle, _ => { })
            .Add(t => t.Selectable, true)
            .Add(t => t.SelectionChanged, (TaskSelectionToggle _) => { })
            .Add(t => t.TestId, "row"));

        var select = view.Find("[data-testid='row-select'] input");
        var check = view.Find("[data-testid='row-check']");

        Assert.Equal("Select Write it down", select.GetAttribute("aria-label"));
        Assert.Equal("Complete Write it down", check.GetAttribute("aria-label"));

        // The circle is still the round pseudo-checkbox it always was, and the
        // gutter is a real one — so nothing that queries either finds the other.
        Assert.Equal("checkbox", check.GetAttribute("role"));
        Assert.Null(select.GetAttribute("role"));
    }

    /// <summary>
    /// The circle and the line are two different acts and say so.
    /// <para>
    /// Both once answered to the bare title — the circle through its
    /// <c>aria-label</c> and the line through its own content — so a screen
    /// reader read one row as the same name twice with nothing to say which of
    /// the two finished the task and which opened it, and a selector reaching
    /// for the line by that name landed on the circle instead. A pass that meant
    /// to open a task completed it.
    /// </para>
    /// </summary>
    [Fact]
    public void The_circle_and_the_line_do_not_answer_to_the_same_name()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.OnToggle, _ => { })
            .Add(t => t.OnSelected, (string _) => { })
            .Add(t => t.TestId, "row"));

        var check = view.Find("[data-testid='row-check']");
        var open = view.Find("[data-testid='row-open']");

        Assert.Equal("Complete Write it down", check.GetAttribute("aria-label"));

        // The line says its act in a span only a screen reader reads, rather
        // than in an aria-label: a label on this button would be the whole of
        // its name, and would take the status badge and the metadata line inside
        // it back out of the accessibility tree.
        Assert.Contains("sr-only", open.Children[0].ClassList);
        Assert.Equal("Open", open.Children[0].TextContent);
        Assert.Null(open.GetAttribute("aria-label"));

        // Nothing in the row answers to the bare title any more, so a selector
        // written for one of these controls cannot land on the other.
        Assert.Empty(view.FindAll("[aria-label='Write it down']"));
    }

    /// <summary>
    /// Naming the line costs it none of the facts it was already carrying.
    /// <para>
    /// The status badge and the metadata line live inside the button, and the
    /// metadata line goes to the trouble of writing out what a glyph means so a
    /// reader hears "Reminder 09:00". An <c>aria-label</c> here would have been
    /// the whole name and dropped every one of those on the floor — which is why
    /// the act is named by a visually hidden word instead.
    /// </para>
    /// </summary>
    [Fact]
    public void The_line_still_reads_out_the_whole_row()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow(
                "a",
                "Write it down",
                Group: "Tasks",
                Due: "Today",
                Status: "In progress"))
            .Add(t => t.OnToggle, _ => { })
            .Add(t => t.OnSelected, (string _) => { })
            .Add(t => t.TestId, "row"));

        var open = view.Find("[data-testid='row-open']");

        Assert.StartsWith("Open", open.TextContent);
        Assert.Contains("Write it down", open.TextContent);
        Assert.Contains("In progress", open.TextContent);
        Assert.Contains("Today", open.TextContent);
        Assert.Contains("Tasks", open.TextContent);
    }

    /// <summary>Picked is not the same as open. The detail pane's row already
    /// wore <c>task-item--selected</c>, so a second meaning on that class would
    /// have made "the row I am reading" and "one of the rows I am about to
    /// retag" look identical — and
    /// <c>.devbook/design/interaction-guidelines.md#focus-and-selection</c> asks for
    /// selection to be distinct from hover and from focus, not for it to borrow
    /// another state's paint.</summary>
    [Fact]
    public void A_picked_row_wears_a_class_of_its_own()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Write it down"))
            .Add(t => t.Selectable, true)
            .Add(t => t.SelectionChanged, (TaskSelectionToggle _) => { })
            .Add(t => t.SelectionChecked, true)
            .Add(t => t.TestId, "row"));

        var row = view.Find("[data-testid='row']");

        Assert.Contains("task-item--picked", row.ClassList);
        Assert.DoesNotContain("task-item--selected", row.ClassList);
    }

    /// <summary>
    /// Every row of a list that asked for selection carries a box, whether or not
    /// anything is picked yet.
    /// <para>
    /// This used to be a weaker claim, and the weakness was the point of it: the
    /// gutter was drawn on every selectable row and revealed by hover and by
    /// focus, so what the list had to promise was only that the boxes stopped
    /// coming and going <em>once something was selected</em>. That premise is
    /// gone. <see cref="TaskListView.SelectionEnabled"/> is the mode — a host
    /// turns it on when a reader asks to pick rows and off again when they are
    /// done — so a rendered gutter is already a gutter somebody asked for, and
    /// revealing it a second time on hover would say nothing.
    /// </para>
    /// <para>
    /// Asserted on the box rather than on a class, because the visibility is no
    /// longer a state the stylesheet holds: a box either exists on the row or it
    /// does not.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_row_of_a_list_in_selection_mode_carries_a_box()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIds, new[] { "b" })
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> _) => { })
            .Add(l => l.TestId, "list"));

        foreach (var id in new[] { "a", "b", "c" })
        {
            Assert.Single(view.FindAll($"[data-testid='list-{id}-select']"));
            Assert.Single(view.FindAll($"[data-testid='list-{id}'] .task-item__gutter"));
        }
    }

    /// <summary>And no row carries one with the mode off, which is the other half
    /// of the same fact: the list is the only thing that decides whether this
    /// column of boxes exists.</summary>
    [Fact]
    public void With_the_mode_off_no_row_carries_a_box()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> _) => { })
            .Add(l => l.TestId, "list"));

        Assert.Empty(view.FindAll(".task-item__gutter"));
    }

    [Fact]
    public void Picking_a_row_reports_the_whole_selection_back()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyCollection<string> reported = [];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> ids) => reported = ids)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-b-select'] input").Click();

        Assert.Equal(["b"], reported);
    }

    /// <summary>Pressing the same box again gives the row back. The set is the
    /// host's, so what comes back is the whole of it rather than a difference the
    /// host would have to apply itself.</summary>
    [Fact]
    public void Pressing_a_picked_row_again_gives_it_back()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyCollection<string>? reported = null;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIds, new[] { "a", "b" })
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> ids) => reported = ids)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-select'] input").Click();

        Assert.Equal(["b"], reported);
    }

    /// <summary>
    /// Shift takes everything between the last box pressed and this one.
    /// <para>
    /// The anchor is the last row toggled rather than the open row: a reader
    /// picking a run of rows has not opened any of them, and pairing the gesture
    /// with the detail pane would make a range depend on something they were not
    /// looking at.
    /// </para>
    /// </summary>
    [Fact]
    public void Shift_takes_the_range_between_the_last_box_and_this_one()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyCollection<string> reported = [];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> ids) => reported = ids)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-a-select'] input").Click();

        // The host applies what it was told before the second press, the way a
        // real one does.
        view.Render(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIds, reported)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> ids) => reported = ids)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-c-select'] input").Click(new MouseEventArgs { ShiftKey = true });

        Assert.Equal(["a", "b", "c"], reported.OrderBy(id => id));
    }

    /// <summary>A shift with no anchor behind it is an ordinary press. Nothing
    /// has been toggled yet, so there is no range to take — and guessing one from
    /// the top of the list would take rows the reader never went near.</summary>
    [Fact]
    public void Shift_with_nothing_pressed_before_it_takes_one_row()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        IReadOnlyCollection<string> reported = [];

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> ids) => reported = ids)
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-c-select'] input").Click(new MouseEventArgs { ShiftKey = true });

        Assert.Equal(["c"], reported);
    }

    /// <summary>Picking a row is not opening it. The box sits outside the row's
    /// own button, so the two gestures cannot be confused — which is what keeps
    /// click-to-open exactly as it was.</summary>
    [Fact]
    public void Picking_a_row_does_not_open_it()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var opened = new List<string>();

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, Three)
            .Add(l => l.SelectionEnabled, true)
            .Add(l => l.SelectedIdsChanged, (IReadOnlyCollection<string> _) => { })
            .Add(l => l.OnSelected, (string id) => opened.Add(id))
            .Add(l => l.TestId, "list"));

        view.Find("[data-testid='list-b-select'] input").Click();

        Assert.Empty(opened);
    }
    // --- Where Escape stops ------------------------------------------------
    //
    // Both fields in this list consume Escape, and both are inside a host that
    // may consume it too. TaskEscapeHarness is a host with a keydown handler
    // above the list, so these can assert the half no other test can see: what
    // the key did *not* reach. The record is the harness's own list of keys,
    // because a key that went nowhere is indistinguishable from a key nobody
    // pressed unless something above is counting.

    /// <summary>
    /// Escape in a row's rename belongs to that rename, and stops there.
    /// <para>
    /// The field abandons the title, which every other test here already covers.
    /// What this one adds is that the host above the list never hears it: a host
    /// whose Escape means something of its own — leave the selection, close the
    /// pane beside the list — would otherwise take that decision as well, out of
    /// the one keystroke the reader spent on backing out of a rename.
    /// </para>
    /// </summary>
    [Fact]
    public void Escape_in_a_rename_stops_at_the_row_it_was_typed_in()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskEscapeHarness>();

        view.Find("[data-testid='list-a-edit']").Click();
        view.Find("[data-testid='list-a-rename']").Input("Abandoned");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // The rename's own half, so that a boundary which also broke the
        // abandoning would not pass.
        Assert.Empty(view.Instance.Renames);
        Assert.Equal("First", view.Find("[data-testid='list-a-title']").TextContent);

        // And the half this harness exists for.
        Assert.Empty(view.Instance.HostKeys);
    }

    /// <summary>The same field the step lists use, which is open from the start and
    /// has no pencil behind it. Escape there puts the title back rather than
    /// closing anything — and it is still the field's key rather than the
    /// host's.</summary>
    [Fact]
    public void Escape_in_an_always_open_title_stops_there_too()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskEscapeHarness>(p => p
            .Add(h => h.DirectRename, true));

        view.Find("[data-testid='list-a-rename']").Input("Abandoned");
        view.Find("[data-testid='list-a-rename']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(view.Instance.Renames);
        Assert.Equal("First", view.Find("[data-testid='list-a-rename']").GetAttribute("value"));
        Assert.Empty(view.Instance.HostKeys);
    }

    /// <summary>Escape in the composer clears what was typed into it and stays put,
    /// and the host hears nothing: a task that does not exist yet is still a draft
    /// somebody is throwing away, and throwing it away is not leaving the
    /// list.</summary>
    [Fact]
    public void Escape_in_the_add_field_stops_at_the_list()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskEscapeHarness>();

        view.Find("[data-testid='list-add-input']").Input("Never mind");
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(view.Instance.Added);

        var field = view.Find("[data-testid='list-add-input']");

        Assert.True(string.IsNullOrEmpty(field.GetAttribute("value")));
        Assert.Empty(view.Instance.HostKeys);
    }

    /// <summary>
    /// A row's own line is outside the boundary, and has to be: it is where a
    /// reader scanning the list with the keyboard stands, and the row holds no
    /// draft that Escape could put back.
    /// <para>
    /// So this is the one place a host can hear the key from — the same split the
    /// bulk bar draws between a group's trigger and the controls it opens.
    /// </para>
    /// </summary>
    [Fact]
    public void Escape_on_a_rows_line_is_the_hosts_to_answer()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskEscapeHarness>();

        view.Find("[data-testid='list-a-open']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(["Escape"], view.Instance.HostKeys);
    }

    /// <summary>
    /// And the list says so rather than leaving the host to read the key off the
    /// DOM: Escape on a row is reported as one thing the host can answer.
    /// <para>
    /// It is a hook and not a wrapper the host puts around the list, because there
    /// is nothing above the rows for a host to attach to — this component's own
    /// markup is what a row's line sits in, and the host's alternative was a div
    /// around a flex column of four elements whose gaps are part of the layout.
    /// </para>
    /// <para>
    /// Only from the row's line. A field's Escape is the field's, and a control
    /// the host put in a row's action slot keeps its own — a select closing the
    /// list the browser opened is not a reader asking to leave the list.
    /// </para>
    /// </summary>
    [Fact]
    public void Escape_on_a_rows_line_is_reported_as_a_dismissal()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskEscapeHarness>();

        view.Find("[data-testid='list-a-open']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, view.Instance.Dismissals);

        // The two fields are not a way out of the list, and this is the same fact
        // the host-key tests state from the other side.
        view.Find("[data-testid='list-add-input']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        view.Find("[data-testid='list-b-edit']").Click();
        view.Find("[data-testid='list-b-rename']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, view.Instance.Dismissals);
    }

    /// <summary>
    /// What a task was filed as opens the metadata line, ahead of the list it
    /// belongs to and of everything about time; what is under the title — the
    /// steps — comes with it.
    /// <para>
    /// A backlog row used to show nothing of this: a prompt and a task looked the
    /// same until opened. The kind is the host's glyph and word, handed in already
    /// formatted like a due date. It is the one detail drawn as its glyph alone —
    /// the mark is the fact — so the word is for the tooltip and the screen
    /// reader, hidden rather than dropped.
    /// </para>
    /// </summary>
    [Fact]
    public void A_kind_opens_the_line_drawn_as_the_hosts_glyph()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it", Group: "Tasks", Kind: new TaskKind("✨", "prompt"), StepsDone: 1, StepCount: 3, Due: "Friday"))
            .Add(t => t.TestId, "row"));

        Assert.Equal(["kind", "steps", "group", "due"], DetailKinds(view));

        var kind = view.Find(".task-item__detail--kind");
        var glyph = kind.QuerySelector(".task-item__glyph");
        Assert.NotNull(glyph);
        Assert.Equal("✨", glyph.TextContent);
        Assert.Equal("true", glyph.GetAttribute("aria-hidden"));

        // The word is there for a pointer and for a screen reader, and for
        // nothing else: every visible child of the detail is the glyph.
        Assert.Equal("Type: prompt", kind.GetAttribute("title"));
        Assert.Equal(["Type", "prompt"], kind.QuerySelectorAll(".sr-only").Select(span => span.TextContent));
        Assert.All(kind.Children.Where(child => !child.ClassList.Contains("sr-only")),
            child => Assert.Contains("task-item__glyph", child.ClassList));
    }

    /// <summary>
    /// The one thing that outranks a blocked row's "waiting for" is the mark. The
    /// wait leads the facts because everything after it is moot until it is
    /// fixed; the mark is not a fact about progress, and a mark that moved to
    /// second place on the rows that happen to be blocked could not be scanned
    /// for down a column.
    /// </summary>
    [Fact]
    public void A_kind_stays_first_even_when_the_row_is_blocked()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<TaskListView>(p => p
            .Add(l => l.Tasks, (IReadOnlyList<TaskRow>)
            [
                new("draft", "Write the draft", Group: "Prompts", Kind: new TaskKind("✨", "prompt")),
                new("review", "Review it", Group: "Prompts", Kind: new TaskKind("✨", "prompt"), DependsOn: ["draft"], Due: "Friday")
            ])
            .Add(l => l.GroupCompleted, false)
            .Add(l => l.TestId, "list"));

        Assert.Equal(["kind", "blocked", "group", "due"], DetailKinds(view.Find("[data-testid='list-review']")));
    }

    /// <summary>
    /// The mark stands in for the content glyphs. "✨ ≡ 2 of 5 📝 Note" read as
    /// three facts; "✨ 2 of 5 Note" is one statement about one thing. The facts
    /// about time keep their glyphs, because those are what tell a deadline from
    /// an alarm — and a screen reader still hears "Steps 2 of 5".
    /// </summary>
    [Fact]
    public void Under_a_kind_the_step_count_and_the_note_follow_as_words_alone()
    {
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it", Kind: new TaskKind("✨", "prompt"), StepsDone: 2, StepCount: 5, Note: true, Due: "Friday"))
            .Add(t => t.TestId, "row"));

        Assert.Equal(["kind", "steps", "note", "due"], DetailKinds(view));

        var steps = view.Find(".task-item__detail--steps");
        Assert.Empty(steps.QuerySelectorAll(".task-item__glyph"));
        Assert.Equal("Steps", steps.QuerySelector(".sr-only")!.TextContent);
        Assert.Equal("Steps2 of 5", steps.TextContent);

        var note = view.Find(".task-item__detail--note");
        Assert.Empty(note.QuerySelectorAll(".task-item__glyph"));
        Assert.Empty(note.QuerySelectorAll(".sr-only"));
        Assert.Equal("Note", note.TextContent);

        Assert.Equal("🗓", view.Find(".task-item__detail--due .task-item__glyph").TextContent);
    }

    [Fact]
    public void Without_a_kind_the_content_glyphs_are_drawn_as_before()
    {
        // A step in a checklist has no kind, and its line is what it always was.
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it", StepsDone: 2, StepCount: 5, Note: true))
            .Add(t => t.TestId, "row"));

        Assert.Equal("≡", view.Find(".task-item__detail--steps .task-item__glyph").TextContent);
        Assert.Equal("📝", view.Find(".task-item__detail--note .task-item__glyph").TextContent);
    }

    private static IEnumerable<string> DetailKinds(IRenderedComponent<TaskItem> row) => DetailKinds(row.Find("li"));

    private static IEnumerable<string> DetailKinds(AngleSharp.Dom.IElement row) =>
        row.QuerySelectorAll(".task-item__meta .task-item__detail")
            .Select(detail => detail.ClassList.Single(name => name.StartsWith("task-item__detail--", StringComparison.Ordinal))["task-item__detail--".Length..]);

    [Fact]
    public void Only_the_kind_takes_a_glyph_from_the_host()
    {
        // The glyph follows from what kind of fact a detail is, so a caller cannot
        // hand the row a date wearing an alarm clock. The kind is the one place
        // the host's glyph is read, because its values are the host's too.
        Assert.Equal("✨", new TaskDetail(TaskDetailKind.Kind, "prompt") { KindGlyph = "✨" }.Glyph);
        Assert.Equal("🗓", new TaskDetail(TaskDetailKind.Due, "Friday") { KindGlyph = "✨" }.Glyph);
        Assert.Equal("Due", new TaskDetail(TaskDetailKind.Due, "Friday").Title);
    }

    [Fact]
    public void A_row_with_no_kind_says_nothing_about_one()
    {
        // A checklist of steps has no kinds, and a row that marked every step as
        // a task would be a line about nothing.
        using var context = new BunitContext();

        var view = context.Render<TaskItem>(p => p
            .Add(t => t.Task, new TaskRow("a", "Ship it", Group: "Tasks"))
            .Add(t => t.TestId, "row"));

        Assert.Empty(view.FindAll(".task-item__detail--kind"));
        Assert.Null(new TaskRow("a", "Ship it").Kind);
    }
}
