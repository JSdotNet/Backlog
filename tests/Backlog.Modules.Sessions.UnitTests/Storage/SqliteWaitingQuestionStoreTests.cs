using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Sessions.UnitTests.Storage;

/// <summary>
/// The waiting questions in <c>backlog.db</c> (local ADR 0094 §9): a question comes back as it
/// went in, a second register for the same session and tool use returns the first, and a
/// transition is written only when it succeeds.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteWaitingQuestionStoreTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly RelayQuestion Pick = new(
        "Which database?",
        "Database",
        [new RelayOption("SQLite", "A local file"), new RelayOption("Postgres")]);

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-waiting-questions");
    private string _root => _temp.Path;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqliteWaitingQuestionStore Store() => new(_root);

    private static WaitingQuestion Dialog(string toolUse = "toolu_1", bool away = false) =>
        WaitingQuestions.Ask("session-1", toolUse, [Pick, new RelayQuestion("Tags?", null, [new RelayOption("a"), new RelayOption("b")], true)], away, TimeSpan.FromMinutes(15), Noon);

    [Fact]
    public async Task A_registered_question_comes_back_whole()
    {
        var store = Store();
        var question = Dialog();

        Assert.Same(question, await store.RegisterAsync(question, Ct));

        Assert.Equal(question, await store.GetAsync(question.Id, Ct));
        Assert.Equal([question], await store.ListAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task Every_field_survives_a_round_trip()
    {
        var store = Store();
        var question = Dialog(away: true);
        await store.RegisterAsync(question, Ct);

        var notified = WaitingQuestions.Notify(question, [Guid.NewGuid(), Guid.NewGuid()]).Question!;
        var answered = WaitingQuestions.Answer(notified, notified.NotificationIds[0], RelayAnswer.Open("MySQL"), Noon.AddMinutes(5)).Question!;
        answered = WaitingQuestions.Answer(answered, answered.NotificationIds[1], new RelayAnswer(["a", "b"]), Noon.AddMinutes(5)).Question!;

        await store.ChangeAsync(question.Id, _ => WaitingQuestionOutcome.Done(answered), Ct);

        var read = (await store.GetAsync(question.Id, Ct))!;
        Assert.Equal(answered, read);
        Assert.Equal(AnswerDeliveryState.Pending, read.Delivery);
    }

    [Fact]
    public async Task The_device_each_answer_came_from_survives_a_round_trip()
    {
        var store = Store();
        var question = Dialog(away: true);
        await store.RegisterAsync(question, Ct);
        var phone = Guid.NewGuid();

        var notified = WaitingQuestions.Notify(question, [Guid.NewGuid(), Guid.NewGuid()]).Question!;
        var answered = WaitingQuestions.Answer(notified, notified.NotificationIds[0], RelayAnswer.Open("MySQL") with { FromDeviceId = phone }, Noon.AddMinutes(5)).Question!;
        await store.ChangeAsync(question.Id, _ => WaitingQuestionOutcome.Done(answered), Ct);

        var read = (await store.GetAsync(question.Id, Ct))!;
        Assert.Equal(phone, read.Answers[0]!.FromDeviceId);
        Assert.Null(read.Answers[1]);
    }

    [Fact]
    public async Task Registering_the_same_session_and_tool_use_twice_returns_the_first()
    {
        var store = Store();
        var first = await store.RegisterAsync(Dialog(), Ct);

        Assert.Equal(first, await store.RegisterAsync(Dialog(), Ct));
        Assert.NotEqual(first.Id, (await store.RegisterAsync(Dialog("toolu_2"), Ct)).Id);
        Assert.Equal(2, (await store.ListAsync(cancellationToken: Ct)).Count);
    }

    [Fact]
    public async Task Prose_questions_are_each_their_own()
    {
        var store = Store();

        await store.RegisterAsync(WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("A?")], false, TimeSpan.FromMinutes(1), Noon), Ct);
        await store.RegisterAsync(WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("A?")], false, TimeSpan.FromMinutes(1), Noon), Ct);

        Assert.Equal(2, (await store.ListAsync(cancellationToken: Ct)).Count);
    }

    [Fact]
    public async Task Open_only_lists_InSession_and_Notified()
    {
        var store = Store();
        var open = await store.RegisterAsync(Dialog("toolu_1"), Ct);
        var closed = await store.RegisterAsync(Dialog("toolu_2"), Ct);

        await store.ChangeAsync(closed.Id, question => WaitingQuestions.Close(question, WaitingQuestionCloseReason.TimedOut, null, Noon), Ct);

        Assert.Equal([open.Id], (await store.ListAsync(openOnly: true, Ct)).Select(question => question.Id));
    }

    [Fact]
    public async Task A_refused_transition_writes_nothing()
    {
        var store = Store();
        var question = await store.RegisterAsync(Dialog(), Ct);

        var outcome = await store.ChangeAsync(question.Id, held => WaitingQuestions.Notify(held, [Guid.NewGuid()]), Ct);

        Assert.False(outcome.Succeeded);
        Assert.Equal(question, await store.GetAsync(question.Id, Ct));
        Assert.Null((await store.ChangeAsync(Guid.NewGuid(), held => WaitingQuestionOutcome.Done(held), Ct)).Question);
    }

    [Fact]
    public async Task A_delivery_claim_survives_a_round_trip_and_only_undelivered_ones_are_listed_as_such()
    {
        var store = Store();
        var question = await store.RegisterAsync(Dialog(away: true), Ct);
        var notified = WaitingQuestions.Notify(question, [Guid.NewGuid(), Guid.NewGuid()]).Question!;
        var answered = WaitingQuestions.Answer(notified, notified.NotificationIds[0], RelayAnswer.Open("MySQL"), Noon.AddMinutes(5)).Question!;
        answered = WaitingQuestions.Answer(answered, answered.NotificationIds[1], new RelayAnswer(["a"]), Noon.AddMinutes(5)).Question!;
        await store.ChangeAsync(question.Id, _ => WaitingQuestionOutcome.Done(answered), Ct);
        await store.RegisterAsync(Dialog("toolu_2"), Ct);

        var claimed = await store.ChangeAsync(question.Id, held => WaitingQuestions.ClaimDelivery(held, "manager-1", Noon.AddMinutes(6)), Ct);

        var read = (await store.GetAsync(question.Id, Ct))!;
        Assert.Equal(claimed.Question, read);
        Assert.Equal("manager-1", read.DeliveryClaimedBy);
        Assert.Equal(Noon.AddMinutes(8), read.DeliveryLeaseEndsAt);
        Assert.Equal([question.Id], (await store.ListUndeliveredAsync(Ct)).Select(held => held.Id));

        await store.ChangeAsync(question.Id, held => WaitingQuestions.MarkDelivered(held, "manager-1", Noon.AddMinutes(7)), Ct);

        Assert.Empty(await store.ListUndeliveredAsync(Ct));
    }

    [Fact]
    public async Task A_withdrawn_delivery_is_no_longer_listed_as_undelivered()
    {
        var store = Store();
        var question = await store.RegisterAsync(Dialog(away: true), Ct);
        var notified = WaitingQuestions.Notify(question, [Guid.NewGuid(), Guid.NewGuid()]).Question!;
        var answered = WaitingQuestions.Answer(notified, notified.NotificationIds[0], RelayAnswer.Open("MySQL"), Noon.AddMinutes(5)).Question!;
        answered = WaitingQuestions.Answer(answered, answered.NotificationIds[1], new RelayAnswer(["a"]), Noon.AddMinutes(5)).Question!;
        await store.ChangeAsync(question.Id, _ => WaitingQuestionOutcome.Done(answered), Ct);

        var withdrawn = await store.ChangeAsync(
            question.Id,
            held => WaitingQuestions.Close(held, WaitingQuestionCloseReason.SessionEnded, null, Noon.AddMinutes(6)),
            Ct);

        Assert.True(withdrawn.Succeeded);
        Assert.Empty(await store.ListUndeliveredAsync(Ct));
        Assert.Equal(withdrawn.Question, await store.GetAsync(question.Id, Ct));
    }

    [Fact]
    public async Task When_a_held_question_was_due_survives_a_round_trip()
    {
        var question = await Store().RegisterAsync(HeldDialog("toolu_1"), Ct);

        var read = (await Store().GetAsync(question.Id, Ct))!;

        Assert.Equal(Noon, read.EscalateAtUnheld);
        Assert.Equal(question, read);
    }

    /// <summary>A held question written by the build before the column, stamped with that build's
    /// fingerprint, reads as holding nothing to release, and a new one then round-trips.</summary>
    [Fact]
    public async Task A_row_from_before_the_unheld_column_keeps_its_escalation_and_cannot_be_released()
    {
        Directory.CreateDirectory(_root);

        await using (var connection = new SqliteConnection($"Data Source={Path.Combine(_root, "backlog.db")}"))
        {
            await connection.OpenAsync(Ct);
            await using var create = connection.CreateCommand();
            create.CommandText = """
                CREATE TABLE waiting_questions (
                    id               TEXT PRIMARY KEY NOT NULL,
                    session_id       TEXT NOT NULL,
                    tool_use_id      TEXT NULL,
                    kind             TEXT NOT NULL,
                    route            TEXT NOT NULL,
                    state            TEXT NOT NULL,
                    questions        TEXT NOT NULL,
                    notification_ids TEXT NOT NULL,
                    answers          TEXT NOT NULL,
                    asked_at         TEXT NOT NULL,
                    escalate_at      TEXT NOT NULL,
                    hook_polled_at   TEXT NULL,
                    delivery         TEXT NULL,
                    close_reason     TEXT NULL,
                    ended_at         TEXT NULL,
                    delivery_claimed_by    TEXT NULL,
                    delivery_lease_ends_at TEXT NULL
                );
                INSERT INTO waiting_questions (id, session_id, kind, route, state, questions, notification_ids, answers, asked_at, escalate_at)
                VALUES ('6f1f3a3c-0d0f-4b52-9f43-2f8f4d0f7a11', 'session-1', 'Prose', 'Backlog', 'InSession',
                        '[{"question":"Ship it?","header":null,"options":[],"multiSelect":false}]', '[]', '[null]',
                        '2026-10-27T12:00:00.0000000+00:00', '2026-10-27T12:05:00.0000000+00:00');
                CREATE TABLE schema_stamps (owner TEXT PRIMARY KEY NOT NULL, fingerprint TEXT NOT NULL);
                INSERT INTO schema_stamps VALUES ('waiting_questions', 'the-previous-build');
                """;
            await create.ExecuteNonQueryAsync(Ct);
        }

        SqliteConnection.ClearAllPools();

        var before = Assert.Single(await Store().ListAsync(openOnly: true, Ct));
        Assert.Null(before.EscalateAtUnheld);
        Assert.Equal(Noon.AddMinutes(5), before.EscalateAt);
        Assert.False((await Store().ChangeAsync(before.Id, held => WaitingQuestions.ReleaseHold(held, Noon), Ct)).Succeeded);

        var question = await Store().RegisterAsync(HeldDialog("toolu_2"), Ct);
        Assert.Equal(question, await Store().GetAsync(question.Id, Ct));
    }

    private static WaitingQuestion HeldDialog(string toolUse) =>
        WaitingQuestions.Ask("session-1", toolUse, [Pick], isAway: true, TimeSpan.FromMinutes(15), Noon, projectManagerTick: TimeSpan.FromMinutes(5));

    [Fact]
    public async Task A_row_that_recorded_a_hook_poll_still_reads()
    {
        var store = Store();
        var question = await store.RegisterAsync(Dialog(away: true), Ct);

        await using (var connection = new SqliteConnection($"Data Source={store.DatabasePath}"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE waiting_questions SET hook_polled_at = $at WHERE id = $id;";
            command.Parameters.AddWithValue("$at", Noon.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$id", question.Id.ToString("D"));
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
        }

        Assert.Equal(question, await store.GetAsync(question.Id, Ct));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
