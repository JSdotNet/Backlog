using System.Text.Json;

using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// A reply the person made on the phone to a question a desktop owns, or an alert's
/// acknowledgement, as an outbox entry: the <see cref="NotificationReplyPost"/> posted to
/// <c>POST /api/sync/notifications/replies</c>. The entry's id is the reply's, so a screen can
/// ask whether a reply still waits by its id. Delivered is not accepted: the owner decides.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#reply</remarks>
public sealed class ReplyOutboxKind(CloudSyncClient sync) : IOutboxKind
{
    /// <summary>A stored value — the <c>kind</c> column of every queued reply.</summary>
    public const string Token = "notification-reply";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Kind => Token;

    public static string Write(NotificationReplyPost reply)
    {
        ArgumentNullException.ThrowIfNull(reply);

        return JsonSerializer.Serialize(reply, Json);
    }

    public static NotificationReplyPost Read(OutboxEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return JsonSerializer.Deserialize<NotificationReplyPost>(entry.PayloadJson, Json)
            ?? throw new InvalidOperationException($"Outbox entry {entry.Id} holds no reply.");
    }

    public Task<OutboxDelivery> SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var reply = Read(entry);
        return OutboxDelivery.AttemptAsync(() => sync.PostNotificationReplyAsync(reply, cancellationToken), cancellationToken);
    }
}
