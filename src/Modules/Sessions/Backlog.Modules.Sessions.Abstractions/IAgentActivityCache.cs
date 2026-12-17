namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// Keeps the parsed runs of a transcript on disk, keyed on the file, the moment it
/// was last written and the threshold it was folded at, so an activity read parses
/// only what has changed.
/// <para>
/// The threshold (<see cref="AgentActivityEntry.IdleAfter"/>) is in the key rather than a
/// version number, so moving it invalidates every entry without anyone remembering to.
/// </para>
/// <para>
/// Synchronous and non-throwing: it sits inside a read a person waits on. An unreadable
/// entry is a miss and an unwritable one is parsed again next time.
/// </para>
/// </summary>
public interface IAgentActivityCache
{
    /// <summary>What is stored for this file as written at that instant and folded at
    /// that threshold, or null when nothing is — including when what is stored cannot
    /// be read, was written by an older version of this app, describes a different
    /// write of the same file, or was folded at a threshold nobody uses any
    /// more.</summary>
    AgentActivityEntry? TryRead(string path, DateTimeOffset writtenAt, TimeSpan idleAfter);

    /// <summary>Stores one parsed transcript. Failure is not reported, because there
    /// is nothing a caller could usefully do about it.</summary>
    void Write(string path, DateTimeOffset writtenAt, AgentActivityEntry entry);

    /// <summary>Drops everything stored here, which is what survives a restart, so the
    /// next run of the app parses every transcript again. Not the next read: a reader
    /// may keep its own memory in front of this cache, and that memory is the reader's
    /// and ends with the process — forgetting here does not clear it.</summary>
    void Forget();
}

/// <summary>
/// One transcript's parsed activity, as the cache holds it: the runs and waits the
/// fold produced over the whole file, before any horizon is applied.
/// <para>
/// Whole-file rather than windowed, because the horizon moves and the file does not.
/// An entry stored against a four-week read has to be usable by a twelve-week one, and
/// clipping is the cheap half of the work.
/// </para>
/// </summary>
public sealed record AgentActivityEntry(
    IReadOnlyList<AgentActivityRun> Runs,
    IReadOnlyList<AgentActivityWait> Waits,
    TimeSpan IdleAfter)
{
    /// <summary>
    /// Every refusal for a usage limit in the file, whole-file for the reason the runs
    /// are. Not part of the key: a hit is read off a line rather than folded at a
    /// threshold, so nothing about it can go stale while the file stands still — but
    /// an entry written before hits were read carries none, and the disk half's
    /// version is what sends those back to the transcript.
    /// </summary>
    public IReadOnlyList<AgentLimitHit> LimitHits { get; init; } = [];

    /// <summary>
    /// Every human turn in the file, whole-file and ascending, on the terms
    /// <see cref="LimitHits"/> is kept: read off a line rather than folded, and sent
    /// back to the transcript by the disk half's version when an entry predates it.
    /// </summary>
    public IReadOnlyList<DateTimeOffset> HumanTurns { get; init; } = [];
}
