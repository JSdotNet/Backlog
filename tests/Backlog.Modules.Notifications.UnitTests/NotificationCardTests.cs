using Backlog.Modules.Notifications.UI.Components;

using Bunit;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// The notification centre's question card: its Markdown body with Mermaid through DiagramView,
/// the answer control each question shape gets, Acknowledge on an alert, and how a settled card
/// says what happened.
/// </summary>
public sealed class NotificationCardTests
{
    private static readonly NotificationCardAnswerSpec YesNo = new(
    [
        new NotificationCardChoice("yes", "Yes, run it", NotificationCardChoiceStyle.Primary),
        new NotificationCardChoice("no", "Not now")
    ]);

    private static NotificationCardModel Question(NotificationCardAnswerSpec? spec = null) => new(
        "n1",
        NotificationCardKind.Question,
        NotificationCardSeverity.Warning,
        "Run the migration against staging?",
        "Session sync-version-check wants to apply 0042_add_device_kind.",
        "3 tables changed.\n\n```mermaid\nflowchart LR\n  A --> B\n```",
        "MCP",
        "2 min ago",
        spec ?? YesNo,
        NotificationCardState.Open);

    private static NotificationCardModel Alert() => new(
        "n2", NotificationCardKind.Alert, NotificationCardSeverity.Info, "Remark left on Storage and sync",
        "Does the reply container need its own TTL?", string.Empty, "Devbook", "1 h ago", null, NotificationCardState.Open);

    private static BunitContext Context()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    [Fact]
    public void The_body_is_markdown_and_a_mermaid_fence_draws_through_DiagramView()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question()));

        var body = card.Find("[data-testid='notification-card-body']");
        Assert.Contains("3 tables changed.", body.TextContent);
        Assert.NotNull(body.QuerySelector("[data-testid='diagram-view']"));
    }

    [Fact]
    public void A_run_stages_fence_in_the_body_draws_steps_and_opening_one_answers_nothing()
    {
        using var context = Context();
        var replies = 0;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question() with { BodyMarkdown = "## Stages\n\n```run-stages\nReview · done: No findings.\n```" })
            .Add(c => c.OnAnswer, _ => replies++));

        card.Find("[data-testid='notification-card-body'] [data-testid='flow-step-toggle']").Click();

        Assert.False(card.Find("[data-testid='run-stages-report']").HasAttribute("hidden"));
        Assert.Equal(0, replies);
    }

    [Fact]
    public void A_single_choice_question_draws_one_button_per_set_answer_and_answers_with_the_one_pressed()
    {
        using var context = Context();
        NotificationCardReply? reply = null;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question())
            .Add(c => c.OnAnswer, r => reply = r));

        Assert.Equal(2, card.FindAll("[data-testid^='notification-card-choice-']").Count);
        Assert.Contains("btn--primary", card.Find("[data-testid='notification-card-choice-yes']").ClassName);

        card.Find("[data-testid='notification-card-choice-no']").Click();

        Assert.Equal(["no"], reply!.ChoiceIds);
        Assert.Null(reply.Text);
    }

    [Fact]
    public void A_destructive_choice_draws_as_a_danger_button()
    {
        using var context = Context();
        var spec = new NotificationCardAnswerSpec([new("keep", "Keep"), new("drop", "Drop it", NotificationCardChoiceStyle.Destructive)]);

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));

        Assert.Contains("btn--danger", card.Find("[data-testid='notification-card-choice-drop']").ClassName);
    }

    [Fact]
    public void A_multiple_choice_question_draws_checkboxes_and_answers_with_every_pick_in_the_questions_order()
    {
        using var context = Context();
        NotificationCardReply? reply = null;
        var spec = new NotificationCardAnswerSpec(
            [new("pair", "Pair a phone"), new("capture", "Capture from the phone"), new("pace", "Roadmap pace")],
            AllowMultiple: true);

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, r => reply = r));

        Assert.Empty(card.FindAll("[data-testid^='notification-card-choice-']"));
        card.Find("[data-testid='notification-card-check-pace'] input").Change(true);
        card.Find("[data-testid='notification-card-check-pair'] input").Change(true);
        card.Find("[data-testid='notification-card-submit']").Click();

        Assert.Equal(["pair", "pace"], reply!.ChoiceIds);
    }

    [Fact]
    public void A_multiple_choice_answer_waits_until_the_picks_fit_the_minimum()
    {
        using var context = Context();
        var spec = new NotificationCardAnswerSpec([new("a", "A"), new("b", "B"), new("c", "C")], AllowMultiple: true, MinChoices: 2);

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));
        card.Find("[data-testid='notification-card-check-a'] input").Change(true);

        Assert.True(card.Find("[data-testid='notification-card-submit']").HasAttribute("disabled"));
        Assert.Contains("Pick 2 to 3", card.Markup);
    }

    [Fact]
    public void An_open_question_draws_a_plain_text_box_and_sends_what_was_typed()
    {
        using var context = Context();
        NotificationCardReply? reply = null;
        var spec = new NotificationCardAnswerSpec([], Open: new NotificationCardOpenAnswer("Write an answer…", 200));

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, r => reply = r));

        var box = card.Find("[data-testid='notification-card-open'] textarea");
        Assert.Equal("200", box.GetAttribute("maxlength"));
        box.Input("  Ship it on Friday  ");
        card.Find("[data-testid='notification-card-send']").Click();

        Assert.Empty(reply!.ChoiceIds);
        Assert.Equal("Ship it on Friday", reply.Text);
    }

    [Fact]
    public void Sending_an_empty_box_asks_for_an_answer_instead_of_answering_nothing()
    {
        using var context = Context();
        var answered = false;
        var spec = new NotificationCardAnswerSpec([], Open: new NotificationCardOpenAnswer());

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, _ => answered = true));

        card.Find("[data-testid='notification-card-send']").Click();

        Assert.False(answered);
        Assert.Contains("Write an answer first.", card.Find("[data-testid='notification-card-error']").TextContent);
    }

    [Fact]
    public void Choices_with_an_open_answer_draw_both()
    {
        using var context = Context();
        var spec = YesNo with { Open = new NotificationCardOpenAnswer() };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));

        Assert.Equal(2, card.FindAll("[data-testid^='notification-card-choice-']").Count);
        Assert.NotNull(card.Find("[data-testid='notification-card-open'] textarea"));
    }

    private static readonly NotificationCardAnswerSpec Validation = new(
    [
        new NotificationCardChoice("approve", "Approve", NotificationCardChoiceStyle.Primary),
        new NotificationCardChoice("revise", "Revise", TakesText: true, Placeholder: "What should change?"),
        new NotificationCardChoice("reject", "Reject", NotificationCardChoiceStyle.Destructive)
    ]);

    [Fact]
    public void Picking_a_choice_that_takes_text_asks_for_its_words_and_sends_nothing_yet()
    {
        using var context = Context();
        var answered = false;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(Validation))
            .Add(c => c.OnAnswer, _ => answered = true));

        Assert.Empty(card.FindAll("[data-testid='notification-card-choice-text']"));

        card.Find("[data-testid='notification-card-choice-revise']").Click();

        Assert.False(answered);
        var box = card.Find("[data-testid='notification-card-choice-text'] textarea");
        Assert.Equal("What should change?", box.GetAttribute("placeholder"));
        Assert.Equal("2000", box.GetAttribute("maxlength"));
        Assert.True(card.Find("[data-testid='notification-card-choice-send']").HasAttribute("disabled"));
    }

    [Fact]
    public void A_choice_that_takes_text_answers_with_the_choice_and_the_words()
    {
        using var context = Context();
        NotificationCardReply? reply = null;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(Validation))
            .Add(c => c.OnAnswer, r => reply = r));

        card.Find("[data-testid='notification-card-choice-revise']").Click();
        card.Find("[data-testid='notification-card-choice-text'] textarea").Input("   ");
        Assert.True(card.Find("[data-testid='notification-card-choice-send']").HasAttribute("disabled"));

        card.Find("[data-testid='notification-card-choice-text'] textarea").Input("  The toast overlaps the header  ");
        card.Find("[data-testid='notification-card-choice-send']").Click();

        Assert.Equal(["revise"], reply!.ChoiceIds);
        Assert.Equal("The toast overlaps the header", reply.Text);
    }

    [Fact]
    public void A_choices_text_box_keeps_to_the_open_answers_limit()
    {
        using var context = Context();
        var spec = Validation with { Open = new NotificationCardOpenAnswer(MaxLength: 300) };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));
        card.Find("[data-testid='notification-card-choice-revise']").Click();

        Assert.Equal("300", card.Find("[data-testid='notification-card-choice-text'] textarea").GetAttribute("maxlength"));
    }

    [Fact]
    public void Cancelling_a_choices_words_puts_the_box_away_and_the_plain_choices_still_answer_at_once()
    {
        using var context = Context();
        NotificationCardReply? reply = null;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(Validation))
            .Add(c => c.OnAnswer, r => reply = r));

        card.Find("[data-testid='notification-card-choice-revise']").Click();
        card.Find("[data-testid='notification-card-choice-cancel']").Click();

        Assert.Empty(card.FindAll("[data-testid='notification-card-choice-text']"));
        Assert.Null(reply);

        card.Find("[data-testid='notification-card-choice-approve']").Click();

        Assert.Equal(["approve"], reply!.ChoiceIds);
        Assert.Null(reply.Text);
    }

    [Fact]
    public void A_quiet_choice_draws_as_a_small_ghost_action_after_the_buttons_and_answers_at_once()
    {
        using var context = Context();
        NotificationCardReply? reply = null;
        var spec = new NotificationCardAnswerSpec(
        [
            new NotificationCardChoice("approve", "Approve", NotificationCardChoiceStyle.Primary),
            new NotificationCardChoice("reject", "Reject", NotificationCardChoiceStyle.Destructive),
            new NotificationCardChoice("dismiss", "Dismiss", Quiet: true)
        ]);

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, r => reply = r));

        var row = card.Find("[data-testid='notification-card-choices']");
        Assert.Null(row.QuerySelector("[data-testid='notification-card-choice-dismiss']"));
        Assert.Equal(2, row.QuerySelectorAll(".btn").Length);

        var dismiss = card.Find("[data-testid='notification-card-quiet-choices'] [data-testid='notification-card-choice-dismiss']");
        Assert.Contains("btn--ghost", dismiss.ClassList);
        Assert.Contains("btn--small", dismiss.ClassList);

        dismiss.Click();

        Assert.Equal(["dismiss"], reply!.ChoiceIds);
        Assert.Null(reply.Text);
    }

    [Fact]
    public void A_quiet_choice_stays_last_below_the_words_a_choice_asks_for()
    {
        using var context = Context();
        var spec = Validation with { Choices = [.. Validation.Choices, new NotificationCardChoice("dismiss", "Dismiss", Quiet: true)] };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));
        card.Find("[data-testid='notification-card-choice-revise']").Click();

        Assert.NotNull(card.Find("[data-testid='notification-card-choice-text']"));
        var last = card.FindAll("[data-testid='notification-card-answer'] button, [data-testid='notification-card-answer'] textarea")[^1];
        Assert.Equal("notification-card-choice-dismiss", last.GetAttribute("data-testid"));
    }

    [Fact]
    public void A_quiet_choice_does_not_count_towards_the_wrapping_grid()
    {
        using var context = Context();
        var spec = new NotificationCardAnswerSpec(
        [
            .. Enumerable.Range(1, 6).Select(n => new NotificationCardChoice($"c{n}", $"Choice {n}")),
            new NotificationCardChoice("dismiss", "Dismiss", Quiet: true)
        ]);

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(spec)));

        Assert.DoesNotContain("notification-card__actions--many", card.Find("[data-testid='notification-card-choices']").ClassList);
    }

    [Fact]
    public void Seven_or_eight_choices_lay_out_as_a_wrapping_grid_and_fewer_stay_one_row()
    {
        using var context = Context();
        var eight = new NotificationCardAnswerSpec([.. Enumerable.Range(1, 8).Select(n => new NotificationCardChoice($"c{n}", $"Choice {n}"))]);
        var seven = eight with { Choices = eight.Choices.Take(7).ToList() };
        var six = eight with { Choices = eight.Choices.Take(6).ToList() };

        var eightCard = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(eight)));
        var sevenCard = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(seven)));
        var sixCard = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question(six)));

        Assert.Equal(8, eightCard.FindAll("[data-testid^='notification-card-choice-']").Count);
        Assert.Contains("notification-card__actions--many", eightCard.Find("[data-testid='notification-card-choices']").ClassList);
        Assert.Contains("notification-card__actions--many", sevenCard.Find("[data-testid='notification-card-choices']").ClassList);
        Assert.DoesNotContain("notification-card__actions--many", sixCard.Find("[data-testid='notification-card-choices']").ClassList);
    }

    [Fact]
    public void A_question_that_takes_a_note_sends_it_with_the_choice_pressed()
    {
        using var context = Context();
        NotificationCardReply? reply = null;
        var spec = YesNo with { Note = new NotificationCardOpenAnswer("Why, or anything the asker should know", 4000) };

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, r => reply = r));

        var note = card.Find("[data-testid='notification-card-note']");
        Assert.Contains("Add a note (optional)", note.TextContent);
        var box = note.QuerySelector("textarea")!;
        Assert.Equal("4000", box.GetAttribute("maxlength"));
        Assert.Equal("Why, or anything the asker should know", box.GetAttribute("placeholder"));

        box.Input("  After the nightly backup  ");
        card.Find("[data-testid='notification-card-choice-yes']").Click();

        Assert.Equal(["yes"], reply!.ChoiceIds);
        Assert.Equal("After the nightly backup", reply.Note);
    }

    [Fact]
    public void A_note_goes_with_an_open_answer_and_an_empty_note_sends_none()
    {
        using var context = Context();
        var replies = new List<NotificationCardReply>();
        var spec = new NotificationCardAnswerSpec([], Open: new NotificationCardOpenAnswer(), Note: new NotificationCardOpenAnswer());

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question(spec))
            .Add(c => c.OnAnswer, r => replies.Add(r)));

        card.Find("[data-testid='notification-card-open'] textarea").Input("Signals");
        card.Find("[data-testid='notification-card-send']").Click();
        card.Find("[data-testid='notification-card-note'] textarea").Input("Short and plain");
        card.Find("[data-testid='notification-card-send']").Click();

        Assert.Null(replies[0].Note);
        Assert.Equal("Signals", replies[1].Text);
        Assert.Equal("Short and plain", replies[1].Note);
    }

    [Fact]
    public void A_question_without_a_note_draws_no_note_box()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question()));

        Assert.Empty(card.FindAll("[data-testid='notification-card-note']"));
    }

    [Fact]
    public void An_alert_offers_acknowledge()
    {
        using var context = Context();
        var acknowledged = false;

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Alert())
            .Add(c => c.OnAcknowledge, () => acknowledged = true));

        card.Find("[data-testid='notification-card-acknowledge']").Click();

        Assert.True(acknowledged);
        Assert.Equal("Alert", card.Find("[data-testid='notification-card-kind']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-severity']"));
        Assert.Empty(card.FindAll("[data-testid='notification-card-action']"));
    }

    [Fact]
    public void An_alerts_actions_lead_acknowledge_and_raise_the_one_pressed()
    {
        using var context = Context();
        NotificationCardAction? pressed = null;
        var openSessions = new NotificationCardAction("Open Sessions", "backlog://window/sessions?session=loop-1");
        var model = Alert() with { Actions = [openSessions, new NotificationCardAction("Open Schedules", "backlog://window/sessions?page=schedules")] };

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OnAction, action => pressed = action));

        var buttons = card.FindAll("[data-testid='notification-card-answer'] button");
        Assert.Equal(["Open Sessions", "Open Schedules", "Acknowledge"], buttons.Select(button => button.TextContent.Trim()));

        card.FindAll("[data-testid='notification-card-action']")[0].Click();

        Assert.Equal(openSessions, pressed);
    }

    [Fact]
    public void A_settled_alert_offers_no_actions()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(
            c => c.Model,
            Alert() with { State = NotificationCardState.Acknowledged, Actions = [new NotificationCardAction("Open run", "backlog://window/sessions?session=run-1")] }));

        Assert.Empty(card.FindAll("[data-testid='notification-card-action']"));
    }

    [Fact]
    public void A_refused_answer_shows_its_reason_beside_the_controls_that_can_answer_again()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p
            .Add(c => c.Model, Question())
            .Add(c => c.ErrorMessage, "The question is already answered."));

        Assert.Contains("already answered", card.Find("[data-testid='notification-card-error']").TextContent);
        Assert.NotEmpty(card.FindAll("[data-testid^='notification-card-choice-']"));
    }

    [Fact]
    public void An_answered_question_shows_the_winning_answer_and_the_device_it_came_from_and_no_controls()
    {
        using var context = Context();
        var answered = Question() with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(Answer: "Yes, run it", Device: "phone", When: "1 min ago")
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        Assert.Equal("Answered from phone · 1 min ago", card.Find("[data-testid='notification-card-outcome']").TextContent);
        // Handed only the whole answer, the card sets it in the answer block.
        Assert.Equal("Yes, run it", card.Find("[data-testid='notification-card-answer-text']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-answer']"));
        Assert.Equal("Answered", card.Find("[data-testid='notification-card-state']").TextContent);
    }

    [Fact]
    public void An_answered_card_lists_the_set_answers_read_only_and_marks_the_chosen_with_a_tick_and_a_word()
    {
        using var context = Context();
        var answered = Question() with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(Answer: "Yes, run it", Device: "phone", When: "1 min ago", ChosenIds: ["yes"])
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        var yes = card.Find("[data-testid='notification-card-settled-choice-yes']");
        var no = card.Find("[data-testid='notification-card-settled-choice-no']");
        Assert.Equal("true", yes.GetAttribute("data-chosen"));
        Assert.Equal("false", no.GetAttribute("data-chosen"));
        Assert.Contains("Chosen", yes.QuerySelector("[data-testid='notification-card-chosen']")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(yes.QuerySelector("svg.check-icon"));
        Assert.Null(no.QuerySelector("[data-testid='notification-card-chosen']"));
        // Read-only: nothing on a settled card answers.
        Assert.Empty(card.FindAll("button"));
        // The choice is marked in the list, so there are no words to set apart.
        Assert.Empty(card.FindAll("[data-testid='notification-card-answer-block']"));
    }

    [Fact]
    public void A_multiple_choice_answer_marks_every_pick()
    {
        using var context = Context();
        var spec = new NotificationCardAnswerSpec(
            [new NotificationCardChoice("a", "A"), new NotificationCardChoice("b", "B"), new NotificationCardChoice("c", "C")],
            AllowMultiple: true);
        var answered = Question(spec) with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(ChosenIds: ["a", "c"])
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        Assert.Equal(
            ["true", "false", "true"],
            card.FindAll("[data-testid^='notification-card-settled-choice-']").Select(choice => choice.GetAttribute("data-chosen")));
    }

    [Fact]
    public void A_chosen_id_the_question_does_not_list_shows_the_whole_answer_instead_of_the_list()
    {
        using var context = Context();
        var answered = Question() with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(Answer: "maybe", Device: "phone", ChosenIds: ["maybe"])
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        Assert.Empty(card.FindAll("[data-testid='notification-card-settled-choices']"));
        Assert.Contains("maybe", card.Find("[data-testid='notification-card-answer-block']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_in_words_and_its_note_sit_in_the_answer_block_above_the_outcome_line()
    {
        using var context = Context();
        var spec = new NotificationCardAnswerSpec(
            [new NotificationCardChoice("approve", "Approve"), new NotificationCardChoice("revise", "Revise", TakesText: true)]);
        var answered = Question(spec) with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(Device: "this desktop", ChosenIds: ["revise"], Text: "Move the toast", Note: "Before Friday")
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        var block = card.Find("[data-testid='notification-card-answer-block']");
        Assert.Equal("Move the toast", block.QuerySelector("[data-testid='notification-card-answer-text']")!.TextContent);
        Assert.Equal("Note: Before Friday", block.QuerySelector("[data-testid='notification-card-answer-note']")!.TextContent);
        Assert.Contains("Answer", block.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", card.Find("[data-testid='notification-card-settled-choice-revise']").GetAttribute("data-chosen"));
        // The block comes before the outcome line.
        var markup = card.Markup;
        Assert.True(
            markup.IndexOf("notification-card-answer-block", StringComparison.Ordinal) < markup.IndexOf("notification-card-outcome", StringComparison.Ordinal));
    }

    [Fact]
    public void An_open_answer_sits_in_the_answer_block()
    {
        using var context = Context();
        var answered = Question(new NotificationCardAnswerSpec([], Open: new NotificationCardOpenAnswer())) with
        {
            State = NotificationCardState.Answered,
            Outcome = new NotificationCardOutcome(Device: "phone", ChosenIds: [], Text: "Signals")
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, answered));

        Assert.Equal("Signals", card.Find("[data-testid='notification-card-answer-text']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-settled-choices']"));
    }

    [Fact]
    public void An_acknowledged_alert_draws_no_answer_block()
    {
        using var context = Context();
        var acknowledged = Alert() with { State = NotificationCardState.Acknowledged, Outcome = new NotificationCardOutcome(When: "just now") };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, acknowledged));

        Assert.Equal("Acknowledged · just now", card.Find("[data-testid='notification-card-outcome']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-answer-block']"));
        Assert.Empty(card.FindAll("button"));
    }

    [Fact]
    public void A_closed_question_shows_its_reason()
    {
        using var context = Context();
        var closed = Question() with
        {
            State = NotificationCardState.Closed,
            Outcome = new NotificationCardOutcome(Reason: "Session archived")
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, closed));

        Assert.Equal("Closed", card.Find("[data-testid='notification-card-outcome']").TextContent);
        Assert.Equal("Session archived", card.Find("[data-testid='notification-card-answer-text']").TextContent);
        Assert.Equal("closed", card.Find("article").GetAttribute("data-state"));
    }

    [Fact]
    public void A_closed_question_draws_its_reason_verbatim_in_the_answer_block_so_an_answer_reads_as_one()
    {
        using var context = Context();
        var closed = Question() with
        {
            State = NotificationCardState.Closed,
            Outcome = new NotificationCardOutcome(Reason: "Answered in spec-manager by Ada: Round half even", When: "1 h ago")
        };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, closed));

        var block = card.Find("[data-testid='notification-card-answer-block']");
        Assert.Equal(
            "Answered in spec-manager by Ada: Round half even",
            block.QuerySelector("[data-testid='notification-card-answer-text']")!.TextContent);
        Assert.Equal("Closed · 1 h ago", card.Find("[data-testid='notification-card-outcome']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-settled-choices']"));
        Assert.Empty(card.FindAll("button"));
    }

    [Fact]
    public void A_closed_question_with_no_reason_says_so_on_its_outcome_line()
    {
        using var context = Context();
        var closed = Question() with { State = NotificationCardState.Closed, Outcome = new NotificationCardOutcome() };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, closed));

        Assert.Equal("Closed · no longer needs an answer", card.Find("[data-testid='notification-card-outcome']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-answer-block']"));
    }

    // --- The origin ----------------------------------------------------------------------

    private static readonly NotificationCardOrigin SpecManager =
        new("spec-manager", "Billing · #7 Rounding in invoices", "Ada Lovelace", "Agent session", "https://spec-manager.example/q/7");

    [Fact]
    public void An_origin_draws_a_system_badge_and_the_place_above_the_title()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = SpecManager }));

        var origin = card.Find("[data-testid='notification-card-origin']");
        Assert.Equal("spec-manager", origin.QuerySelector("[data-testid='notification-card-system']")!.TextContent);
        Assert.Equal("Billing · #7 Rounding in invoices", origin.QuerySelector("[data-testid='notification-card-place']")!.TextContent);
        Assert.True(
            card.Markup.IndexOf("notification-card__origin", StringComparison.Ordinal)
            < card.Markup.IndexOf("notification-card__title", StringComparison.Ordinal));
    }

    [Fact]
    public void Who_asked_and_how_sit_under_the_title()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = SpecManager }));

        Assert.Equal("Asked by Ada Lovelace", card.Find("[data-testid='notification-card-asked-by']").TextContent);
        Assert.Equal("Agent session", card.Find("[data-testid='notification-card-via']").TextContent);
        Assert.True(
            card.Markup.IndexOf("notification-card__title", StringComparison.Ordinal)
            < card.Markup.IndexOf("notification-card__asked", StringComparison.Ordinal));
    }

    [Fact]
    public void An_agents_question_marks_its_system_ai_agent_and_names_who_it_acted_for_and_its_session()
    {
        using var context = Context();
        var origin = SpecManager with { Via = "Fix rounding", Asker = NotificationCardAsker.Agent };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = origin }));

        var system = card.Find("[data-testid='notification-card-system']");
        Assert.Equal("agent", system.GetAttribute("data-asker"));
        Assert.NotNull(system.QuerySelector("svg.sparkles-icon"));
        Assert.Equal("spec-manager (AI agent)", system.TextContent.Trim());
        Assert.Equal("spec-manager · AI agent", system.GetAttribute("title"));
        Assert.Equal("for Ada Lovelace · Fix rounding", card.Find("[data-testid='notification-card-asked-by']").TextContent);
        Assert.DoesNotContain("Asked by", card.Find("[data-testid='notification-card-asked']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_agents_question_says_ai_agent_once()
    {
        using var context = Context();
        var origin = new NotificationCardOrigin("Claude Code", "JSdotNet/Backlog", Asker: NotificationCardAsker.Agent);

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = origin }));

        Assert.Empty(card.FindAll("[data-testid='notification-card-asker']"));
        Assert.Empty(card.FindAll("[data-testid='notification-card-asked']"));
        Assert.Single(card.FindAll("svg.sparkles-icon"));
    }

    [Fact]
    public void A_persons_question_is_marked_person_and_names_them()
    {
        using var context = Context();
        var origin = SpecManager with { Via = "typed in spec-manager", Asker = NotificationCardAsker.Person };

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = origin }));

        var asker = card.Find("[data-testid='notification-card-asker']");
        Assert.Equal("person", asker.GetAttribute("data-asker"));
        Assert.Equal("Person", asker.TextContent.Trim());
        Assert.NotNull(asker.QuerySelector("svg.user-check-icon"));
        Assert.Equal("Ada Lovelace", card.Find("[data-testid='notification-card-asked-by']").TextContent);
        Assert.Equal("typed in spec-manager", card.Find("[data-testid='notification-card-via']").TextContent);
    }

    [Fact]
    public void Backlogs_own_notification_is_marked_backlog()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Alert() with { Origin = new NotificationCardOrigin("Backlog", "Pairing", Asker: NotificationCardAsker.System) }));

        Assert.Equal("Backlog", card.Find("[data-testid='notification-card-asker']").TextContent.Trim());
    }

    [Fact]
    public void A_link_offers_open_in_the_system_in_a_new_window()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = SpecManager }));

        var open = card.Find("[data-testid='notification-card-open-origin']");
        Assert.Equal("Open in spec-manager ↗", open.TextContent.Trim());
        Assert.Equal("https://spec-manager.example/q/7", open.GetAttribute("href"));
        Assert.Equal("_blank", open.GetAttribute("target"));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("backlog://devbook/_/arc42.md")]
    public void A_link_that_is_not_http_or_https_offers_nothing(string link)
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Origin = SpecManager with { OpenLink = link } }));

        Assert.Empty(card.FindAll("[data-testid='notification-card-open-origin']"));
    }

    [Fact]
    public void An_origin_without_a_link_place_or_asker_draws_only_the_badge()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Alert() with { Origin = new NotificationCardOrigin("Backlog") }));

        Assert.Equal("Backlog", card.Find("[data-testid='notification-card-system']").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-place']"));
        Assert.Empty(card.FindAll("[data-testid='notification-card-asked']"));
        Assert.Empty(card.FindAll("[data-testid='notification-card-open-origin']"));
        Assert.Equal("1 h ago", card.Find(".notification-card__meta").TextContent);
    }

    [Fact]
    public void A_card_without_an_origin_names_its_source_beside_the_time_as_before()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question()));

        Assert.Equal("MCP · 2 min ago", card.Find(".notification-card__meta").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-origin']"));
    }

    [Fact]
    public void A_card_without_an_origin_marks_its_asker_with_the_source_as_the_line()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Question() with { Asker = NotificationCardAsker.Agent }));

        var asker = card.Find("[data-testid='notification-card-asker']");
        Assert.Equal("agent", asker.GetAttribute("data-asker"));
        Assert.Equal("AI agent", asker.TextContent.Trim());
        Assert.Equal("MCP", card.Find("[data-testid='notification-card-asked-by']").TextContent);
        Assert.Equal("2 min ago", card.Find(".notification-card__meta").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-card-origin']"));
    }

    [Fact]
    public void Backlogs_own_alert_without_an_origin_is_marked_backlog()
    {
        using var context = Context();

        var card = context.Render<NotificationCard>(p => p.Add(c => c.Model, Alert() with { Asker = NotificationCardAsker.System }));

        Assert.Equal("system", card.Find("[data-testid='notification-card-asker']").GetAttribute("data-asker"));
    }
}
