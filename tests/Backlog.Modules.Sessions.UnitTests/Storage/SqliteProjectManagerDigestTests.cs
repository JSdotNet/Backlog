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
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Sessions.UnitTests.Storage;

/// <summary>
/// The project managers' digest in <c>backlog.db</c> (local ADR 0094 §16 and §17): every kind its tick
/// records, read back per repository — whatever its case — and per the person's local day, oldest
/// first, a verdict with its pull request, head commit and merge order, surviving a fresh store
/// over the same file.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteProjectManagerDigestTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);

    // Two hours ahead of UTC all year: its day starts at 22:00 UTC the evening before.
    private static readonly TimeZoneInfo Athens = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-pm-digest");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }

    private SqliteProjectManagerDigest Store() => new(_temp.Path);

    private Task<IReadOnlyList<ProjectManagerDigestEntry>> DayAsync(string? repository, DateOnly day, TimeZoneInfo? zone = null)
    {
        var (from, until) = ProjectManagers.DayBounds(day, zone ?? TimeZoneInfo.Utc);

        return Store().ListAsync(repository, from, until, Ct);
    }

    [Fact]
    public async Task Each_answer_and_gate_decision_is_read_back_per_repository_and_day()
    {
        var decided = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.GateDecision, Noon.AddMinutes(5), "personal-validation of run run-1", "approve, under your queue approval", "The plan's criteria hold.");
        var answered = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon, "Which database should the cache use?", "Postgres", null);
        var elsewhere = Entry("JSdotNet/Other", ProjectManagerDigestKind.Answer, Noon, "Another question", "Yes", null);
        var yesterday = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddDays(-1), "An older question", "No", null);

        foreach (var entry in new[] { decided, answered, elsewhere, yesterday }) await Store().AppendAsync(entry, Ct);

        Assert.Equal([answered, decided], await DayAsync("jsdotnet/backlog", Today));
        Assert.Equal(3, (await DayAsync(null, Today)).Count);
        Assert.Equal([yesterday], await DayAsync("JSdotNet/Backlog", Today.AddDays(-1)));
    }

    /// <summary>A row recorded under one spelling of the repository is read back under any other,
    /// as the project manager's grant matches the repository (local ADR 0094 §16), and keeps the
    /// spelling it was written in.</summary>
    [Fact]
    public async Task A_repository_written_in_one_case_is_read_back_in_any_other()
    {
        var lower = Entry("jsdotnet/backlog", ProjectManagerDigestKind.Answer, Noon, "Which folder?", "plugins/", null);
        var upper = Entry("JSDOTNET/BACKLOG", ProjectManagerDigestKind.Steer, Noon.AddMinutes(1), "session-1", "Keep going.", null);

        foreach (var entry in new[] { lower, upper }) await Store().AppendAsync(entry, Ct);

        Assert.Equal([lower, upper], await DayAsync("JSdotNet/Backlog", Today));
        Assert.Equal([lower, upper], await DayAsync("  JSDOTNET/backlog ", Today));
        Assert.Empty(await DayAsync("JSdotNet/Backlog2", Today));
    }

    /// <summary>Every kind the tick records comes back as written; a verdict keeps its pull
    /// request, head commit and merge order.</summary>
    [Fact]
    public async Task Every_kind_reads_back_and_a_verdict_keeps_its_pull_request_head_and_merge_order()
    {
        var steer = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Steer, Noon, "session-1", "The plan says SQLite.", "plan entry 4");
        var passed = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.GatePassed, Noon.AddMinutes(1), "run-1:pv", "a protected path is touched", null);
        var followed = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.FollowUp, Noon.AddMinutes(2), "run-2", "Split the entry in two", null);
        var verdict = new ProjectManagerDigestEntry(
            Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Verdict, Noon.AddMinutes(3), "#12@abc1234", "ready", "fits entry 4",
            PullRequest: 12, Head: "abc1234def", MergeOrder: [12, 9, 14]);

        foreach (var entry in new[] { steer, passed, followed, verdict }) await Store().AppendAsync(entry, Ct);

        var read = await DayAsync("JSdotNet/Backlog", Today);

        Assert.Equal(
            [ProjectManagerDigestKind.Steer, ProjectManagerDigestKind.GatePassed, ProjectManagerDigestKind.FollowUp, ProjectManagerDigestKind.Verdict],
            read.Select(entry => entry.Kind));
        Assert.Equal(steer, read[0]);
        Assert.Equal(passed, read[1]);
        Assert.Null(read[0].PullRequest);
        Assert.Null(read[0].MergeOrder);

        var kept = read[3];
        Assert.Equal(12, kept.PullRequest);
        Assert.Equal("abc1234def", kept.Head);
        Assert.Equal([12, 9, 14], kept.MergeOrder!);
        Assert.Equal([12, 9, 14], ProjectManagers.LastMergeOrder(read)!);
    }

    /// <summary>A day is the person's local day: in a zone two hours ahead, a line at 22:30 UTC
    /// falls on the next day, and one at 21:30 UTC on the day it reads in UTC.</summary>
    [Fact]
    public async Task A_day_is_read_in_local_time_not_UTC()
    {
        var lateUtc = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, new DateTimeOffset(2026, 12, 14, 22, 30, 0, TimeSpan.Zero), "After local midnight", "Yes", null);
        var beforeLocalMidnight = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, new DateTimeOffset(2026, 12, 14, 21, 30, 0, TimeSpan.Zero), "Before local midnight", "No", null);

        await Store().AppendAsync(lateUtc, Ct);
        await Store().AppendAsync(beforeLocalMidnight, Ct);

        Assert.Equal([lateUtc], await DayAsync("JSdotNet/Backlog", Today, Athens));
        Assert.Equal([beforeLocalMidnight], await DayAsync("JSdotNet/Backlog", Today.AddDays(-1), Athens));
        Assert.Equal([beforeLocalMidnight, lateUtc], await DayAsync("JSdotNet/Backlog", Today.AddDays(-1)));
    }

    [Fact]
    public async Task An_entry_recorded_twice_is_kept_once()
    {
        var entry = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon, "Which database?", "SQLite", null);

        await Store().AppendAsync(entry, Ct);
        await Store().AppendAsync(entry, Ct);

        Assert.Single(await DayAsync("JSdotNet/Backlog", Today));
    }

    /// <summary>A file a build before the verdict's columns set up gains them on the next open,
    /// and its rows read back with none.</summary>
    [Fact]
    public async Task A_digest_written_before_the_verdict_columns_gains_them_and_keeps_its_rows()
    {
        var path = Store().DatabasePath;

        await using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                CREATE TABLE project_manager_digest (
                    id TEXT PRIMARY KEY NOT NULL, repository TEXT NOT NULL COLLATE NOCASE, day TEXT NOT NULL, kind TEXT NOT NULL,
                    at TEXT NOT NULL, subject TEXT NOT NULL, decision TEXT NOT NULL, note TEXT NULL);
                INSERT INTO project_manager_digest VALUES ('5f0c8a0e-1c43-4b8e-9d1e-1f2a3b4c5d6e', 'JSdotNet/Backlog', '2026-12-15', 'answer',
                    '2026-12-15T12:00:00.0000000+00:00', 'Which database?', 'SQLite', NULL);
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        SqliteConnection.ClearAllPools();

        var old = Assert.Single(await DayAsync("JSdotNet/Backlog", Today));
        Assert.Equal(ProjectManagerDigestKind.Answer, old.Kind);
        Assert.Null(old.MergeOrder);
    }

    [Fact]
    public void A_line_reads_what_was_decided_and_what_settled_it()
    {
        var entry = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.GateDecision, Noon, "personal-validation of run run-1", "approve, under your queue approval", "Criteria hold.");

        Assert.Equal("12:00 Decided personal-validation of run run-1: approve, under your queue approval — Criteria hold.", ProjectManagers.Line(entry, TimeZoneInfo.Utc));
        Assert.Equal("14:00 Decided personal-validation of run run-1: approve, under your queue approval — Criteria hold.", ProjectManagers.Line(entry, Athens));
    }

    [Fact]
    public void Each_kind_reads_as_what_it_did()
    {
        var verdict = new ProjectManagerDigestEntry(
            Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Verdict, Noon, "#12@abc1234", "ready", null,
            PullRequest: 12, Head: "abc1234def", MergeOrder: [12, 9]);

        Assert.Equal("12:00 Verdict on #12 at abc1234: ready; merge order #12, #9", ProjectManagers.Line(verdict, TimeZoneInfo.Utc));
        Assert.Equal("12:00 Steered s-1: Look at entry 4", ProjectManagers.Line(Entry("r/x", ProjectManagerDigestKind.Steer, Noon, "s-1", "Look at entry 4", null), TimeZoneInfo.Utc));
        Assert.Equal("12:00 Passed run-1:pv to you: checks red", ProjectManagers.Line(Entry("r/x", ProjectManagerDigestKind.GatePassed, Noon, "run-1:pv", "checks red", null), TimeZoneInfo.Utc));
        Assert.Equal("12:00 Followed up run-2: Retry as is", ProjectManagers.Line(Entry("r/x", ProjectManagerDigestKind.FollowUp, Noon, "run-2", "Retry as is", null), TimeZoneInfo.Utc));
    }

    private static ProjectManagerDigestEntry Entry(string repository, ProjectManagerDigestKind kind, DateTimeOffset at, string subject, string decision, string? note) =>
        new(Guid.NewGuid(), repository, kind, at, subject, decision, note);
}
