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
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.UnitTests.FileSystem;

public sealed class AgentSessionRecordStoreTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("agent-session-record-store-tests");

    private string _root => _temp.Combine("data");

    private static readonly DateTimeOffset Noon = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    public void Dispose() => _temp.Dispose();

    private AgentSessionRecordStore Store() => new(() => _root);

    /// <summary>A record comes back with everything it was written with — the local
    /// half the sync record never carries included — and reads as a record rather than
    /// a live session.</summary>
    [Fact]
    public void A_record_written_is_a_record_read_back()
    {
        var store = Store();

        var update = store.Save([Record("s-1", title: "Rewrite the pairing dialog copy", hits: [Hit(Noon.AddMinutes(-1))])]);

        Assert.Equal(new SessionRecordUpdate(1, 0), update);

        var read = Assert.Single(store.All());
        Assert.Equal("Rewrite the pairing dialog copy", read.Session.Title);
        Assert.Equal(@"D:\Repos\Backlog", read.Session.WorkingFolder);
        Assert.Equal("backlog", read.Session.ResolvedRepository);
        Assert.Equal(AgentSessionOrigin.Recorded, read.Session.Origin);
        Assert.Equal(AgentSessionState.Finished, read.Session.State);

        var hit = Assert.Single(read.Activity!.LimitHits);
        Assert.Equal(AgentLimitKind.FiveHour, hit.Kind);
        Assert.Equal("org_spend_cap_reached", hit.OverageDisabledReason);
        Assert.False(hit.IsUsingOverage);
    }

    /// <summary>A second reading amends the record rather than replacing it: a title the
    /// reading lost is kept, a hit only the record held is kept, and the count says one
    /// record was amended rather than started.</summary>
    [Fact]
    public void A_second_reading_amends_the_record()
    {
        var store = Store();

        store.Save([Record("s-1", title: "First name", hits: [Hit(Noon.AddHours(-3))])]);
        var update = store.Save([Record("s-1", title: "", hits: [Hit(Noon.AddMinutes(-1))])]);

        Assert.Equal(new SessionRecordUpdate(0, 1), update);

        var read = Assert.Single(store.All());
        Assert.Equal("First name", read.Session.Title);
        Assert.Equal([Noon.AddHours(-3), Noon.AddMinutes(-1)], read.Activity!.LimitHits.Select(hit => hit.At));
    }

    /// <summary>The person's turns are kept with the record, so a session whose
    /// transcript is gone still counts its working stretches (ADR 0096 §11).</summary>
    [Fact]
    public void Human_turns_are_kept_with_the_record()
    {
        var store = Store();

        store.Save([Record("s-1", turns: [Noon.AddHours(-4), Noon.AddHours(-1)])]);

        Assert.Equal([Noon.AddHours(-4), Noon.AddHours(-1)], Assert.Single(store.All()).Activity!.HumanTurns);
    }

    /// <summary>A record written before the turns were kept has no such field. It reads
    /// as a record with no human turns, rather than as one this build cannot read.</summary>
    [Fact]
    public void A_record_written_before_human_turns_were_kept_reads_none()
    {
        var store = Store();
        store.Save([Record("s-1", turns: [Noon.AddHours(-1)])]);

        var file = Assert.Single(Directory.GetFiles(_root, "*.json"));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.True(json.Remove("humanTurns"));
        File.WriteAllText(file, json.ToJsonString());

        var read = Assert.Single(store.All());
        Assert.Empty(read.Activity!.HumanTurns);
        Assert.Single(read.Activity.Runs);
    }

    /// <summary>A file this build cannot read is somebody's only record of a session. It
    /// is left exactly as it is, never overwritten by a reading of the same session.</summary>
    [Fact]
    public void An_unreadable_record_is_never_overwritten()
    {
        var store = Store();
        store.Save([Record("s-1")]);

        var file = Assert.Single(Directory.GetFiles(_root, "*.json"));
        File.WriteAllText(file, "{ not json");

        var update = store.Save([Record("s-1")]);

        Assert.Equal(SessionRecordUpdate.None, update);
        Assert.Equal("{ not json", File.ReadAllText(file));
        Assert.Empty(store.All());
    }

    /// <summary>The Claude desktop app's facts are a reading of its store, made again on
    /// every read, and a record keeps no copy of them: neither is written to the file,
    /// and a record read back has neither.</summary>
    [Fact]
    public void A_record_keeps_no_desktop_record_facts()
    {
        var store = Store();
        var record = Record("s-1");

        store.Save([record with { Session = record.Session with { Archived = false, ScheduledTask = "nightly-sweep", DesktopTitle = "DESIGN: Finance app design" } }]);

        var file = Assert.Single(Directory.GetFiles(_root, "*.json"));
        var json = File.ReadAllText(file);
        Assert.DoesNotContain("nightly-sweep", json, StringComparison.Ordinal);
        Assert.DoesNotContain("archived", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Finance app design", json, StringComparison.Ordinal);

        var read = Assert.Single(store.All());
        Assert.Null(read.Session.Archived);
        Assert.Null(read.Session.ScheduledTask);
        Assert.Null(read.Session.DesktopTitle);
        Assert.Equal(record.Session.Title, read.Session.Title);
    }

    /// <summary>A record is written no earlier than anything folded into it, so a file last
    /// written before the bound holds nothing after it: the bounded read leaves it unread.</summary>
    [Fact]
    public void Records_last_written_before_a_time_are_left_unread()
    {
        var store = Store();
        store.Save([Record("s-old")]);
        File.SetLastWriteTimeUtc(Assert.Single(Directory.GetFiles(_root, "*.json")), Noon.AddDays(-30).UtcDateTime);
        store.Save([Record("s-new")]);

        var since = store.AmendedSince(Noon.AddDays(-10));

        Assert.Equal(["s-new"], since.Select(record => record.Session.Id));
        Assert.Equal(2, store.All().Count);
    }

    /// <summary>A record is found by its session id however long ago it was last written, and
    /// only the sessions asked for come back — an id that is a prefix of another's included.</summary>
    [Fact]
    public void Records_are_found_by_session_id_whenever_they_were_written()
    {
        var store = Store();
        store.Save([Record("s-1")]);
        File.SetLastWriteTimeUtc(Assert.Single(Directory.GetFiles(_root, "*.json")), Noon.AddDays(-30).UtcDateTime);
        store.Save([Record("s-10"), Record("s-2"), Record("s-1", kind: AgentSessionKind.Copilot), Record("weird id/with:chars")]);

        var found = store.OfSessions(["S-1", "weird id/with:chars", "s-missing"]);

        Assert.Equal(
            [("s-1", AgentSessionKind.Claude), ("s-1", AgentSessionKind.Copilot), ("weird id/with:chars", AgentSessionKind.Claude)],
            found.Select(record => (record.Session.Id, record.Session.Kind)).Order());
        Assert.Empty(store.OfSessions([]));
    }

    /// <summary>Two agents issuing one session id are two records.</summary>
    [Fact]
    public void Two_agents_with_one_session_id_are_two_records()
    {
        var store = Store();

        store.Save([Record("same"), Record("same", kind: AgentSessionKind.Copilot)]);

        Assert.Equal(2, store.All().Count);
    }

    private static AgentSessionRecord Record(
        string id,
        string title = "A session",
        AgentSessionKind kind = AgentSessionKind.Claude,
        IReadOnlyList<AgentLimitHit>? hits = null,
        IReadOnlyList<DateTimeOffset>? turns = null) =>
        new(
            new AgentSession(
                id,
                kind,
                "11111111-1111-1111-1111-111111111111",
                "Workshop PC",
                title,
                @"D:\Repos\Backlog",
                null,
                "main",
                Noon.AddHours(-4),
                Noon,
                AgentSessionState.Running,
                7,
                AgentSessionOrigin.Local)
            {
                ResolvedRepository = "backlog"
            },
            new AgentSessionActivity(
                id,
                kind,
                "11111111-1111-1111-1111-111111111111",
                "Workshop PC",
                [new AgentActivityRun(Noon.AddHours(-4), Noon)],
                [])
            {
                LimitHits = hits ?? [],
                HumanTurns = turns ?? []
            },
            Noon);

    private static AgentLimitHit Hit(DateTimeOffset at) =>
        new(at, AgentLimitKind.FiveHour, "five_hour")
        {
            ResetsAt = at.AddHours(3),
            OverageStatus = "rejected",
            OverageDisabledReason = "org_spend_cap_reached",
            IsUsingOverage = false
        };
}
