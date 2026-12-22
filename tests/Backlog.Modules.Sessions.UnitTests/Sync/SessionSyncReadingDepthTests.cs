using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;

namespace Backlog.Modules.Sessions.UnitTests.Sync;

/// <summary>
/// The push reads its sessions at full depth, and must go on doing so.
/// <para>
/// The session source can answer a timestamps-only reading — the same sessions with
/// nothing a transcript is opened for — and a record built from one would carry no
/// branch, no turn count and no work to every other machine. This pins the depth the
/// Sessions half of the exchange asks for when the push lists what moved, beside the
/// replication's own tests rather than inside them, so the guard is found under its own
/// name.
/// </para>
/// </summary>
public sealed class SessionSyncReadingDepthTests
{
    [Fact]
    public async Task The_push_reads_its_sessions_at_full_depth()
    {
        var source = new StubSessionSource(AgentSessions.Local());
        var replication = new SessionReplication(
            source,
            new StubSessionRepositoryAliases(),
            new InMemoryReplicatedSessionStore());

        await replication.ListChangedSinceAsync(DateTimeOffset.MinValue, TestContext.Current.CancellationToken);

        Assert.NotEmpty(source.Queries);
        Assert.All(source.Queries, query => Assert.Equal(AgentSessionDetail.Full, query.Detail));
    }
}
