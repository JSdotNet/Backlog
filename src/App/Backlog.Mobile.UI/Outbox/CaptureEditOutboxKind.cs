using System.Net;
using System.Text.Json;

using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Mobile.UI.Outbox;

/// <summary>What a <see cref="CaptureEditOutboxKind"/> entry carries: the
/// capture it rewords, and the new title and body, a null body meaning none.</summary>
public sealed record CaptureEdit(Guid CaptureId, string Title, string? BodyMd);

/// <summary>
/// The phone rewording a capture that has already left it, sent as
/// <c>PUT /api/sync/inbox/{id}</c>. A capture still waiting in the outbox is
/// rewritten there instead (<c>CaptureEdits</c>), so an entry of this kind
/// only exists for one the service already holds — or is being sent right now.
/// The capture's id travels in the payload, so two edits are two entries in order.
/// </summary>
/// <remarks>Runtime: .devbook/architecture/06-runtime-view.md#mobile-capture-and-sync
/// (<see cref="Token"/> is a stored value and never changes).</remarks>
public sealed class CaptureEditOutboxKind(CloudSyncClient sync, CaptureDealtWithNotices notices) : IOutboxKind
{
    public const string Token = "capture-edit";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Kind => Token;

    public static string Write(CaptureEdit edit) => JsonSerializer.Serialize(edit, Json);

    public static CaptureEdit Read(OutboxEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return JsonSerializer.Deserialize<CaptureEdit>(entry.PayloadJson, Json)
            ?? throw new InvalidOperationException($"Outbox entry {entry.Id} holds no capture edit.");
    }

    public Task<OutboxDelivery> SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var edit = Read(entry);

        return AttemptAsync(
            edit.CaptureId,
            notices,
            () => sync.PutCaptureAsync(edit.CaptureId, new CaptureEditRequest(edit.Title, edit.BodyMd), cancellationToken),
            NoEditRoute,
            cancellationToken);
    }

    /// <summary>
    /// A bare 404 or 405 on the edit route: a service older than this phone, which
    /// has no such route. Set aside rather than held — a held entry keeps every
    /// later capture on the phone until the service is updated, and the deployed
    /// service can lag the app — and never counted as delivered. The person
    /// retries it from the row once the service is updated.
    /// </summary>
    internal static OutboxDelivery NoEditRoute { get; } = OutboxDelivery.Refused("The cloud service cannot change a capture yet.");

    /// <summary>
    /// One attempt at a change to a capture, counted the way both capture kinds count it:
    /// a 2xx is delivered; 404 <c>inbox.item_not_found</c> is delivered and recorded in
    /// <paramref name="notices"/>; a bare 404 or 405 is <paramref name="bareRefusal"/>, never
    /// delivered; anything else as <see cref="OutboxDelivery.FromAnswer"/> counts it.
    /// </summary>
    /// <remarks>Runtime: .devbook/architecture/06-runtime-view.md#mobile-capture-and-sync</remarks>
    internal static async Task<OutboxDelivery> AttemptAsync(
        Guid captureId,
        CaptureDealtWithNotices notices,
        Func<Task<(HttpStatusCode Status, string? Detail, string? Code)>> send,
        OutboxDelivery bareRefusal,
        CancellationToken cancellationToken)
    {
        (HttpStatusCode Status, string? Detail, string? Code) answer;

        try
        {
            answer = await send();
        }
        catch (HttpRequestException ex)
        {
            return OutboxDelivery.Transient(ex.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return OutboxDelivery.Transient("Cloud sync did not answer in time.");
        }

        switch (answer)
        {
            case { Status: HttpStatusCode.NotFound, Code: SyncErrorCodes.InboxItemNotFound }:
                notices.Record(captureId);
                return OutboxDelivery.Delivered;

            case { Status: HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, Code: null }:
                return bareRefusal;

            default:
                return OutboxDelivery.FromAnswer(answer.Status, answer.Detail);
        }
    }
}
