using Backlog.Mobile.UI.Notifications;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary><c>notification_view</c> survives the app closing: the notifications, the cursor
/// and the replies this phone made come back from the file as they went in, beside the outbox
/// in the same file — so a reply made here is still known as this phone's after a restart.</summary>
public sealed class SqliteNotificationViewStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 21, 9, 41, 0, TimeSpan.Zero);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"notification-view-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    [Fact]
    public async Task Notifications_the_cursor_and_the_replies_made_here_survive_a_new_store_over_the_same_file()
    {
        var ct = TestContext.Current.CancellationToken;
        var question = TestNotifications.Question("Run the migration against staging?", T0, body: "```mermaid\nflowchart LR\n A --> B\n```");
        var change = NotificationPayloads.ToChange(question, [], T0, "WORKSTATION-01");
        var reply = new NotificationReplyPost(Guid.CreateVersion7(), question.Id, question.OwnerInstanceId, ["yes"], null, T0.AddMinutes(1));

        var store = new SqliteNotificationViewStore(_path);
        await store.SaveAsync([new NotificationChangeRecord(change, Guid.NewGuid(), 7)], "pos:1", ct);
        await store.AddSentReplyAsync(reply, ct);
        await store.AddSentReplyAsync(reply, ct);

        _ = new Outbox.SqliteDeviceStore(_path);
        var reopened = new SqliteNotificationViewStore(_path);

        Assert.Equal("pos:1", reopened.ReadCursor());
        var row = Assert.Single(reopened.ReadRows());
        Assert.Equal(7, row.ServerTimestamp);
        var payload = NotificationPayloads.Read(row.Change);
        Assert.NotNull(payload);
        Assert.Equal("WORKSTATION-01", payload.OwnerName);
        Assert.Equal(question.BodyMarkdown, payload.Notification.BodyMarkdown);
        Assert.Equal(["yes", "no"], payload.Notification.AnswerSpec!.Choices.Select(choice => choice.Id));

        var sent = Assert.Single(reopened.ReadSentReplies());
        Assert.Equal(reply.Id, sent.Id);
        Assert.Equal(["yes"], sent.ChoiceIds);

        await reopened.ResetCursorAsync(ct);
        Assert.Null(reopened.ReadCursor());
        Assert.Single(reopened.ReadRows());
    }

    [Fact]
    public async Task A_reply_that_never_left_is_forgotten_and_the_others_stay()
    {
        var ct = TestContext.Current.CancellationToken;
        var question = TestNotifications.Question("Run the migration against staging?", T0);
        var kept = new NotificationReplyPost(Guid.CreateVersion7(), question.Id, question.OwnerInstanceId, ["yes"], null, T0);
        var neverLeft = kept with { Id = Guid.CreateVersion7() };
        var store = new SqliteNotificationViewStore(_path);
        await store.AddSentReplyAsync(kept, ct);
        await store.AddSentReplyAsync(neverLeft, ct);

        await store.RemoveSentReplyAsync(neverLeft.Id, ct);

        Assert.Equal(kept.Id, Assert.Single(new SqliteNotificationViewStore(_path).ReadSentReplies()).Id);
    }

    [Fact]
    public async Task A_stale_card_dismissed_here_survives_a_new_store_at_the_latest_stamp()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();

        var store = new SqliteNotificationViewStore(_path);
        await store.AddDismissedAsync(id, T0, ct);
        await store.AddDismissedAsync(id, T0.AddDays(1), ct);

        var dismissed = Assert.Single(new SqliteNotificationViewStore(_path).ReadDismissed());
        Assert.Equal(id, dismissed.Key);
        Assert.Equal(T0.AddDays(1), dismissed.Value);
    }

    [Fact]
    public async Task Questions_hidden_here_survive_a_new_store_until_they_are_shown_again()
    {
        var ct = TestContext.Current.CancellationToken;
        var (first, second, third) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        var store = new SqliteNotificationViewStore(_path);
        await store.AddHiddenAsync([first, second], T0, ct);
        await store.AddHiddenAsync([second, third], T0.AddDays(1), ct);

        var reopened = new SqliteNotificationViewStore(_path);
        Assert.Equal(new HashSet<Guid> { first, second, third }, reopened.ReadHidden());
        Assert.Empty(reopened.ReadDismissed());

        await reopened.RemoveHiddenAsync([first, second], ct);

        Assert.Equal([third], new SqliteNotificationViewStore(_path).ReadHidden());
    }

    [Fact]
    public async Task A_file_from_before_questions_could_be_hidden_takes_a_hide_and_keeps_what_it_held()
    {
        var ct = TestContext.Current.CancellationToken;
        var (dismissed, hidden) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await new SqliteNotificationViewStore(_path).AddDismissedAsync(dismissed, T0, ct);
        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            await connection.OpenAsync(ct);
            await using var drop = connection.CreateCommand();
            drop.CommandText = "DROP TABLE IF EXISTS notification_hidden";
            await drop.ExecuteNonQueryAsync(ct);
        }

        var store = new SqliteNotificationViewStore(_path);
        await store.AddHiddenAsync([hidden], T0, ct);

        Assert.Equal([hidden], store.ReadHidden());
        Assert.Equal([dismissed], store.ReadDismissed().Keys);
    }

    [Fact]
    public async Task A_choice_that_takes_text_survives_a_new_store_over_the_same_file()
    {
        var ct = TestContext.Current.CancellationToken;
        var question = TestNotifications.Question("Approve the validation of run-58?", T0, TestNotifications.Validation());
        var change = NotificationPayloads.ToChange(question, [], T0);

        await new SqliteNotificationViewStore(_path).SaveAsync([new NotificationChangeRecord(change, Guid.NewGuid(), 3)], "pos:1", ct);
        var row = Assert.Single(new SqliteNotificationViewStore(_path).ReadRows());

        Assert.Equal(
            [("approve", false, (string?)null), ("revise", true, "What should change?"), ("reject", false, null)],
            NotificationPayloads.Read(row.Change)!.Notification.AnswerSpec!.Choices.Select(choice => (choice.Id, choice.TakesText, choice.Placeholder)));
    }

    [Fact]
    public async Task A_notifications_origin_survives_the_store()
    {
        var ct = TestContext.Current.CancellationToken;
        var origin = new Modules.Notifications.Contracts.NotificationOrigin(
            "spec-manager", "Billing · #7 Rounding in invoices", "Ada Lovelace", "Agent session", "https://spec-manager.example/q/7");
        var question = TestNotifications.Question("Which rounding rule?", T0) with { Origin = origin };

        var store = new SqliteNotificationViewStore(_path);
        await store.SaveAsync([new NotificationChangeRecord(NotificationPayloads.ToChange(question, [], T0), Guid.NewGuid(), 1)], "pos:1", ct);

        var row = Assert.Single(new SqliteNotificationViewStore(_path).ReadRows());

        Assert.Equal(origin, NotificationPayloads.Read(row.Change)!.Notification.Origin);
        Assert.Equal("spec-manager · Billing · #7 Rounding in invoices", row.Change.Preview!.Origin);
    }
}
