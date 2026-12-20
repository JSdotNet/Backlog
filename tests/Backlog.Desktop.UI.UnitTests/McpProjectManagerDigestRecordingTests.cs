using System.Text.Json;

using Backlog.Desktop.UI.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Results;

using ModelContextProtocol.Protocol;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What the digest records of a project manager's calls (local ADR 0094 §16 and §17): an answer by the
/// question it answered and the labels it picked, read before the call; a gate decision by its
/// gate, run and decision, delegated; nothing for any other tool; and a digest that cannot be
/// written never fails the call.
/// </summary>
public sealed class McpProjectManagerDigestRecordingTests
{
    private const string Mine = "JSdotNet/Backlog";
    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answer_is_recorded_by_its_question_and_the_labels_picked()
    {
        var held = new HeldQuestion(
            Guid.NewGuid(), "session-1", "Database", "Which database should the cache use?", "Which database?", Noon, Noon.AddMinutes(5),
            new AnswerSpec([new AnswerChoice("option-1", "SQLite"), new AnswerChoice("option-2", "Postgres")]),
            new NotificationSource("sessions", "q"), new NotificationSubject("sessions", "session", "session-1"), null);

        var entry = await McpProjectManagerDigestRecording.PrepareAsync(
            Mine, "answer_question", Args(("notificationId", held.Id.ToString()), ("choiceIds", new[] { "option-2" }), ("note", "The plan names Postgres.")),
            new ListedHeld([held]), null, Noon, Ct);

        Assert.Equal(
            new ProjectManagerDigestEntry(entry!.Id, Mine, ProjectManagerDigestKind.Answer, Noon, "Which database should the cache use?", "Postgres", "The plan names Postgres."),
            entry);
    }

    /// <summary>The line that settled an answer travels as <c>settledBy</c>, which the session never
    /// sees: the digest keeps it in place of the note, and the note where none is given.</summary>
    [Fact]
    public async Task An_answer_keeps_the_line_that_settled_it_over_its_note()
    {
        var id = Guid.NewGuid();

        var settled = await McpProjectManagerDigestRecording.PrepareAsync(
            Mine, "answer_question", Args(("notificationId", id.ToString()), ("text", "Use SQLite"), ("note", "For now"), ("settledBy", "plan entry 4: 'SQLite only'")),
            null, null, Noon, Ct);

        Assert.Equal("plan entry 4: 'SQLite only'", settled!.Note);
        Assert.Equal("Use SQLite", settled.Decision);
    }

    [Fact]
    public async Task A_gate_decision_is_recorded_as_delegated()
    {
        var entry = await McpProjectManagerDigestRecording.PrepareAsync(
            Mine, "decide_gate", Args(("runId", "run-1"), ("gate", "personal-validation"), ("decision", "approve")), null, null, Noon, Ct);

        Assert.Equal(ProjectManagerDigestKind.GateDecision, entry!.Kind);
        Assert.Equal("personal-validation of run run-1", entry.Subject);
        Assert.Equal("approve, under your queue approval", entry.Decision);
    }

    /// <summary><c>decide_gate</c> answers a gate the person already decided with the person's
    /// answer: the digest keeps only a decision the call recorded as the project manager's, with
    /// the decision recorded, and nothing of an error.</summary>
    [Fact]
    public async Task Only_a_decision_recorded_as_the_project_managers_is_kept()
    {
        var entry = (await McpProjectManagerDigestRecording.PrepareAsync(
            Mine, "decide_gate", Args(("runId", "run-1"), ("gate", "personal-validation"), ("decision", "approve")), null, null, Noon, Ct))!;

        var taken = McpProjectManagerDigestRecording.Confirmed(entry, Result("""{"gate":"personal-validation","decision":"approve","by":"stand-in","provider":"anthropic","model":"m","delegated":{"to":"project-manager","queued":"entry","at":"2026-12-15T09:00:00Z"}}"""));
        var standIns = McpProjectManagerDigestRecording.Confirmed(entry, Result("""{"gate":"personal-validation","decision":"approve","by":"stand-in","provider":"openai","model":"gpt-6"}"""));
        var persons = McpProjectManagerDigestRecording.Confirmed(entry, Result("""{"gate":"personal-validation","decision":"decline","by":"person"}"""));
        var refused = McpProjectManagerDigestRecording.Confirmed(entry, new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = "sequencer.not_queued_work" }] });
        var answer = entry with { Kind = ProjectManagerDigestKind.Answer };

        Assert.Equal(entry, taken);
        Assert.Null(persons);
        Assert.Null(standIns);
        Assert.Null(refused);
        Assert.Equal(answer, McpProjectManagerDigestRecording.Confirmed(answer, Result("{}")));
    }

    private static CallToolResult Result(string json) => new() { Content = [new TextContentBlock { Text = json }] };

    [Fact]
    public async Task Any_other_tool_records_nothing()
    {
        Assert.Null(await McpProjectManagerDigestRecording.PrepareAsync(Mine, "list_needs_you", Args(("repository", Mine)), null, null, Noon, Ct));
        Assert.Null(await McpProjectManagerDigestRecording.PrepareAsync(Mine, "answer_question", Args(("notificationId", "not-a-guid")), null, null, Noon, Ct));
        // The rest of the tick is recorded through record_digest, never read off another call.
        Assert.Null(await McpProjectManagerDigestRecording.PrepareAsync(Mine, "comment", Args(("id", Guid.NewGuid().ToString()), ("text", "Verdict: ready")), null, null, Noon, Ct));
        Assert.Null(await McpProjectManagerDigestRecording.PrepareAsync(Mine, "notify", Args(("title", "Backlog · Entry · Gate")), null, null, Noon, Ct));
    }

    [Fact]
    public async Task A_digest_that_cannot_be_written_never_fails_the_call()
    {
        var entry = new ProjectManagerDigestEntry(Guid.NewGuid(), Mine, ProjectManagerDigestKind.Answer, Noon, "q", "a", null);

        await McpProjectManagerDigestRecording.RecordAsync(new FailingDigest(), entry, Ct);
        await McpProjectManagerDigestRecording.RecordAsync(null, entry, Ct);
    }

    private static Dictionary<string, JsonElement> Args(params (string Name, object Value)[] values) =>
        values.ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value.Value), StringComparer.Ordinal);

    // Holds what it was given and answers nothing.
    private sealed class ListedHeld(IReadOnlyList<HeldQuestion> held) : IHeldQuestions
    {
        public Task<IReadOnlyList<HeldQuestion>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult(held);

        public Task<Result<HeldAnswer>?> AnswerAsync(Guid id, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<HeldAnswer>?>(null);
    }

    private sealed class FailingDigest : IProjectManagerDigest
    {
        public Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default) =>
            throw new IOException("The database is locked.");

        public Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default) =>
            throw new IOException("The database is locked.");
    }
}
