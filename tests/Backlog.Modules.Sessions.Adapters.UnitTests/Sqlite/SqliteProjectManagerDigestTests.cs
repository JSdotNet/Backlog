using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.Adapters.Sqlite;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Sessions.Adapters.UnitTests.Sqlite;

/// <summary>
/// The project managers' digest in <c>backlog.db</c> (local ADR 0080 §2–§3): each answer and each
/// delegated gate decision, read back per repository — whatever its case — and per UTC day,
/// oldest first, surviving a fresh store over the same file.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteProjectManagerDigestTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-pm-digest");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }

    private SqliteProjectManagerDigest Store() => new(_temp.Path);

    [Fact]
    public async Task Each_answer_and_gate_decision_is_read_back_per_repository_and_day()
    {
        var decided = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.GateDecision, Noon.AddMinutes(5), "personal-validation of run run-1", "approve, under your queue approval", "The plan's criteria hold.");
        var answered = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon, "Which database should the cache use?", "Postgres", null);
        var elsewhere = Entry("JSdotNet/Other", ProjectManagerDigestKind.Answer, Noon, "Another question", "Yes", null);
        var yesterday = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddDays(-1), "An older question", "No", null);

        foreach (var entry in new[] { decided, answered, elsewhere, yesterday }) await Store().AppendAsync(entry, Ct);

        var backlog = await Store().ListAsync("jsdotnet/backlog", Today, Ct);
        Assert.Equal([answered, decided], backlog);

        var every = await Store().ListAsync(null, Today, Ct);
        Assert.Equal(3, every.Count);
        Assert.Equal([yesterday], await Store().ListAsync("JSdotNet/Backlog", Today.AddDays(-1), Ct));
    }

    [Fact]
    public async Task An_entry_recorded_twice_is_kept_once()
    {
        var entry = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon, "Which database?", "SQLite", null);

        await Store().AppendAsync(entry, Ct);
        await Store().AppendAsync(entry, Ct);

        Assert.Single(await Store().ListAsync("JSdotNet/Backlog", Today, Ct));
    }

    [Fact]
    public void A_line_reads_what_was_decided_and_what_settled_it()
    {
        var entry = Entry("JSdotNet/Backlog", ProjectManagerDigestKind.GateDecision, Noon, "personal-validation of run run-1", "approve, under your queue approval", "Criteria hold.");

        Assert.Equal("12:00 Decided personal-validation of run run-1: approve, under your queue approval — Criteria hold.", ProjectManagers.Line(entry));
    }

    private static ProjectManagerDigestEntry Entry(string repository, ProjectManagerDigestKind kind, DateTimeOffset at, string subject, string decision, string? note) =>
        new(Guid.NewGuid(), repository, kind, at, subject, decision, note);
}
