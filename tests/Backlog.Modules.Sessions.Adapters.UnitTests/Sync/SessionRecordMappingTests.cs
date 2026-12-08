using System.Text.Json;

using Backlog.Modules.Sessions.Adapters.Sync;

namespace Backlog.Modules.Sessions.Adapters.UnitTests.Sync;

/// <summary>
/// The mapping alone, below the exchange: what a local session becomes on the wire and what a
/// record from another machine becomes here. The push's own tests assert the same boundary over
/// the bytes that went out; these are the facts that need no wire.
/// </summary>
public sealed class SessionRecordMappingTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid OtherDevice = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>The mapping itself, below the push: the desktop app's sidebar name never
    /// becomes the record's title, which stays the session's own.</summary>
    [Fact]
    public void The_sidebar_title_never_reaches_the_mapped_record()
    {
        var session = AgentSessions.Local();
        var aliases = new StubSessionRepositoryAliases();

        var plain = SessionRecordMapping.ToRecord(session, aliases, activity: null);
        var stamped = SessionRecordMapping.ToRecord(session with { DesktopTitle = "DESIGN: Finance app design" }, aliases, activity: null);

        Assert.Equal(session.Title, stamped.Title);
        Assert.Equal(JsonSerializer.Serialize(plain), JsonSerializer.Serialize(stamped));
    }

    /// <summary>The context reading is this machine's reading of its own transcript and never
    /// travels: a session carrying one maps to the same record as one without.</summary>
    [Fact]
    public void The_context_reading_never_reaches_the_mapped_record()
    {
        var session = AgentSessions.Local();
        var aliases = new StubSessionRepositoryAliases();

        var plain = SessionRecordMapping.ToRecord(session, aliases, activity: null);
        var read = SessionRecordMapping.ToRecord(
            session with { Context = new AgentSessionContext(106_800, 240_000) { Compactions = 2, LastCompactionTrigger = "auto", LastCompactionPreTokens = 235_302 } },
            aliases,
            activity: null);

        Assert.Equal(JsonSerializer.Serialize(plain), JsonSerializer.Serialize(read));
    }

    /// <summary>A record from another machine holds what that machine resolved
    /// — there is no folder here to resolve it from again — and an older record
    /// without the field reads as unresolved rather than failing.</summary>
    [Fact]
    public void A_replicated_record_keeps_the_resolved_repository_it_arrived_with()
    {
        Assert.Equal(
            "backlog",
            SessionRecordMapping.ToSession(
                SessionRecords.Entry(OtherDevice, repositoryAlias: null, resolvedRepositoryAlias: "backlog"),
                Noon).ResolvedRepository);

        Assert.Null(SessionRecordMapping.ToSession(SessionRecords.Entry(OtherDevice), Noon).ResolvedRepository);
    }
}
