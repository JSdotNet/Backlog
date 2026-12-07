using System.Text.Json;
using System.Text.Json.Serialization;

namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

/// <summary>
/// One notification as it travels inside <see cref="NotificationChange.Notification"/>: the
/// owner's notification, plus what the owner decided about the replies it rejected. The sync
/// service stores it whole and reads none of it; a viewer — the phone, another desktop — reads
/// it back with <see cref="NotificationPayloadJson.Read{TNotification}"/>.
/// <para>
/// The notification itself is written in the Notifications context's own published words
/// (its snapshot), which the owner and the phone both reference (local ADR 0078, decision Q1);
/// Sync publishes the envelope around it and never looks inside, so the type parameter is the
/// owner's snapshot on both ends and the JSON is the same as when this record named it.
/// </para>
/// <para>
/// The rejections ride on the notification because the notification is the one document the
/// owner writes and every viewer reads: a viewer whose reply lost the race, or did not fit,
/// finds its reply id here with the reason, and can reply again. The accepted reply needs no
/// entry — it is on the notification.
/// </para>
/// </summary>
/// <typeparam name="TNotification">The owner's notification snapshot.</typeparam>
/// <param name="Notification">The notification as the owner holds it.</param>
/// <param name="RejectedReplies">The replies the owner rejected, oldest first.</param>
/// <param name="OwnerName">What the owner instance calls itself — the name it paired under,
/// such as its machine name — so a viewer can say which desktop holds the question. Null from
/// an owner that predates the field.</param>
/// <param name="Repository">The repository the owner worked out the notification is about, at
/// the push that wrote it (local ADR 0039 §6): its alias, or the Brain. Null — left out on the
/// wire — when the owner could not work it out, and from an owner that predates the field; a
/// viewer keeps such a notification under every repository choice.</param>
public sealed record NotificationPayload<TNotification>(
    TNotification Notification,
    IReadOnlyList<NotificationReplyRejection> RejectedReplies,
    string? OwnerName = null,
    PublishedRepository? Repository = null);

/// <summary>
/// The repository a published notification is about, as its owner worked it out (local ADR 0039
/// §6): the alias the owner's header scope shows, or — <see cref="Alias"/> null — the Brain, per
/// local ADR 0027 §2. "Not known" is no value of this type: it is its absence on the payload, so
/// the Brain and "not known" can never be read for one another. Which alias a notification is
/// published under is the owner's to work out (local ADR 0078).
/// </summary>
/// <param name="Alias">The owner's alias for the repository; null for the Brain.</param>
public sealed record PublishedRepository(string? Alias)
{
    /// <summary>About no repository: the Brain's.</summary>
    public static PublishedRepository Brain { get; } = new((string?)null);

    /// <summary>Whether it is the Brain's rather than a repository's.</summary>
    [JsonIgnore]
    public bool IsBrain => string.IsNullOrWhiteSpace(Alias);
}

/// <summary>A reply the owner instance rejected, and why.</summary>
/// <param name="ReplyId">The reply.</param>
/// <param name="FromDeviceId">The sync device the person replied on.</param>
/// <param name="Reason">One of <see cref="NotificationReplyReasons"/>.</param>
/// <param name="Code">The owner's own error code — <c>reply.owner_only</c>, <c>reply.invalid</c> and so on.</param>
/// <param name="Message">What to tell the person. Never the reply's own text.</param>
/// <param name="At">When the owner rejected it.</param>
public sealed record NotificationReplyRejection(
    Guid ReplyId,
    Guid FromDeviceId,
    string Reason,
    string Code,
    string Message,
    DateTimeOffset At);

/// <summary>The three reasons a reply is rejected for, as the plan names them. Which of its
/// refusal codes gives which reason is the owner's to say (local ADR 0078).</summary>
public static class NotificationReplyReasons
{
    /// <summary>Another reply was accepted first.</summary>
    public const string AlreadyAnswered = "already-answered";

    /// <summary>The question was closed, or the alert acknowledged, before the reply reached
    /// the owner.</summary>
    public const string Closed = "closed";

    /// <summary>The reply does not fit the question, comes from where it may not, or names a
    /// question the owner does not hold.</summary>
    public const string Invalid = "invalid";
}

/// <summary>How a <see cref="NotificationPayload{TNotification}"/> is written to and read from
/// a <see cref="NotificationChange"/>: the one place the envelope is serialized, so the desktop
/// that pushes and the phone that pulls read it alike.</summary>
public static class NotificationPayloadJson
{
    /// <summary>The feature key the exchange answers to beside <c>sync</c> — the Notifications
    /// context's own <c>notifications</c> key, copied so the loop can gate without the owner
    /// (pinned equal by the owner's adapters' tests).</summary>
    public const string FeatureKey = "notifications";

    /// <summary>How the payload is written: camel-cased, enums as their names, nulls left out.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary><paramref name="payload"/> as the element a <see cref="NotificationChange"/> carries.</summary>
    public static JsonElement Write<TNotification>(NotificationPayload<TNotification> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return JsonSerializer.SerializeToElement(payload, Options);
    }

    /// <summary>The payload a change carries, or null for one this build cannot read.</summary>
    public static NotificationPayload<TNotification>? Read<TNotification>(NotificationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        try
        {
            return change.Notification.Deserialize<NotificationPayload<TNotification>>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
