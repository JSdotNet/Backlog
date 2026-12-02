using System.Net;
using System.Text.Json;

using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// One session exchange: what leaves the machine, how far the watermark may move,
/// and when the pull stops.
///
/// <para>The session drives a real <see cref="SessionSyncClient"/> over a scripted
/// wire rather than a stand-in, because half of what these assert is the shape of
/// the request that would actually have gone out — and the sanitization boundary
/// can only honestly be asserted against a serialized body.</para>
/// </summary>
public sealed class SessionSyncSessionTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid ThisDevice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ThisOwner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid AnotherOwner = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>Progress recorded for the fixture's own device. A seeded state
    /// with no identity is started over on first use, by design, so a test
    /// seeding progress it wants kept has to say whose it is.</summary>
    private static SessionSyncState Mine(DateTimeOffset watermark, string? cursor) =>
        new(watermark, cursor, ThisOwner, ThisDevice, KeepsOwnRecords: true);

    private static readonly Guid OtherDevice = Guid.Parse("33333333-3333-3333-3333-333333333333");

    // --- The sanitization boundary --------------------------------------------

    /// <summary>
    /// <strong>The one test this whole slice exists to keep passing.</strong>
    /// .devbook/arc42/adr/0005 §Session records permits sixteen fields to leave a machine and
    /// says a whitelist and a filter fail in opposite directions. This asserts over
    /// the bytes that went out, not over the DTO: a test on the record would go on
    /// passing if somebody widened the wire contract, which is exactly the change
    /// that would leak. The title travels by the owner's decision of 2026-09-23;
    /// the folder still does not, in any part above its own name.
    /// </summary>
    [Fact]
    public async Task The_pushed_body_carries_no_working_folder()
    {
        using var fixture = Fixture.Create(sessions:
        [
            AgentSessions.Local(
                title: "Rewrite the pairing dialog copy",
                workingFolder: @"C:\Users\jane\repos\backlog\src\App")
        ]);

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Ok<SessionSyncSummary>>(result.Value);

        // The literal strings, so the assertion fails on a field that carried them
        // under any name at all - "workingFolder", "path", "cwd".
        Assert.DoesNotContain(@"C:\\Users", fixture.LastBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jane", fixture.LastBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("workingFolder", fixture.LastBody, StringComparison.OrdinalIgnoreCase);

        var record = fixture.PushedRecord();
        Assert.Equal("Rewrite the pairing dialog copy", record.GetProperty("title").GetString());
        Assert.Equal(DeliveryRunWorktrees.KeyOf(@"C:\Users\jane\repos\backlog\src\App"), record.GetProperty("worktreeKey").GetString());
        Assert.StartsWith("App-", record.GetProperty("worktreeKey").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A title longer than the service accepts is cut to the shared cap rather than
    /// sent whole: a record the service refuses is refused on every cycle for ever.
    /// </summary>
    [Fact]
    public async Task A_long_title_is_cut_to_the_shared_cap()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(title: new string('t', SessionRecordLimits.TitleLength + 40))]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SessionRecordLimits.TitleLength, fixture.PushedRecord().GetProperty("title").GetString()!.Length);
    }

    /// <summary>
    /// The other half of the same rule, said as a whitelist rather than as a list
    /// of things that must be absent: these nineteen property names and no others —
    /// the twenty whitelisted fields less the machine id the service stamps.
    /// A field added to the wire fails here even if nobody thought to write a test
    /// naming it, which is the only form of this assertion that keeps working
    /// against a change nobody anticipated.
    /// </summary>
    [Fact]
    public async Task The_pushed_body_carries_exactly_the_whitelisted_fields()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local()]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(fixture.LastBody);
        var record = document.RootElement.GetProperty("sessions")[0];

        var fields = record.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "agentKind",
                "branch",
                "durationSeconds",
                "entrypoint",
                "humanTurns",
                "lastActivityAt",
                "limitHits",
                "machineName",
                "modelUsage",
                "pullRequests",
                "repositoryAlias",
                "resolvedRepositoryAlias",
                "runs",
                "sessionId",
                "startedAt",
                "title",
                "turnCount",
                "waits",
                "worktreeKey"
            ],
            fields);
    }

    /// <summary>
    /// The Claude desktop app's facts — whether it archived the session, the scheduled
    /// task it is a run of, the name its sidebar shows — are this machine's reading of
    /// another application's store and are on no whitelist. A session carrying them
    /// pushes the same record, byte for byte, as the session without them.
    /// </summary>
    [Fact]
    public async Task The_desktop_record_facts_never_change_the_pushed_record()
    {
        using var plain = Fixture.Create(sessions: [AgentSessions.Local()]);
        using var stamped = Fixture.Create(sessions:
        [
            AgentSessions.Local() with { Archived = false, ScheduledTask = "nightly-sweep", DesktopTitle = "DESIGN: Finance app design" }
        ]);

        await plain.Session.PushAsync(TestContext.Current.CancellationToken);
        await stamped.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(plain.PushedRecord().GetRawText(), stamped.PushedRecord().GetRawText());
        Assert.DoesNotContain("nightly-sweep", stamped.LastBody, StringComparison.Ordinal);
        Assert.DoesNotContain("archived", stamped.LastBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Finance app design", stamped.LastBody, StringComparison.Ordinal);
    }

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

    /// <summary>
    /// The thirteenth whitelisted field is the machine id, and the pushing device does
    /// not send it: the service stamps it from the token. There is no field to set,
    /// which is what makes "a caller may only write records stamped with its own
    /// machine id" hold by construction.
    /// </summary>
    [Fact]
    public async Task The_pushed_body_names_no_machine_id()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local()]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("machineId", fixture.LastBody, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A record from another environment is not this machine's to publish.
    /// .devbook/arc42/adr/0005 §Session records makes session records single-writer, and
    /// re-publishing another machine's record under this device's token would
    /// attach its work to this box — and, because the watermark would then advance
    /// on a replicated stamp, do it again every cycle for ever.
    /// </summary>
    [Fact]
    public async Task A_replicated_session_is_never_pushed()
    {
        using var fixture = Fixture.Create(sessions:
        [
            AgentSessions.Local(id: "mine"),
            AgentSessions.Local(id: "theirs", origin: AgentSessionOrigin.Replicated)
        ]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"mine\"", fixture.LastBody, StringComparison.Ordinal);
        Assert.DoesNotContain("\"theirs\"", fixture.LastBody, StringComparison.Ordinal);
    }

    // --- The repository alias --------------------------------------------------

    /// <summary>Where the machine has an alias for the repository the agent
    /// recorded, the alias travels — that is the word .devbook/arc42/adr/0005 asks
    /// for.</summary>
    [Fact]
    public async Task A_configured_repository_travels_as_its_alias()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(repository: "jsdotnet/backlog")],
            aliases: new Dictionary<string, string> { ["jsdotnet/backlog"] = "backlog" });

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal("backlog", fixture.PushedRecord().GetProperty("repositoryAlias").GetString());
    }

    /// <summary>
    /// Where it has none, the recorded <c>owner/name</c> travels rather than null.
    /// An alias is a label this machine happens to have configured; the repository
    /// is a fact about the session, and dropping the fact because the label is
    /// missing would lose it on every machine nobody has configured.
    /// </summary>
    [Fact]
    public async Task An_unconfigured_repository_travels_as_the_recorded_coordinate()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(repository: "jsdotnet/backlog")]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal("jsdotnet/backlog", fixture.PushedRecord().GetProperty("repositoryAlias").GetString());
    }

    /// <summary>
    /// A session the agent recorded no repository for sends null, and nothing is
    /// derived from the folder it was running in. <c>.devbook/domain/sessions/domain.md</c>
    /// is explicit that a repository guessed from a path is indistinguishable from
    /// a recorded one and wrong — and the machine receiving it has no way to tell
    /// the two apart, so a guess made here would be believed there.
    /// </summary>
    [Fact]
    public async Task A_session_with_no_recorded_repository_sends_null_and_never_the_folder()
    {
        using var fixture = Fixture.Create(sessions:
        [
            AgentSessions.Local(repository: null, workingFolder: @"C:\Users\jane\repos\backlog")
        ]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(JsonValueKind.Null, fixture.PushedRecord().GetProperty("repositoryAlias").ValueKind);
        Assert.DoesNotContain("jane", fixture.LastBody, StringComparison.OrdinalIgnoreCase);
    }

    // --- The resolved repository ---------------------------------------------

    /// <summary>
    /// The repository the source placed the session in travels in its own field,
    /// under the same alias-or-coordinate rule as the recorded one — and the
    /// recorded field stays null, because the agent still recorded nothing. The
    /// folder it was resolved from does not travel.
    /// </summary>
    [Fact]
    public async Task A_resolved_repository_travels_beside_the_recorded_one_as_its_alias()
    {
        using var fixture = Fixture.Create(
            sessions:
            [
                AgentSessions.Local(
                    repository: null,
                    workingFolder: @"C:\Users\jane\repos\backlog\.claude\worktrees\x",
                    resolvedRepository: "jsdotnet/backlog")
            ],
            aliases: new Dictionary<string, string> { ["jsdotnet/backlog"] = "bl" });

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var record = fixture.PushedRecord();
        Assert.Equal(JsonValueKind.Null, record.GetProperty("repositoryAlias").ValueKind);
        Assert.Equal("bl", record.GetProperty("resolvedRepositoryAlias").GetString());
        Assert.DoesNotContain("worktrees", fixture.LastBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unconfigured_resolved_repository_travels_as_its_coordinate()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(resolvedRepository: "jsdotnet/backlog")]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal("jsdotnet/backlog", fixture.PushedRecord().GetProperty("resolvedRepositoryAlias").GetString());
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

    // --- Turn count and duration ----------------------------------------------

    /// <summary>
    /// A turn count the agent never recorded must not arrive on the far side as
    /// zero. Zero is a count — it says a person opened a session and never spoke in
    /// it — and <c>.devbook/domain/sessions/domain.md#session-log</c> forbids filling a gap
    /// the agent left.
    /// </summary>
    [Fact]
    public async Task An_unrecorded_turn_count_does_not_travel_as_zero()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(turnCount: null)]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var travelled = fixture.PushedRecord().GetProperty("turnCount");

        // Null on the wire, not zero and not a sentinel. Zero would be a count, and
        // a sentinel reads as a number to anything that has not been told what it
        // means — including a future client of this service that never heard of it.
        Assert.Equal(JsonValueKind.Null, travelled.ValueKind);
        Assert.Null(SessionRecordMapping.ToSession(
            SessionRecords.Entry(OtherDevice, turnCount: null),
            Noon).TurnCount);
    }

    /// <summary>Duration is the interval between the two stamps, and zero where
    /// there is no start to measure from rather than a negative number or a
    /// guess.</summary>
    [Fact]
    public async Task Duration_is_the_interval_and_zero_without_a_start()
    {
        using var fixture = Fixture.Create(sessions:
        [
            AgentSessions.Local(id: "timed", startedAt: Noon.AddMinutes(-30), lastActivityAt: Noon),
            AgentSessions.Local(id: "untimed", startedAt: null, lastActivityAt: Noon.AddMinutes(1))
        ]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(fixture.LastBody);
        var records = document.RootElement.GetProperty("sessions").EnumerateArray().ToList();

        Assert.Equal(1_800, records[0].GetProperty("durationSeconds").GetInt64());
        Assert.Equal(0, records[1].GetProperty("durationSeconds").GetInt64());
    }

    // --- Activity intervals ----------------------------------------------------

    /// <summary>
    /// A session this machine folded an activity record for travels with its runs
    /// and waits, as timestamps and nothing else. This is what lets a reading
    /// device measure a session it did not run: the transcript stays home, and
    /// these two lists are the whole of what leaves it.
    /// </summary>
    [Fact]
    public async Task A_session_with_an_activity_record_travels_with_its_runs_and_waits()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "busy")],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(
                id: "busy",
                runs: [(Noon.AddMinutes(-30), Noon.AddMinutes(-20)), (Noon.AddMinutes(-10), Noon)],
                waits: [(Noon.AddMinutes(-20), Noon.AddMinutes(-10))])));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var record = fixture.PushedRecord();

        var runs = record.GetProperty("runs").EnumerateArray().ToList();
        Assert.Equal(2, runs.Count);
        Assert.Equal(Noon.AddMinutes(-30), runs[0].GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(Noon.AddMinutes(-20), runs[0].GetProperty("endedAt").GetDateTimeOffset());
        Assert.Equal(Noon, runs[1].GetProperty("endedAt").GetDateTimeOffset());

        var wait = Assert.Single(record.GetProperty("waits").EnumerateArray());
        Assert.Equal(Noon.AddMinutes(-20), wait.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(Noon.AddMinutes(-10), wait.GetProperty("endedAt").GetDateTimeOffset());
    }

    /// <summary>
    /// A session this machine folded refusals for travels with them — the instant,
    /// the kind by name, the raw bucket, the reset and the overage half — so a limit
    /// met on this machine is a fact about the week on every other.
    /// </summary>
    [Fact]
    public async Task A_session_with_limit_hits_travels_with_them()
    {
        var activity = AgentActivities.Local(id: "walled", runs: [(Noon.AddMinutes(-30), Noon)]) with
        {
            LimitHits =
            [
                new AgentLimitHit(Noon.AddMinutes(-1), AgentLimitKind.Weekly, "seven_day")
                {
                    ResetsAt = Noon.AddDays(3),
                    OverageStatus = "rejected",
                    OverageResetsAt = Noon.AddDays(20),
                    OverageDisabledReason = "org_spend_cap_reached",
                    IsUsingOverage = false
                }
            ]
        };

        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "walled")],
            agentActivity: new StubAgentActivitySource(activity));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var hit = Assert.Single(fixture.PushedRecord().GetProperty("limitHits").EnumerateArray());
        Assert.Equal(Noon.AddMinutes(-1), hit.GetProperty("at").GetDateTimeOffset());
        Assert.Equal("Weekly", hit.GetProperty("kind").GetString());
        Assert.Equal("seven_day", hit.GetProperty("rateLimitType").GetString());
        Assert.Equal(Noon.AddDays(3), hit.GetProperty("resetsAt").GetDateTimeOffset());
        Assert.Equal("rejected", hit.GetProperty("overageStatus").GetString());
        Assert.Equal(Noon.AddDays(20), hit.GetProperty("overageResetsAt").GetDateTimeOffset());
        Assert.Equal("org_spend_cap_reached", hit.GetProperty("overageDisabledReason").GetString());
        Assert.False(hit.GetProperty("isUsingOverage").GetBoolean());
    }

    /// <summary>
    /// The person's human turns travel as the twentieth whitelisted field (ADR 0019
    /// §6): instants and nothing else, so another machine can count the hours worked
    /// in this session without a word of what was said in it.
    /// </summary>
    [Fact]
    public async Task A_session_with_human_turns_travels_with_their_instants_only()
    {
        var activity = AgentActivities.Local(id: "worked", runs: [(Noon.AddMinutes(-30), Noon)]) with
        {
            HumanTurns = [Noon.AddMinutes(-30), Noon.AddMinutes(-10)]
        };

        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "worked")],
            agentActivity: new StubAgentActivitySource(activity));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var turns = fixture.PushedRecord().GetProperty("humanTurns").EnumerateArray().ToList();

        Assert.All(turns, turn => Assert.Equal(JsonValueKind.String, turn.ValueKind));
        Assert.Equal([Noon.AddMinutes(-30), Noon.AddMinutes(-10)], turns.Select(turn => turn.GetDateTimeOffset()));
    }

    /// <summary>
    /// A session the activity source had nothing for travels with null in both
    /// lists, and never with an empty one. Null says "no record"; an empty list says
    /// "a record, and this is what it held" — and the reader counts the two
    /// differently, so a pusher that sent <c>[]</c> for a session it could not fold
    /// would have every other machine reading that session as measured at zero.
    /// </summary>
    [Fact]
    public async Task A_session_without_an_activity_record_travels_with_null_lists()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "quiet"), AgentSessions.Local(id: "busy", lastActivityAt: Noon.AddMinutes(1))],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(
                id: "busy",
                runs: [(Noon.AddMinutes(-10), Noon)])));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(fixture.LastBody);
        var records = document.RootElement.GetProperty("sessions").EnumerateArray().ToList();

        var quiet = records.Single(record => record.GetProperty("sessionId").GetString() == "quiet");
        Assert.Equal(JsonValueKind.Null, quiet.GetProperty("runs").ValueKind);
        Assert.Equal(JsonValueKind.Null, quiet.GetProperty("waits").ValueKind);
        Assert.Equal(JsonValueKind.Null, quiet.GetProperty("humanTurns").ValueKind);

        var busy = records.Single(record => record.GetProperty("sessionId").GetString() == "busy");
        Assert.Equal(JsonValueKind.Array, busy.GetProperty("runs").ValueKind);
        Assert.Equal(JsonValueKind.Array, busy.GetProperty("humanTurns").ValueKind);
    }

    /// <summary>
    /// An empty list is kept as an empty list. Every Copilot session has empty
    /// waits, because Copilot cannot mark the boundary a wait needs, and that is a
    /// fact about the session the far side is owed rather than a gap to be mapped
    /// onto null.
    /// </summary>
    [Fact]
    public async Task An_empty_list_travels_as_empty_and_not_as_null()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "copilot", kind: AgentSessionKind.Copilot)],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(
                id: "copilot",
                kind: AgentSessionKind.Copilot,
                runs: [(Noon.AddMinutes(-10), Noon)],
                waits: [])));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var waits = fixture.PushedRecord().GetProperty("waits");

        Assert.Equal(JsonValueKind.Array, waits.ValueKind);
        Assert.Equal(0, waits.GetArrayLength());
    }

    /// <summary>
    /// A host that composed no activity source pushes the record it always did:
    /// null in both lists. That is the shape of every push before these fields
    /// existed, and the reader treats it as "no record" rather than as "measured at
    /// nothing".
    /// </summary>
    [Fact]
    public async Task A_host_without_an_activity_source_pushes_null_lists()
    {
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local()]);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var record = fixture.PushedRecord();

        Assert.Equal(JsonValueKind.Null, record.GetProperty("runs").ValueKind);
        Assert.Equal(JsonValueKind.Null, record.GetProperty("waits").ValueKind);
    }

    /// <summary>
    /// The activity port is the merged one every screen reads, so what it answers
    /// includes what other machines reported. A replicated record is not this
    /// machine's to publish, for the reason
    /// <see cref="A_replicated_session_is_never_pushed"/> gives — and here the
    /// failure would be quieter still, because the session itself is local and only
    /// its activity would be somebody else's.
    /// </summary>
    [Fact]
    public async Task Replicated_activity_is_never_attached_to_a_local_session()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "shared-id")],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(
                id: "shared-id",
                runs: [(Noon.AddMinutes(-10), Noon)],
                origin: AgentSessionOrigin.Replicated)));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(JsonValueKind.Null, fixture.PushedRecord().GetProperty("runs").ValueKind);
    }

    /// <summary>
    /// Activity is matched on the agent and the id together, never the id alone.
    /// <c>.devbook/domain/sessions/domain.md#session-identity</c> puts a session's identity
    /// at both, because two agents may issue the same string — and a Copilot
    /// session's runs attached to a Claude session of the same id would be one
    /// machine's measure of the wrong session.
    /// </summary>
    [Fact]
    public async Task Activity_is_matched_on_the_agent_and_the_id_together()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "shared-id", kind: AgentSessionKind.Claude)],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(
                id: "shared-id",
                kind: AgentSessionKind.Copilot,
                runs: [(Noon.AddMinutes(-10), Noon)])));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(JsonValueKind.Null, fixture.PushedRecord().GetProperty("runs").ValueKind);
    }

    /// <summary>
    /// A record carries the session's whole activity every time it goes, so the
    /// horizon must never clip a pending session. The case that got it wrong: a
    /// session with no recorded start, pending alone, measured from its own last
    /// activity — every run ending before that instant is clipped away, the record
    /// goes out with null lists, and because the replica keeps one record per
    /// session it overwrites one that carried intervals with "no record". The stub
    /// here answers only what survives the horizon it was asked for, the way the
    /// local source does, and every run ends before the session's last activity.
    /// </summary>
    [Fact]
    public async Task A_session_with_no_recorded_start_still_goes_out_with_its_whole_record()
    {
        var earlier = (Noon.AddHours(-3), Noon.AddHours(-2));
        var activity = new ClippingAgentActivitySource(AgentActivities.Local(
            id: "unstarted",
            runs: [earlier],
            waits: [(Noon.AddHours(-2), Noon.AddMinutes(-90))]));

        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "unstarted", startedAt: null, lastActivityAt: Noon)],
            agentActivity: activity);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal([DateTimeOffset.MinValue], activity.Asked);

        var record = fixture.PushedRecord();
        var run = Assert.Single(record.GetProperty("runs").EnumerateArray());
        Assert.Equal(earlier.Item1, run.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Single(record.GetProperty("waits").EnumerateArray());
    }

    /// <summary>
    /// The transcripts are read once per push, never once per batch or per record —
    /// the activity read is the expensive one — and from no later than the earliest
    /// recorded start among the sessions about to go, so no pending session's record
    /// is clipped on its way out.
    /// </summary>
    [Fact]
    public async Task The_activity_is_read_once_from_no_later_than_the_earliest_pending_start()
    {
        var activity = new StubAgentActivitySource();
        using var fixture = Fixture.Create(
            sessions:
            [
                AgentSessions.Local(id: "started", startedAt: Noon.AddHours(-3), lastActivityAt: Noon),
                AgentSessions.Local(id: "recent", startedAt: Noon.AddHours(-1), lastActivityAt: Noon.AddMinutes(1))
            ],
            agentActivity: activity);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var since = Assert.Single(activity.Asked);
        Assert.True(since <= Noon.AddHours(-3));
    }

    /// <summary>
    /// Nothing pending means nothing read. A device that is up to date runs this
    /// every five minutes, and parsing every transcript on the machine to attach
    /// activity to zero records would be the whole cost of the feature for nothing.
    /// </summary>
    [Fact]
    public async Task Nothing_pending_reads_no_activity()
    {
        var activity = new StubAgentActivitySource();
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(lastActivityAt: Noon.AddMinutes(-10))],
            state: Mine(Noon, null),
            agentActivity: activity);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Empty(activity.Asked);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>
    /// A record is cut to the cap from the front, so what travels is the newest
    /// stretch of a long session. The service refuses a longer list rather than
    /// trimming it — a refusal is recoverable and a silent trim is not — so the
    /// pusher has to cut, and it cuts the oldest because a reader's window covers
    /// the end of a record before its beginning.
    /// </summary>
    [Fact]
    public async Task A_long_record_is_cut_to_the_cap_keeping_the_newest_intervals()
    {
        var cap = SessionRecordLimits.IntervalsPerList;

        // Ascending minute-wide runs, one more than the cap, so the oldest is the
        // one that has to go and the newest is the one that has to stay.
        var runs = Enumerable.Range(0, cap + 1)
            .Select(index => (Noon.AddMinutes(-2 * (cap + 1 - index)), Noon.AddMinutes(-2 * (cap + 1 - index) + 1)))
            .ToArray();

        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "long")],
            agentActivity: new StubAgentActivitySource(AgentActivities.Local(id: "long", runs: runs)));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var travelled = fixture.PushedRecord().GetProperty("runs").EnumerateArray().ToList();

        Assert.Equal(cap, travelled.Count);
        Assert.Equal(runs[1].Item1, travelled[0].GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(runs[^1].Item2, travelled[^1].GetProperty("endedAt").GetDateTimeOffset());
    }

    /// <summary>
    /// A batch is bounded by weight as well as by count. Two hundred records is the
    /// count cap; four thousand intervals is the weight one, because a record can
    /// now carry a thousand of them and two hundred such records would be around
    /// 19 MB against the service's 1 MB body limit. The split lands before the
    /// record that would go over, and the watermark still advances per batch.
    /// </summary>
    [Fact]
    public async Task A_batch_is_flushed_before_the_record_that_would_exceed_the_interval_budget()
    {
        // Five sessions of a thousand intervals each — the most one record can carry.
        // Four fit the budget exactly; the fifth has to start a second batch.
        var sessions = Enumerable.Range(0, 5)
            .Select(index => AgentSessions.Local(id: $"heavy-{index}", lastActivityAt: Noon.AddMinutes(index)))
            .ToArray();

        var activity = sessions
            .Select(session => AgentActivities.Local(
                id: session.Id,
                runs: Stretches(SessionRecordLimits.IntervalsPerList),
                waits: Stretches(SessionRecordLimits.IntervalsPerList)))
            .ToArray();

        using var fixture = Fixture.Create(sessions: sessions, agentActivity: new StubAgentActivitySource(activity));

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Ok<SessionSyncSummary>>(result.Value);
        Assert.Equal(2, fixture.Handler.Requests.Count);
        Assert.Equal([4, 1], fixture.BatchSizes);
    }

    /// <summary>
    /// The count cap still applies on its own: two hundred light records are two
    /// hundred records, and the weight budget must not have replaced the count
    /// one.
    /// </summary>
    [Fact]
    public async Task Light_records_still_split_at_the_count_cap()
    {
        var sessions = Enumerable.Range(0, 201)
            .Select(index => AgentSessions.Local(id: $"light-{index}", lastActivityAt: Noon.AddSeconds(index)))
            .ToArray();

        using var fixture = Fixture.Create(sessions: sessions, agentActivity: new StubAgentActivitySource());

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal([200, 1], fixture.BatchSizes);
    }

    /// <summary>Disjoint minute-wide stretches ending at <see cref="Noon"/>, ascending,
    /// as many as asked for.</summary>
    private static (DateTimeOffset, DateTimeOffset)[] Stretches(int count) =>
        [.. Enumerable.Range(0, count).Select(index => (Noon.AddMinutes(-2 * (count - index)), Noon.AddMinutes(-2 * (count - index) + 1)))];

    // --- The watermark ---------------------------------------------------------

    /// <summary>Only what moved after the watermark is offered. Everything the
    /// replica already has would land on the document it already wrote, so
    /// re-sending is safe — but a device that re-sent its whole history every five
    /// minutes would be doing it on somebody's battery.</summary>
    [Fact]
    public async Task Only_sessions_newer_than_the_watermark_are_pushed()
    {
        using var fixture = Fixture.Create(
            sessions:
            [
                AgentSessions.Local(id: "old", lastActivityAt: Noon.AddMinutes(-10)),
                AgentSessions.Local(id: "new", lastActivityAt: Noon.AddMinutes(10))
            ],
            state: Mine(Noon, null));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("\"old\"", fixture.LastBody, StringComparison.Ordinal);
        Assert.Contains("\"new\"", fixture.LastBody, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the source is asked since the watermark rather than for its inventory. The
    /// inventory is the newest hundred per agent, and a push selecting from it ships
    /// at most a hundred per agent however many moved: the hundred-and-first session
    /// this machine ran since the last cycle would never leave it, and every other
    /// machine's count for this one would stop at the cap.
    /// </summary>
    [Fact]
    public async Task The_source_is_read_since_the_watermark_and_not_as_the_capped_inventory()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "new", lastActivityAt: Noon.AddMinutes(10))],
            state: Mine(Noon, null));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var query = Assert.Single(fixture.Source.Queries);
        Assert.False(query.IsNewest);
        Assert.Equal(Noon, query.Horizon);
    }

    /// <summary>
    /// The watermark advances to the last stamp that was accepted and never to
    /// "now". A session that takes a turn while a batch is in flight carries a
    /// stamp between the two, and a watermark set to now would step over it — the
    /// far side would keep showing the session as it was before that turn, with
    /// nothing failing to say so.
    /// </summary>
    [Fact]
    public async Task The_watermark_advances_to_what_was_accepted_and_not_to_now()
    {
        var newest = Noon.AddMinutes(5);

        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(lastActivityAt: newest)]);

        // Well past every stamp in the batch, so a watermark taken from the clock
        // would be visibly different from one taken from the records.
        fixture.Clock.Advance(TimeSpan.FromHours(1));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(newest, fixture.State.Current.PushWatermark);
    }

    /// <summary>
    /// A batch the service refused leaves the watermark where it was. Advancing it
    /// on a failure is how a record is lost for good: it would never be selected
    /// again, and nothing about that shows up anywhere.
    /// </summary>
    [Fact]
    public async Task A_refused_batch_does_not_advance_the_watermark()
    {
        using var fixture = Fixture.Create(
            state: Mine(DateTimeOffset.MinValue, null),
            sessions: [AgentSessions.Local()],
            respond: (_, _) => StubHttpMessageHandler.Problem(
                HttpStatusCode.BadRequest, SyncErrorCodes.SessionInvalid, "No."));

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var error = Assert.IsType<Error>(result.Value);
        Assert.Equal(SyncErrorCodes.SessionInvalid, error.Code);
        Assert.Equal(DateTimeOffset.MinValue, fixture.State.Current.PushWatermark);
        Assert.Empty(fixture.State.Saved);
    }

    // --- The pull --------------------------------------------------------------

    /// <summary>
    /// This device's own records travel the feed like everybody else's, and they are
    /// kept: once the assistant has cleaned a transcript away, the record is all that
    /// is left of the session. The composite sources give way to the local reading
    /// while there is one. Only the other machines' records count as applied, which
    /// is what the summary tells a person arrived.
    /// </summary>
    [Fact]
    public async Task The_device_keeps_its_own_records_and_counts_only_theirs()
    {
        using var fixture = Fixture.Create(respond: (request, _) => request.Method == HttpMethod.Get
            ? Page(Entry(ThisDevice, "mine") + "," + Entry(OtherDevice, "theirs"), "cursor-1", hasMore: false)
            : StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}"""));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<SessionSyncSummary>>(result.Value).Value;
        Assert.Equal(2, summary.Pulled);
        Assert.Equal(1, summary.Applied);

        var kept = Assert.Single(fixture.Replica.Saved);
        Assert.Equal(["mine", "theirs"], kept.Select(entry => entry.Record.SessionId));
    }

    /// <summary>
    /// A device that dropped its own records before it kept them has had its cursor
    /// carried past every one of them, so the first pull after the change reads the
    /// feed from its start — once, and remembered before the first page.
    /// </summary>
    [Fact]
    public async Task The_first_pull_that_keeps_own_records_reads_the_feed_from_its_start()
    {
        using var fixture = Fixture.Create(
            state: new SessionSyncState(DateTimeOffset.MinValue, "cursor-old", ThisOwner, ThisDevice),
            respond: (request, _) => request.Method == HttpMethod.Get
                ? Page(Entry(ThisDevice, "mine"), "cursor-1", hasMore: false)
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}"""));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Ok<SessionSyncSummary>>(result.Value);
        Assert.DoesNotContain("since=", fixture.Queries[0], StringComparison.Ordinal);
        Assert.Null(fixture.State.Saved[0].PullCursor);
        Assert.True(fixture.State.Saved[0].KeepsOwnRecords);
        Assert.True(fixture.State.Current.KeepsOwnRecords);
    }

    /// <summary>
    /// The loop stops on <c>HasMore</c> and never on a page smaller than it asked
    /// for. The contract says a page size is a hint to the store rather than a
    /// promise, so a short page says nothing at all about what is behind it — and a
    /// device that read one as the end would stop, save the cursor, and only get
    /// the rest five minutes later. Twice, and it would never catch up.
    /// </summary>
    [Fact]
    public async Task The_pull_keeps_going_while_hasMore_even_on_a_short_page()
    {
        using var fixture = Fixture.Create(state: Mine(DateTimeOffset.MinValue, null), respond: (request, index) =>
        {
            if (request.Method != HttpMethod.Get)
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""");
            }

            return index switch
            {
                // One record where a hundred were asked for, and more behind it.
                0 => Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: true),
                // No records at all, and still more behind it: the feed's position
                // advances whether or not a page had anything in it.
                1 => Page(string.Empty, "cursor-2", hasMore: true),
                _ => Page(Entry(OtherDevice, "two"), "cursor-3", hasMore: false)
            };
        });

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<SessionSyncSummary>>(result.Value).Value;
        Assert.Equal(2, summary.Pulled);
        Assert.Equal(3, fixture.Handler.Requests.Count);

        // Saved once the feed says it is done, at the last page's cursor: the pages
        // are kept together and the cursor goes with them — see the next test.
        Assert.Equal(["cursor-3"], fixture.State.Saved.Select(state => state.PullCursor));
    }

    /// <summary>
    /// A pull of several pages writes the held records once and then the cursor that
    /// covers them, in that order. Once, because each write is the whole history and
    /// a fresh device's first pull is many pages; in that order, because a cursor
    /// saved ahead of its records is a crash away from losing them for good — the
    /// feed will not send them again. A crash between the two re-reads from the last
    /// cursor, and a re-read record lands where it already is.
    /// </summary>
    [Fact]
    public async Task A_pull_of_several_pages_keeps_them_in_one_write_and_then_saves_the_cursor()
    {
        using var fixture = Fixture.Create(state: Mine(DateTimeOffset.MinValue, null), respond: (_, index) => index switch
        {
            0 => Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: true),
            1 => Page(Entry(OtherDevice, "two"), "cursor-2", hasMore: true),
            _ => Page(Entry(OtherDevice, "three"), "cursor-3", hasMore: false)
        });

        var order = new List<string>();
        fixture.Replica.Changed += () => order.Add("records");
        fixture.State.Changed += () => order.Add($"cursor {fixture.State.Current.PullCursor}");

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<SessionSyncSummary>>(result.Value).Value;
        Assert.Equal(3, summary.Applied);
        Assert.Equal(["one", "two", "three"], Assert.Single(fixture.Replica.Saved).Select(entry => entry.Record.SessionId));
        Assert.Equal(["records", "cursor cursor-3"], order);
    }

    /// <summary>
    /// A pull that fails part way keeps what it read before the failure, and then
    /// the cursor that covers it, so the next pull resumes after those pages rather
    /// than reading them again.
    /// </summary>
    [Fact]
    public async Task A_pull_that_fails_part_way_keeps_what_it_read_and_then_its_cursor()
    {
        using var fixture = Fixture.Create(state: Mine(DateTimeOffset.MinValue, null), respond: (_, index) => index == 0
            ? Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: true)
            : StubHttpMessageHandler.Problem(HttpStatusCode.ServiceUnavailable, "unavailable", "Try later."));

        var order = new List<string>();
        fixture.Replica.Changed += () => order.Add("records");
        fixture.State.Changed += () => order.Add($"cursor {fixture.State.Current.PullCursor}");

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Error>(result.Value);
        Assert.Equal(["one"], Assert.Single(fixture.Replica.Saved).Select(entry => entry.Record.SessionId));
        Assert.Equal(["records", "cursor cursor-1"], order);
    }

    /// <summary>
    /// A pull cancelled part way — the app closing mid-cycle — keeps what it read
    /// before it stopped, on the same terms as a failure: the records, then their
    /// cursor, and the cancellation still reaches the caller.
    /// </summary>
    [Fact]
    public async Task A_cancelled_pull_keeps_what_it_read_and_then_its_cursor()
    {
        using var cancellation = new CancellationTokenSource();
        using var fixture = Fixture.Create(state: Mine(DateTimeOffset.MinValue, null), respond: (_, index) =>
        {
            if (index == 0) return Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: true);

            cancellation.Cancel();

            throw new TaskCanceledException();
        });

        var order = new List<string>();
        fixture.Replica.Changed += () => order.Add("records");
        fixture.State.Changed += () => order.Add($"cursor {fixture.State.Current.PullCursor}");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Session.PullAsync(cancellation.Token));

        Assert.Equal(["one"], Assert.Single(fixture.Replica.Saved).Select(entry => entry.Record.SessionId));
        Assert.Equal(["records", "cursor cursor-1"], order);
    }

    /// <summary>
    /// A cursor the store no longer resumes from is recovered from once, by
    /// forgetting it and reading the feed from the beginning — which is what a
    /// freshly paired device does anyway. Forgotten on disk before the retry, so a
    /// run that dies in between does not send it again either.
    /// </summary>
    [Fact]
    public async Task An_expired_cursor_is_forgotten_and_the_feed_is_read_from_the_beginning()
    {
        using var fixture = Fixture.Create(
            state: Mine(DateTimeOffset.MinValue, "v1.stale"),
            respond: (request, index) => index == 0
                ? StubHttpMessageHandler.Problem(
                    HttpStatusCode.BadRequest, SyncErrorCodes.SyncCursorExpired, "Start again.")
                : Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: false));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<SessionSyncSummary>>(result.Value).Value;
        Assert.Equal(1, summary.Pulled);
        Assert.Null(fixture.State.Saved[0].PullCursor);

        // On disk before the retry, so a run that dies in between does not send it
        // again either - and the retry itself carries no cursor at all.
        Assert.Contains("since=", fixture.Queries[0], StringComparison.Ordinal);
        Assert.DoesNotContain("since=", fixture.Queries[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// A correctly-signed cursor for another owner's feed is the one event
    /// .devbook/arc42/adr/0005 §Consequences asks to be loud about, so it is not on the
    /// list of things this device quietly starts over from.
    /// </summary>
    [Fact]
    public async Task A_cursor_belonging_to_somebody_else_is_not_recovered_from()
    {
        using var fixture = Fixture.Create(
            state: Mine(DateTimeOffset.MinValue, "v1.theirs"),
            respond: (_, _) => StubHttpMessageHandler.Problem(
                HttpStatusCode.Forbidden, SyncErrorCodes.SyncCursorNotYours, "Not yours."));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var error = Assert.IsType<Error>(result.Value);
        Assert.Equal(SyncErrorCodes.SyncCursorNotYours, error.Code);
        Assert.Single(fixture.Handler.Requests);
    }

    /// <summary>A push that fails stops the exchange rather than being followed by
    /// a pull: the failure is almost always the service being unreachable, and a
    /// second call to say the same thing is a second thing for a person to
    /// read.</summary>
    [Fact]
    public async Task A_failed_push_stops_the_exchange()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local()],
            respond: (_, _) => throw new HttpRequestException("No route to host."));

        var result = await fixture.Session.SyncAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Error>(result.Value);
        Assert.Single(fixture.Handler.Requests);
    }

    // --- Whose progress this is -----------------------------------------------

    /// <summary>
    /// The symptom that found the whole thing: a device that had forgotten its
    /// credential and registered again kept the old owner's watermark, pushed only
    /// sessions newer than it, and the second machine to pair in saw none of the
    /// first one's. Progress recorded for another owner is started over.
    /// </summary>
    [Fact]
    public async Task Progress_recorded_for_another_owner_is_started_over()
    {
        using var fixture = Fixture.Create(
            sessions:
            [
                AgentSessions.Local(id: "old", lastActivityAt: Noon.AddMinutes(-10)),
                AgentSessions.Local(id: "new", lastActivityAt: Noon.AddMinutes(10))
            ],
            state: new SessionSyncState(Noon, "the-old-owners-cursor", AnotherOwner, ThisDevice));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"old\"", fixture.LastBody, StringComparison.Ordinal);
        Assert.Contains("\"new\"", fixture.LastBody, StringComparison.Ordinal);
        Assert.Equal(ThisOwner, fixture.State.Current.OwnerId);
        Assert.Equal(ThisDevice, fixture.State.Current.DeviceId);
        Assert.Null(fixture.State.Current.PullCursor);
    }

    /// <summary>A state from before the identity was recorded is started over too,
    /// and stamped, so it happens once.</summary>
    [Fact]
    public async Task Progress_with_no_recorded_identity_is_started_over_and_stamped()
    {
        using var fixture = Fixture.Create(
            sessions: [AgentSessions.Local(id: "old", lastActivityAt: Noon.AddMinutes(-10))],
            state: new SessionSyncState(Noon, null));

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"old\"", fixture.LastBody, StringComparison.Ordinal);
        Assert.Equal(ThisOwner, fixture.State.Current.OwnerId);
    }

    // --- What the log says moved -----------------------------------------------

    /// <summary>
    /// A sent record is named in the log by the local session's title. The
    /// record on the wire carries no title — the whitelist leaves it behind on
    /// purpose — but the log is this machine's and the title never leaves it.
    /// </summary>
    [Fact]
    public async Task A_pushed_session_is_recorded_as_sent_under_its_local_title()
    {
        var activity = new SyncActivityLog();
        using var fixture = Fixture.Create(sessions: [AgentSessions.Local(title: "Fix the pairing dialog")], activity: activity);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(activity.Snapshot());
        Assert.Equal(SyncDirection.Sent, entry.Direction);
        Assert.Equal(SyncItemKind.Session, entry.Kind);
        Assert.Equal("session-1", entry.Id);
        Assert.Equal("Fix the pairing dialog", entry.Title);
    }

    /// <summary>What arrives is named by where it ran, since that is all the
    /// record says and the thing a person wants to know about a session that is
    /// not theirs — and the device's own echo, which is dropped, is not listed
    /// as received either.</summary>
    [Fact]
    public async Task A_pulled_session_is_recorded_as_received_by_machine_and_the_echo_is_not()
    {
        var activity = new SyncActivityLog();
        using var fixture = Fixture.Create(
            respond: (request, _) => request.Method == HttpMethod.Get
                ? Page(Entry(ThisDevice, "mine") + "," + Entry(OtherDevice, "theirs"), "cursor-1", hasMore: false)
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}"""),
            activity: activity);

        await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(activity.Snapshot());
        Assert.Equal(SyncDirection.Received, entry.Direction);
        Assert.Equal(SyncItemKind.Session, entry.Kind);
        Assert.Equal("theirs", entry.Id);
        Assert.Equal("claude session on Laptop · backlog on main", entry.Title);
    }

    /// <summary>
    /// The log names what a pull received once the pull has kept it, and in the order
    /// the pages brought it: the pages are held and written together, so the entries
    /// wait for that write rather than going out page by page.
    /// </summary>
    [Fact]
    public async Task A_pull_of_several_pages_logs_what_it_received_in_page_order()
    {
        var activity = new SyncActivityLog();
        using var fixture = Fixture.Create(
            state: Mine(DateTimeOffset.MinValue, null),
            respond: (_, index) => index switch
            {
                0 => Page(Entry(OtherDevice, "one") + "," + Entry(ThisDevice, "mine"), "cursor-1", hasMore: true),
                1 => Page(Entry(OtherDevice, "two"), "cursor-2", hasMore: true),
                _ => Page(Entry(OtherDevice, "three"), "cursor-3", hasMore: false)
            },
            activity: activity);

        await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["three", "two", "one"], activity.Snapshot().Select(entry => entry.Id));
        Assert.All(activity.Snapshot(), entry => Assert.Equal(SyncDirection.Received, entry.Direction));
    }

    /// <summary>
    /// A pull whose records could not be kept — the disk full, the file locked — lists
    /// nothing as received. Nothing was: the cursor stays where it was, and the next
    /// pull receives the same records again, so entries logged this time would stand
    /// beside the next pull's as duplicates of sessions this device never held.
    /// </summary>
    [Fact]
    public async Task A_pull_whose_records_cannot_be_kept_logs_nothing_as_received()
    {
        var activity = new SyncActivityLog();
        using var fixture = Fixture.Create(
            state: Mine(DateTimeOffset.MinValue, null),
            respond: (_, index) => index == 0
                ? Page(Entry(OtherDevice, "one"), "cursor-1", hasMore: true)
                : Page(Entry(OtherDevice, "two"), "cursor-2", hasMore: false),
            activity: activity);

        fixture.Replica.Changed += () => throw new IOException("There is not enough space on the disk.");

        await Assert.ThrowsAsync<IOException>(() => fixture.Session.PullAsync(TestContext.Current.CancellationToken));

        Assert.Empty(activity.Snapshot());
        Assert.Empty(fixture.State.Saved);
    }

    /// <summary>The footer redraws on every <c>Changed</c>, so a push batch is
    /// recorded as one change to the log, however many sessions it carried.</summary>
    [Fact]
    public async Task A_pushed_batch_is_recorded_with_one_change_to_the_log()
    {
        var activity = new SyncActivityLog();
        var raised = 0;
        activity.Changed += () => raised++;

        using var fixture = Fixture.Create(
            sessions:
            [
                AgentSessions.Local(id: "one", title: "First"),
                AgentSessions.Local(id: "two", title: "Second"),
                AgentSessions.Local(id: "three", title: "Third"),
            ],
            activity: activity);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal([3], fixture.BatchSizes);
        Assert.Equal(1, raised);
        Assert.Equal(3, activity.Count);
    }

    /// <summary>And a pull as one, however many pages it read: the received entries
    /// wait for the pull's one write, so a first pull of a year of records is one redraw.</summary>
    [Fact]
    public async Task A_pull_is_recorded_with_one_change_to_the_log()
    {
        var activity = new SyncActivityLog();
        var raised = 0;
        activity.Changed += () => raised++;

        using var fixture = Fixture.Create(
            respond: (request, index) => request.Method != HttpMethod.Get
                ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""")
                : index == 0
                    ? Page(Entry(OtherDevice, "a") + "," + Entry(OtherDevice, "b"), "cursor-1", hasMore: true)
                    : Page(Entry(OtherDevice, "c") + "," + Entry(OtherDevice, "d") + "," + Entry(OtherDevice, "e"), "cursor-2", hasMore: false),
            activity: activity);

        await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, raised);
        Assert.Equal(["e", "d", "c", "b", "a"], activity.Snapshot().Select(entry => entry.Id).ToArray());
    }

    // --- Fixture ---------------------------------------------------------------

    /// <summary>The JSON the service would send for one entry, serialized from the
    /// real contract rather than hand-written. A hand-written fixture drifts from
    /// the type it is standing in for, and the drift shows up as a test that goes
    /// on passing against a field the product no longer reads.</summary>
    private static string Entry(Guid machine, string id) =>
        JsonSerializer.Serialize(SessionRecords.Entry(machine, sessionId: id), Wire);

    private static HttpResponseMessage Page(string entries, string since, bool hasMore) =>
        StubHttpMessageHandler.Json(
            HttpStatusCode.OK,
            "{\"sessions\":[" + entries + "],\"since\":\"" + since + "\",\"hasMore\":"
            + (hasMore ? "true" : "false") + "}");

    /// <summary>What <c>PostAsJsonAsync</c> and <c>ReadFromJsonAsync</c> use when
    /// nobody says otherwise, so a fixture is serialized by the same rules the
    /// client reads it by.</summary>
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private sealed class Fixture : IDisposable
    {
        private readonly HttpClient _http;
        private readonly List<string> _bodies;

        private Fixture(
            HttpClient http,
            StubHttpMessageHandler handler,
            SessionSyncSession session,
            InMemorySessionSyncStateStore state,
            InMemoryReplicatedSessionStore replica,
            FakeTimeProvider clock,
            StubSessionSource source,
            List<string> bodies,
            List<string> queries)
        {
            _http = http;
            _bodies = bodies;

            Handler = handler;
            Session = session;
            State = state;
            Replica = replica;
            Clock = clock;
            Source = source;
            Queries = queries;
        }

        /// <summary>The query string of every request, in order. Captured here
        /// rather than read off the recorded request, which keeps only the
        /// path.</summary>
        public List<string> Queries { get; }

        public StubHttpMessageHandler Handler { get; }

        public SessionSyncSession Session { get; }

        public InMemorySessionSyncStateStore State { get; }

        public InMemoryReplicatedSessionStore Replica { get; }

        public FakeTimeProvider Clock { get; }

        /// <summary>The local session source, so a test can read which query the
        /// push asked it.</summary>
        public StubSessionSource Source { get; }

        public string LastBody => _bodies.Count == 0 ? string.Empty : _bodies[^1];

        /// <summary>How many records each push body carried, in order — the shape
        /// of the batching, read off the bytes that went out.</summary>
        public List<int> BatchSizes =>
        [
            .. _bodies.Select(body =>
            {
                using var document = JsonDocument.Parse(body);
                return document.RootElement.GetProperty("sessions").GetArrayLength();
            })
        ];

        public static Fixture Create(
            AgentSession[]? sessions = null,
            Dictionary<string, string>? aliases = null,
            SessionSyncState? state = null,
            Func<HttpRequestMessage, int, HttpResponseMessage>? respond = null,
            SyncActivityLog? activity = null,
            IAgentActivitySource? agentActivity = null)
        {
            var bodies = new List<string>();
            var queries = new List<string>();

            var handler = new StubHttpMessageHandler((request, index) =>
            {
                queries.Add(request.RequestUri?.Query ?? string.Empty);

                if (request.Content is not null)
                {
                    bodies.Add(request.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult());
                }

                if (respond is not null) return respond(request, index);

                return request.Method == HttpMethod.Post
                    ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":1}""")
                    : Page(string.Empty, "cursor-1", hasMore: false);
            });

            var http = new HttpClient(handler) { BaseAddress = new Uri("https://sync.test") };
            var stateStore = new InMemorySessionSyncStateStore(state);
            var replica = new InMemoryReplicatedSessionStore();
            var clock = new FakeTimeProvider(Noon);

            // A paired device, because the pull drops its own echo on the device id
            // the credential carries and an unpaired one would keep everything.
            var credentials = new InMemoryDeviceCredentialStore(new DeviceCredential(
                Guid.Parse("11111111-1111-1111-1111-111111111111"),
                ThisDevice,
                "Workshop PC",
                "a-registration-credential"));

            var source = new StubSessionSource(sessions ?? []);

            var session = new SessionSyncSession(
                new SessionSyncClient(http),
                source,
                new StubSessionRepositoryAliases(aliases),
                stateStore,
                replica,
                credentials,
                clock,
                activity,
                agentActivity);

            return new Fixture(http, handler, session, stateStore, replica, clock, source, bodies, queries);
        }

        /// <summary>The single record in the last push body. Every test using it
        /// pushes exactly one session, so a second would be a test asserting
        /// something it did not mean to.</summary>
        public JsonElement PushedRecord()
        {
            using var document = JsonDocument.Parse(LastBody);

            return document.RootElement.GetProperty("sessions")[0].Clone();
        }

        public void Dispose() => _http.Dispose();
    }
}
