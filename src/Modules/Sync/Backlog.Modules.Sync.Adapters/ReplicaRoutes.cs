using System.Globalization;

using Backlog.Modules.Sync.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// What the task, session and annotation exchanges share: the pull URL, the
/// cursor answers a device recovers from, and how far a watermark may move
/// after a batch. They differ only by route and by which stamp a record
/// carries, so those are the parameters.
/// </summary>
internal static class ReplicaRoutes
{
    /// <summary>The pull URL for <paramref name="route"/> with its query. The
    /// cursor is escaped rather than concatenated: it is base64 of a signed
    /// payload, so <c>+</c> and <c>=</c> are ordinary characters in it and a raw
    /// <c>+</c> would arrive as a space and fail its own signature check.</summary>
    internal static string PullRoute(string route, string? since, int maxItems)
    {
        var pull = $"{SyncRoutes.Absolute(route)}?maxItems={maxItems.ToString(CultureInfo.InvariantCulture)}";

        return string.IsNullOrWhiteSpace(since)
            ? pull
            : $"{pull}&since={Uri.EscapeDataString(since)}";
    }

    /// <summary>The two answers that mean "that cursor cannot be resumed from",
    /// which the device recovers from by forgetting it: starting over loses
    /// only the position, and a record that arrives twice lands on its own row.</summary>
    internal static bool Retired(string code) =>
        code is SyncErrorCodes.SyncCursorExpired or SyncErrorCodes.SyncCursorMalformed;

    /// <summary>
    /// How far the watermark may move once a batch has been accepted, or null
    /// when it may not move at all.
    /// <para>
    /// The final batch's last stamp, since everything selected has been sent.
    /// Otherwise the highest stamp strictly below the batch's last, since a
    /// record sharing that stamp may wait in the next batch. Null when a whole
    /// batch shares one stamp: it is sent again, free under a whole-document upsert.
    /// </para>
    /// </summary>
    internal static DateTimeOffset? WatermarkAfter<T>(IReadOnlyList<T> batch, bool final, Func<T, DateTimeOffset> stamp)
    {
        if (final) return stamp(batch[^1]);

        var boundary = stamp(batch[^1]);

        return batch
            .Select(stamp)
            .Where(value => value < boundary)
            .Select(value => (DateTimeOffset?)value)
            .Max();
    }
}
