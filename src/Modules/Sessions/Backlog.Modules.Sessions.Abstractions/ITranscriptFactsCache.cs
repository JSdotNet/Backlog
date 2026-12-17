namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// What one pass over a transcript established about it: the folder it ran in, the
/// branch it was on, and how many human turns the person took.
/// <para>
/// <see cref="Turns"/> is null where the transcript stated nothing countable, on the
/// same terms <see cref="AgentSession.TurnCount"/> sets — a transcript holding only
/// queued prompts is a real thing. It is never null here because the read was
/// interrupted; an interrupted read is not written.
/// </para>
/// </summary>
public sealed record TranscriptFacts(string Folder, string? Branch, int? Turns)
{
    /// <summary>Where the session was run from — <c>claude-desktop</c>, <c>cli</c> —
    /// as the transcript's first line naming it spelled it, or null.</summary>
    public string? Entrypoint { get; init; }

    /// <summary>The pull requests the session linked, oldest first. Empty where it
    /// linked none.</summary>
    public IReadOnlyList<AgentPullRequest> PullRequests { get; init; } = [];

    /// <summary>The tokens the session spent per model. Empty where it answered nothing
    /// with a real model.</summary>
    public IReadOnlyList<AgentModelUsage> ModelUsage { get; init; } = [];
}

/// <summary>
/// Keeps what a full pass over a transcript established on disk, keyed on the file,
/// its length and the moment it was last written, so a session read opens only the
/// transcripts that have changed. The sibling of <see cref="IAgentActivityCache"/>, for
/// the facts the session list reads out of a transcript.
/// <para>
/// Keyed on length and write time together: a coarse timestamp can miss an append, and a
/// rewrite can keep the length.
/// </para>
/// <para>
/// Synchronous and non-throwing: an entry that cannot be read is a miss, and one that
/// cannot be written is read again next time.
/// </para>
/// </summary>
public interface ITranscriptFactsCache
{
    /// <summary>What is stored for this file at this length and write time, or null
    /// when nothing is — including when what is stored was written for a different
    /// length or write time, cannot be read, or came from another version of this
    /// app.</summary>
    TranscriptFacts? TryRead(string path, long length, DateTimeOffset writtenAt);

    /// <summary>Stores the facts a complete pass over the file established. Failure
    /// is not reported, because there is nothing a caller could usefully do about
    /// it.</summary>
    void Write(string path, long length, DateTimeOffset writtenAt, TranscriptFacts facts);

    /// <summary>Drops every stored entry, which is what survives a restart, so the next
    /// run of the app opens every transcript again. Not the next read: a reader may keep
    /// its own memory in front of this cache, and that memory is the reader's and ends
    /// with the process — forgetting here does not clear it.</summary>
    void Forget();
}
