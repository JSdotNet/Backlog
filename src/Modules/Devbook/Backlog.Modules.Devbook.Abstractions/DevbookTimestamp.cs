using System.Globalization;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The one spelling the Devbook context writes an instant in, wherever it leaves
/// the store as text — a reply folded into a remark, a decision on the wire.
/// </summary>
public static class DevbookTimestamp
{
    /// <summary>
    /// <paramref name="at"/> as ISO 8601 in UTC with a <c>Z</c>, and no fraction when
    /// there is none.
    /// <para>
    /// Spelled here rather than left to a serializer, whose <see cref="DateTimeOffset"/>
    /// carries an offset — <c>+00:00</c> at best, and the machine's own at worst when a
    /// stamp came off a local clock.
    /// </para>
    /// </summary>
    public static string Utc(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
}
