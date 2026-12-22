using Backlog.Modules.Notifications.Storage;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Notifications.UnitTests.Storage;

/// <summary>
/// The stored notifications: one row per notification in <c>notifications</c>, the whole
/// notification as one document. What goes in comes back out unchanged — its answer spec, its
/// accepted answer and whether that answer still waits for its handler — the open and
/// awaiting-delivery reads see only their rows, and a row that will not parse is skipped.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteNotificationRepositoryTests : IDisposable
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 41, 0, TimeSpan.Zero);
    private static readonly NotificationSubject Session = new("sessions", "session", "sess-91");

    private readonly TemporaryDirectory _temp = new("notification-tests");
    private string _dir => _temp.Path;
    private readonly SqliteNotificationRepository _repository;

    public SqliteNotificationRepositoryTests() => _repository = new SqliteNotificationRepository(_dir);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Notification Question(DateTimeOffset? at = null) => Assert.IsType<Ok<Notification>>(Notification.Publish(
        Guid.NewGuid(),
        Owner,
        new NotificationDraft(
            new NotificationSource("sessions", "run-58"),
            Session,
            NotificationKind.Question,
            NotificationSeverity.Critical,
            "Run the migration against staging?",
            "0042_add_device_kind",
            "| table | rows |\n|---|---|\n| tasks | 12k |",
            new AnswerSpec(
                [new AnswerChoice("yes", "Yes, run it", AnswerChoiceStyle.Primary), new AnswerChoice("no", "Not now", AnswerChoiceStyle.Destructive)],
                Open: new OpenAnswer("Or say why", 300),
                AnswerOn: AnswerOn.Owner),
            "backlog://sessions/sess-91",
            IsPrivate: true),
        at ?? Now).Value).Value;

    private static Notification Alert() => Assert.IsType<Ok<Notification>>(Notification.Publish(
        Guid.NewGuid(),
        Owner,
        new NotificationDraft(new NotificationSource("devbook", "remark-1"), null, NotificationKind.Alert, NotificationSeverity.Info, "Remark left", "", ""),
        Now).Value).Value;

    private static NotificationReply Reply(Notification question, string choice) =>
        new(Guid.NewGuid(), question.Id, Owner, Owner, [choice], null, Now);

    /// <summary>A row's <c>updated_at</c> is the moment of the save, read from the injected
    /// clock (app-defaults ADR 0006).</summary>
    [Fact]
    public async Task A_save_stamps_the_row_from_the_injected_clock()
    {
        var saved = Now.AddMinutes(7);
        var repository = new SqliteNotificationRepository(_dir, new FakeTimeProvider(saved));

        await repository.SaveAsync(Question(), Cancellation);

        await using var connection = new SqliteConnection($"Data Source={repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM notifications;";
        var stored = (string)(await command.ExecuteScalarAsync(Cancellation))!;
        Assert.Equal(saved, DateTimeOffset.Parse(stored, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_stored_notification_reads_back_unchanged()
    {
        var question = Question();

        await _repository.SaveAsync(question, Cancellation);
        var read = await _repository.GetAsync(question.Id, Cancellation);

        Assert.NotNull(read);
        Assert.Equal(question.OwnerInstanceId, read.OwnerInstanceId);
        Assert.Equal(question.Source, read.Source);
        Assert.Equal(question.Subject, read.Subject);
        Assert.Equal(question.Kind, read.Kind);
        Assert.Equal(question.Severity, read.Severity);
        Assert.Equal(question.Title, read.Title);
        Assert.Equal(question.Summary, read.Summary);
        Assert.Equal(question.BodyMarkdown, read.BodyMarkdown);
        Assert.Equal(question.AnswerSpec!.Choices, read.AnswerSpec!.Choices);
        Assert.Equal(question.AnswerSpec.Open, read.AnswerSpec.Open);
        Assert.Equal(AnswerOn.Owner, read.AnswerSpec.AnswerOn);
        Assert.Equal(question.DeepLink, read.DeepLink);
        Assert.True(read.IsPrivate);
        Assert.Equal(question.CreatedAt, read.CreatedAt);
        Assert.Equal(NotificationState.Open, read.State);
        Assert.Null(read.Origin);
    }

    [Fact]
    public async Task A_stored_origin_reads_back_unchanged()
    {
        var origin = new NotificationOrigin("Claude Code", "JSdotNet/Backlog · Notification origin", "Ada", "Agent session", "https://example.test/s/1");
        var alert = Assert.IsType<Ok<Notification>>(Notification.Publish(
            Guid.NewGuid(),
            Owner,
            new NotificationDraft(new NotificationSource("sessions", "run-1"), null, NotificationKind.Alert, NotificationSeverity.Info, "Run done", "", "", Origin: origin),
            Now).Value).Value;

        await _repository.SaveAsync(alert, Cancellation);

        Assert.Equal(origin, (await _repository.GetAsync(alert.Id, Cancellation))!.Origin);
    }

    [Fact]
    public async Task An_alerts_stored_actions_read_back_in_order()
    {
        NotificationAction[] actions =
        [
            new("Open run", "backlog://window/sessions?session=run-1"),
            new("Open Schedules", "backlog://window/sessions?page=schedules")
        ];
        var alert = Assert.IsType<Ok<Notification>>(Notification.Publish(
            Guid.NewGuid(),
            Owner,
            new NotificationDraft(new NotificationSource("sessions", "held:schedule:sweep:run-1"), null, NotificationKind.Alert, NotificationSeverity.Warning, "Issue sweep is held", "", "", Actions: actions),
            Now).Value).Value;

        await _repository.SaveAsync(alert, Cancellation);

        Assert.Equal(actions, (await _repository.GetAsync(alert.Id, Cancellation))!.Actions);
        Assert.Empty((await _repository.GetAsync((await SavedQuestionIdAsync()), Cancellation))!.Actions);
    }

    /// <summary>The screenshots a question opens with live in its document, so the exchange
    /// finds them after a restart (local ADR 0039 §7).</summary>
    [Fact]
    public async Task A_questions_stored_screenshots_read_back_in_order()
    {
        NotificationImage[] images =
        [
            new("board.png", "image/png", 120_000, Path.Combine(_dir, "board.png")),
            new("detail.webp", "image/webp", 40_000, Path.Combine(_dir, "detail.webp"))
        ];
        var question = Question();
        var withImages = Notification.Restore(
            question.Id, question.OwnerInstanceId, question.Source, question.Subject, question.Kind, question.Severity,
            question.Title, question.Summary, question.BodyMarkdown, question.AnswerSpec, question.DeepLink, question.IsPrivate,
            question.CreatedAt, question.State, question.SettledAt, question.CloseReason, question.Answer, question.AnswerDeliveredAt,
            question.Origin, question.Actions, images);

        await _repository.SaveAsync(withImages, Cancellation);

        Assert.Equal(images, (await _repository.GetAsync(question.Id, Cancellation))!.Images);
        Assert.Empty((await _repository.GetAsync((await SavedQuestionIdAsync()), Cancellation))!.Images);
    }

    private async Task<Guid> SavedQuestionIdAsync()
    {
        var question = Question();
        await _repository.SaveAsync(question, Cancellation);
        return question.Id;
    }

    [Fact]
    public async Task The_centre_read_holds_every_open_row_and_the_rows_written_since_newest_first()
    {
        var older = Question(Now.AddMinutes(-5));
        var newer = Question(Now);
        var acknowledged = Alert();
        acknowledged.Acknowledge(Owner, Now);

        await _repository.SaveAsync(older, Cancellation);
        await _repository.SaveAsync(newer, Cancellation);
        await _repository.SaveAsync(acknowledged, Cancellation);

        // Written moments ago, so a window from an hour back holds it and one from the
        // future does not; the open rows are listed whatever the window.
        var recent = await _repository.ListOpenOrSettledSinceAsync(DateTimeOffset.UtcNow.AddHours(-1), Cancellation);
        var future = await _repository.ListOpenOrSettledSinceAsync(DateTimeOffset.UtcNow.AddHours(1), Cancellation);

        Assert.Contains(acknowledged.Id, recent.Select(n => n.Id));
        Assert.Equal([newer.Id, older.Id], future.Select(n => n.Id));
    }

    [Fact]
    public async Task The_settled_ids_read_names_only_the_rows_no_longer_open_and_written_since()
    {
        var open = Question(Now);
        var acknowledged = Alert();
        acknowledged.Acknowledge(Owner, Now);

        await _repository.SaveAsync(open, Cancellation);
        await _repository.SaveAsync(acknowledged, Cancellation);

        // Written moments ago, so a window from an hour back holds it and one from the future does not.
        Assert.Equal([acknowledged.Id], await _repository.ListSettledIdsSinceAsync(DateTimeOffset.UtcNow.AddHours(-1), Cancellation));
        Assert.Empty(await _repository.ListSettledIdsSinceAsync(DateTimeOffset.UtcNow.AddHours(1), Cancellation));
    }

    /// <summary>The device an alert was acknowledged on is kept with the row, so the push that
    /// follows tells each viewer whether it was this one (local ADR 0039 §2).</summary>
    [Fact]
    public async Task The_device_an_alert_was_acknowledged_on_is_stored_with_it()
    {
        var phone = Guid.Parse("9b1c0000-0000-0000-0000-000000000002");
        var alert = Alert();
        Assert.IsType<Ok>(alert.Acknowledge(new NotificationReply(Guid.NewGuid(), alert.Id, Owner, phone, [], null, Now), Owner, Now).Value);

        await _repository.SaveAsync(alert, Cancellation);
        var read = await _repository.GetAsync(alert.Id, Cancellation);

        Assert.Equal(NotificationState.Acknowledged, read!.State);
        Assert.Equal(phone, read.AcknowledgedFromDeviceId);
    }

    [Fact]
    public async Task An_unknown_id_reads_as_null()
    {
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task An_accepted_answer_is_stored_and_waits_for_its_handler_until_marked_delivered()
    {
        var question = Question();
        Assert.IsType<Ok<NotificationAnswer>>(question.Accept(Reply(question, "yes"), Owner, Now).Value);
        await _repository.SaveAsync(question, Cancellation);

        var waiting = Assert.Single(await _repository.ListAwaitingDeliveryAsync(Cancellation));
        Assert.Equal(question.Id, waiting.Id);
        Assert.Equal(NotificationState.Answered, waiting.State);
        Assert.Equal(["yes"], waiting.Answer!.ChoiceIds);
        Assert.Equal(question.Answer!.ReplyId, waiting.Answer.ReplyId);

        Assert.IsType<Ok>(waiting.MarkAnswerDelivered(Now).Value);
        await _repository.SaveAsync(waiting, Cancellation);

        Assert.Empty(await _repository.ListAwaitingDeliveryAsync(Cancellation));
        Assert.Equal(Now, (await _repository.GetAsync(question.Id, Cancellation))!.AnswerDeliveredAt);
    }

    [Fact]
    public async Task Listing_open_notifications_leaves_settled_ones_out_oldest_first()
    {
        var later = Question(Now.AddMinutes(5));
        var earlier = Question(Now);
        var closed = Alert();
        closed.Close(Owner, "done", Now);

        await _repository.SaveAsync(later, Cancellation);
        await _repository.SaveAsync(closed, Cancellation);
        await _repository.SaveAsync(earlier, Cancellation);

        var open = await _repository.ListOpenAsync(Cancellation);

        Assert.Equal([earlier.Id, later.Id], open.Select(notification => notification.Id));
    }

    [Fact]
    public async Task A_choice_that_takes_text_reads_back_with_its_placeholder()
    {
        var question = Assert.IsType<Ok<Notification>>(Notification.Publish(
            Guid.NewGuid(),
            Owner,
            new NotificationDraft(
                new NotificationSource("sessions", "run-58"),
                Session,
                NotificationKind.Question,
                NotificationSeverity.Warning,
                "Approve the validation of run-58?",
                "Personal Validation",
                "Check the toast.",
                new AnswerSpec(
                [
                    new AnswerChoice("approve", "Approve", AnswerChoiceStyle.Primary),
                    new AnswerChoice("revise", "Revise", TakesText: true, Placeholder: "What should change?")
                ])),
            Now).Value).Value;

        await _repository.SaveAsync(question, Cancellation);
        var read = await _repository.GetAsync(question.Id, Cancellation);

        Assert.Equal(
            [("approve", false, (string?)null), ("revise", true, "What should change?")],
            read!.AnswerSpec!.Choices.Select(choice => (choice.Id, choice.TakesText, choice.Placeholder)));
    }

    /// <summary>Local ADR 0085 §4: a task subject a build before the Work merge stored under
    /// the context <c>tasks</c> reads under <c>work</c>, so closing the task's notifications
    /// and the startup probe still find it. Any other subject reads as stored.</summary>
    [Fact]
    public async Task A_task_subject_stored_under_tasks_reads_under_work()
    {
        const string Id = "33333333-3333-3333-3333-333333333333";
        const string Document = """{"version":1,"id":"33333333-3333-3333-3333-333333333333","ownerInstanceId":"22222222-2222-2222-2222-222222222222","source":{"context":"sessions","key":"run-2"},"subject":{"context":"tasks","type":"task","id":"44444444-4444-4444-4444-444444444444"},"kind":"Alert","severity":"Info","title":"Waiting on you","summary":"","bodyMd":"","isPrivate":false,"createdAt":"2026-10-22T09:41:00+00:00","state":"Open"}""";

        await using (var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}"))
        {
            await _repository.SaveAsync(Question(), Cancellation);
            await connection.OpenAsync(Cancellation);
            await using var command = connection.CreateCommand();
            command.CommandText = $"INSERT INTO notifications (id, state, awaits_delivery, created_at, updated_at, document) VALUES ('{Id}', 'Open', 0, '2026-01-01', '2026-01-01', $document);";
            command.Parameters.AddWithValue("$document", Document);
            await command.ExecuteNonQueryAsync(Cancellation);
        }

        var read = await _repository.GetAsync(Guid.Parse(Id), Cancellation);

        Assert.Equal(new NotificationSubject("work", "task", "44444444-4444-4444-4444-444444444444"), read!.Subject);
        Assert.Contains(await _repository.ListOpenAsync(Cancellation), notification => notification.Subject == Session);
    }

    [Fact]
    public async Task A_document_written_before_choices_took_text_reads_as_taking_none()
    {
        const string Id = "11111111-1111-1111-1111-111111111111";
        const string Document = """{"version":1,"id":"11111111-1111-1111-1111-111111111111","ownerInstanceId":"22222222-2222-2222-2222-222222222222","source":{"context":"sessions","key":"run-1"},"kind":"Question","severity":"Info","title":"Approve?","summary":"","bodyMd":"","answer":{"choices":[{"id":"approve","label":"Approve","style":"Primary"},{"id":"reject","label":"Reject","style":"Destructive"}],"allowMultiple":false,"open":{"maxLength":2000},"answerOn":"AnyInstance"},"isPrivate":false,"createdAt":"2026-10-22T09:41:00+00:00","state":"Open"}""";

        await using (var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}"))
        {
            // Saving first creates the schema the raw row goes into.
            await _repository.SaveAsync(Question(), Cancellation);
            await connection.OpenAsync(Cancellation);
            await using var command = connection.CreateCommand();
            command.CommandText = $"INSERT INTO notifications (id, state, awaits_delivery, created_at, updated_at, document) VALUES ('{Id}', 'Open', 0, '2026-01-01', '2026-01-01', $document);";
            command.Parameters.AddWithValue("$document", Document);
            await command.ExecuteNonQueryAsync(Cancellation);
        }

        var read = await _repository.GetAsync(Guid.Parse(Id), Cancellation);

        Assert.All(read!.AnswerSpec!.Choices, choice => Assert.False(choice.TakesText));
        Assert.All(read.AnswerSpec.Choices, choice => Assert.Null(choice.Placeholder));
        Assert.All(read.AnswerSpec.Choices, choice => Assert.False(choice.Quiet));
    }

    [Fact]
    public async Task A_quiet_choice_reads_back_quiet()
    {
        var question = Assert.IsType<Ok<Notification>>(Notification.Publish(
            Guid.NewGuid(),
            Owner,
            new NotificationDraft(
                new NotificationSource("sessions", "run-58"),
                Session,
                NotificationKind.Question,
                NotificationSeverity.Info,
                "Approve the validation of run-58?",
                "Personal Validation",
                "Check the toast.",
                new AnswerSpec(
                [
                    new AnswerChoice("approve", "Approve", AnswerChoiceStyle.Primary),
                    new AnswerChoice("dismiss", "Dismiss", Quiet: true)
                ])),
            Now).Value).Value;

        await _repository.SaveAsync(question, Cancellation);
        var read = await _repository.GetAsync(question.Id, Cancellation);

        Assert.Equal(
            [("approve", false), ("dismiss", true)],
            read!.AnswerSpec!.Choices.Select(choice => (choice.Id, choice.Quiet)));
    }

    [Fact]
    public async Task A_row_that_will_not_parse_is_skipped()
    {
        var question = Question();
        await _repository.SaveAsync(question, Cancellation);

        await using (var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}"))
        {
            await connection.OpenAsync(Cancellation);
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO notifications (id, state, awaits_delivery, created_at, updated_at, document) VALUES ('bad', 'Open', 1, '2026-01-01', '2026-01-01', '{not json');";
            await command.ExecuteNonQueryAsync(Cancellation);
        }

        Assert.Equal([question.Id], (await _repository.ListOpenAsync(Cancellation)).Select(notification => notification.Id));
        Assert.Empty(await _repository.ListAwaitingDeliveryAsync(Cancellation));
    }

    [Theory]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","ownerInstanceId":"22222222-2222-2222-2222-222222222222","kind":"Alert","severity":"Info","title":"No source","summary":"","bodyMd":"","isPrivate":false,"createdAt":"2026-10-22T09:41:00+00:00","state":"Open"}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","ownerInstanceId":"22222222-2222-2222-2222-222222222222","source":{"context":"sessions","key":"run-1"},"kind":"Question","severity":"Info","title":"No spec","summary":"","bodyMd":"","isPrivate":false,"createdAt":"2026-10-22T09:41:00+00:00","state":"Open"}""")]
    [InlineData("""{"version":9,"id":"11111111-1111-1111-1111-111111111111","ownerInstanceId":"22222222-2222-2222-2222-222222222222","source":{"context":"sessions","key":"run-1"},"kind":"Alert","severity":"Info","title":"Later shape","summary":"","bodyMd":"","isPrivate":false,"createdAt":"2026-10-22T09:41:00+00:00","state":"Open"}""")]
    public async Task A_row_that_parses_but_does_not_read_as_a_notification_is_skipped(string document)
    {
        var question = Question();
        await _repository.SaveAsync(question, Cancellation);

        await using (var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}"))
        {
            await connection.OpenAsync(Cancellation);
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO notifications (id, state, awaits_delivery, created_at, updated_at, document) VALUES ('11111111-1111-1111-1111-111111111111', 'Open', 1, '2026-01-01', '2026-01-01', $document);";
            command.Parameters.AddWithValue("$document", document);
            await command.ExecuteNonQueryAsync(Cancellation);
        }

        Assert.Equal([question.Id], (await _repository.ListOpenAsync(Cancellation)).Select(notification => notification.Id));
        Assert.Empty(await _repository.ListAwaitingDeliveryAsync(Cancellation));
        Assert.Null(await _repository.GetAsync(Guid.Parse("11111111-1111-1111-1111-111111111111"), Cancellation));
    }

    [Fact]
    public async Task The_rooted_store_follows_the_storage_folder()
    {
        using var moved = new TemporaryDirectory("notification-tests");
        var root = _dir;
        var rooted = new RootedSqliteNotificationRepository(() => root);
        var question = Question();
        await rooted.SaveAsync(question, Cancellation);

        root = moved.Path;
        try
        {
            Assert.Null(await rooted.GetAsync(question.Id, Cancellation));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }
    }

    /// <summary>The read port projects the stored columns, and answers what the aggregate the same row
    /// rebuilds would read: open, answered and awaiting delivery, delivered, acknowledged and closed alike.</summary>
    [Fact]
    public async Task The_read_port_answers_what_the_aggregate_it_stores_would_read()
    {
        var open = Question();
        var answered = Question();
        Assert.IsType<Ok<NotificationAnswer>>(answered.Accept(Reply(answered, "yes"), Owner, Now).Value);
        var delivered = Question();
        Assert.IsType<Ok<NotificationAnswer>>(delivered.Accept(Reply(delivered, "no"), Owner, Now).Value);
        Assert.IsType<Ok>(delivered.MarkAnswerDelivered(Now).Value);
        var acknowledged = Alert();
        Assert.IsType<Ok>(acknowledged.Acknowledge(Owner, Now).Value);
        var closed = Alert();
        Assert.IsType<Ok>(closed.Close(Owner, "Done", Now).Value);
        Notification[] all = [open, answered, delivered, acknowledged, closed];
        foreach (var notification in all) await _repository.SaveAsync(notification, Cancellation);

        foreach (var notification in all)
        {
            var stored = Assert.IsType<Notification>(await _repository.GetAsync(notification.Id, Cancellation));
            Assert.Equal(Json(Services.NotificationProjections.Status(stored)), Json(await _repository.GetStatusAsync(notification.Id, Cancellation)));
            Assert.Equal(Json(Services.NotificationProjections.Snapshot(stored)), Json(await _repository.GetSnapshotAsync(notification.Id, Cancellation)));
        }

        var aggregates = (await Task.WhenAll(all.Select(n => _repository.GetAsync(n.Id, Cancellation)))).Select(n => n!).ToList();
        Assert.Equal(
            Json(aggregates.Where(n => n.State == NotificationState.Open).Select(Services.NotificationProjections.Snapshot).OrderBy(n => n.Id)),
            Json((await _repository.ListOpenSnapshotsAsync(Cancellation)).OrderBy(n => n.Id)));
        Assert.Equal(
            Json(aggregates.Select(Services.NotificationProjections.View).OrderBy(n => n.Id)),
            Json((await _repository.ListViewsAsync(Now.AddDays(-7), Cancellation)).OrderBy(n => n.Id)));
        Assert.Null(await _repository.GetStatusAsync(Guid.NewGuid(), Cancellation));
        Assert.Null(await _repository.GetSnapshotAsync(Guid.NewGuid(), Cancellation));
    }

    private static string Json<T>(T value) => System.Text.Json.JsonSerializer.Serialize(value);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
