using System.Text.Json;

using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// The capture, as an outbox entry: a <see cref="CaptureRequest"/> carrying the
/// entry's own id, posted to <c>POST /api/sync/inbox</c>. Every attempt sends the id and
/// the time minted when the capture was queued.
/// </summary>
/// <remarks>Rule: .devbook/domain/capture/requirements.md#requirement-a-resent-capture-is-delivered-once</remarks>
public sealed class CaptureOutboxKind(CloudSyncClient sync) : IOutboxKind
{
    /// <summary>A stored value — the <c>kind</c> column of every queued capture.</summary>
    public const string Token = "capture";

    /// <summary>What the phone names itself as, which the desktop files a capture
    /// under as its channel.</summary>
    public const string Source = "mobile";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Kind => Token;

    /// <summary>A new capture: its id minted now, so every attempt sends the same one.</summary>
    public static CaptureRequest Create(string title, string? bodyMd = null, IReadOnlyList<string>? tags = null, string? person = null) =>
        new(title, Source, Guid.CreateVersion7(), bodyMd, tags, person);

    public static string Write(CaptureRequest request) => JsonSerializer.Serialize(request, Json);

    public static CaptureRequest Read(OutboxEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return JsonSerializer.Deserialize<CaptureRequest>(entry.PayloadJson, Json)
            ?? throw new InvalidOperationException($"Outbox entry {entry.Id} holds no capture.");
    }

    /// <summary>The capture as every attempt posts it: under the entry's id,
    /// and made when the entry was queued unless it says otherwise.</summary>
    internal static CaptureRequest Stamped(CaptureRequest capture, OutboxEntry entry) =>
        capture with { Id = entry.Id, CapturedAt = capture.CapturedAt ?? entry.CreatedAt };

    public Task<OutboxDelivery> SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        // The entry's id wins over whatever the payload says: it is the one the
        // outbox keys on, and the one every retry has to repeat. Its stamp is
        // when the capture was made, unless the payload already says.
        var request = Stamped(Read(entry), entry);

        return OutboxDelivery.AttemptAsync(() => sync.PostCaptureAsync(request, cancellationToken), cancellationToken);
    }
}
