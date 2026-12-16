using System.Globalization;
using System.Security.Cryptography;

namespace Backlog.Modules.Devbook.Contracts.Database;

/// <summary>
/// The file-level facts the writer recorded for one Markdown file, and the drift check
/// they exist for (local ADR 0004): <see cref="Size"/> and <see cref="Mtime"/> from one
/// <c>stat</c> first, <see cref="SourceHash"/> only when the time disagrees.
/// </summary>
/// <param name="Path">Repository-relative, <c>/</c>-separated, as the writer
/// spells it.</param>
/// <param name="Size">Bytes, as the writer read them.</param>
/// <param name="Mtime">Milliseconds since the Unix epoch.</param>
/// <param name="SourceHash">Lowercase hex SHA-256 of the file's bytes.</param>
public sealed record DevbookFileState(string Path, long Size, long Mtime, string SourceHash)
{
    /// <summary>
    /// Whether the file at <paramref name="fullPath"/> has moved on from what this
    /// row records. A file not on disk is gone, not drifted — the caller asks that
    /// separately. Anything that goes wrong while asking counts as drift.
    /// </summary>
    public bool HasDrifted(string fullPath)
    {
        try
        {
            var file = new FileInfo(fullPath);
            if (!file.Exists) return false;

            if (file.Length != Size) return true;
            if (UnixMilliseconds(file.LastWriteTimeUtc) != Mtime) return HashDiffers(fullPath);

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// Whether the file at <paramref name="fullPath"/> still looks the way this
    /// row records it, asked from the <c>stat</c> alone — <see cref="HasDrifted"/> without
    /// the hash, for the Devbook menu's rail, which must not read Markdown. Over-reports
    /// drift, never under-reports it.
    /// </summary>
    public bool LooksStale(string fullPath)
    {
        try
        {
            var file = new FileInfo(fullPath);
            if (!file.Exists) return false;

            return file.Length != Size || UnixMilliseconds(file.LastWriteTimeUtc) != Mtime;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// A file's modification time in the units the writer recorded, rounded the
    /// same way it rounds — Node's half-up <c>Math.round</c>, which for a positive offset is
    /// <see cref="MidpointRounding.AwayFromZero"/> — or every comparison misses by a millisecond.
    /// </summary>
    internal static long UnixMilliseconds(DateTime lastWriteUtc)
    {
        var ticks = new DateTimeOffset(DateTime.SpecifyKind(lastWriteUtc, DateTimeKind.Utc)).UtcTicks
            - DateTimeOffset.UnixEpoch.UtcTicks;

        return (long)Math.Round((double)ticks / TimeSpan.TicksPerMillisecond, MidpointRounding.AwayFromZero);
    }

    private bool HashDiffers(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);
        var hash = Convert.ToHexStringLower(SHA256.HashData(stream));

        return !string.Equals(hash, SourceHash, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Which retrieval tier a repository has, which is the one place ADR 0004's
/// ladder reaches the user rather than degrading quietly behind them.
///
/// <para>Browsing degrades to Markdown because browsing touches the handful of
/// files on screen. Search cannot: scanning the corpus per query is not a
/// fallback, it is a hang. So a repository with no database has no search, and
/// the surface that offers it has to say so — see
/// <see cref="DevbookRetrieval.UnavailableMessage"/>.</para>
/// </summary>
public enum DevbookRetrievalTier
{
    /// <summary>No database, so no index to search. Named, not empty.</summary>
    Unavailable,

    /// <summary>A database, so full-text search answers. The only search tier:
    /// no chapter is embedded (local ADR 0004, as amended by local ADR 0083).</summary>
    FullText
}

/// <summary>What a retrieval surface says about the tier it has.</summary>
public static class DevbookRetrieval
{
    /// <summary>
    /// The tier available from an open database, or
    /// <see cref="DevbookRetrievalTier.Unavailable"/> when there is none.
    /// </summary>
    public static DevbookRetrievalTier TierFor(DevbookDatabase? database) =>
        database is null ? DevbookRetrievalTier.Unavailable : DevbookRetrievalTier.FullText;

    /// <summary>
    /// The words a surface shows for <see cref="DevbookRetrievalTier.Unavailable"/>.
    /// The app builds the database itself when a repository is read (local
    /// ADR 0015), so there is nothing for the reader to run: what they are told is
    /// that it is on its way.
    /// </summary>
    public static string UnavailableMessage(string surface) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0} needs this repository's devbook index, which has not been built yet. Backlog builds it in the background when the devbook is opened — try again in a moment.",
            surface);
}
