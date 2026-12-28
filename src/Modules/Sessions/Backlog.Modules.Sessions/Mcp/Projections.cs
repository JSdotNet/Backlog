using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The modules' DTOs as this project's payloads, in one place.
/// <para>
/// One file rather than a static method beside each tool, because the projection
/// is the thing most likely to be copied badly: two tools answer with an entry
/// and both have to answer with the same entry.
/// </para>
/// </summary>
internal static class Projections
{
    internal static SessionPayload Session(AgentSession session) => new(
        session.Id,
        session.Kind.ToString(),
        session.Environment,
        session.Title,
        session.WorkingFolder,
        session.Repository,
        session.ResolvedRepository,
        session.Branch,
        session.StartedAt,
        session.LastActivityAt,
        session.State.ToString(),
        session.TurnCount,
        session.Origin.ToString(),
        session.DesktopSessionId);

    internal static SurfaceOpenedPayload SurfaceOpened(DeliverySurfaceOpened opened) => new(
        // The member name, never the ordinal: DeliverySurfaceActivation's own
        // doc calls its order load-bearing, which is exactly the kind of enum a
        // number silently re-points the day somebody inserts a member.
        opened.Activation.ToString(),
        opened.Answer);

    internal static RunStartedPayload RunStarted(DeliveryRunStarted started) => new(
        started.RunId,
        started.Resumed,
        started.SessionTitle);

    internal static StageUpdatedPayload StageUpdated(DeliveryStageUpdated updated) => new(
        updated.RunId,
        updated.StageIndex,
        updated.Status,
        updated.DoneCount,
        updated.SessionTitle);

    internal static RunPayload Run(DeliveryRun run) => new(
        run.Id,
        run.Worktree,
        run.SkillId,
        run.Title,
        run.Status,
        run.ChangeKind,
        run.InProgress,
        run.StartedAt,
        run.UpdatedAt,
        [.. run.Stages.Select(stage => new RunStagePayload(stage.Name, stage.Status, stage.DurationMs, stage.DoneCount, Element(stage.Execution), stage.Output))],
        run.SessionIds,
        run.Trigger,
        run.Schedule,
        run.Repository,
        Element(run.RunContext),
        run.Approval is { } approval
            ? new RunApprovalPayload(approval.Decision, approval.Note, approval.DecidedAt, approval.Choice, approval.FollowUpEntryId)
            : null);

    /// <summary>The JSON text a run keeps as the element it serializes as, so it
    /// crosses the wire as the object it was sent rather than as a string of JSON a
    /// caller would have to parse a second time. Cloned so the element outlives the
    /// document it was parsed into.</summary>
    private static JsonElement? Element(string? json)
    {
        if (json is null) return null;

        using var document = JsonDocument.Parse(json);

        return document.RootElement.Clone();
    }

    internal static RunsPayload Runs(string worktree, IReadOnlyList<DeliveryRun> runs) => new(
        worktree,
        runs.Count,
        [.. runs.Select(Run)]);

    /// <summary>The argument records as the port's own. Null stays null rather
    /// than becoming an empty list: the port reads absent as "this call says
    /// nothing about links" and an empty list as "there are none", and a stage
    /// updated for its status alone must not erase the links an earlier call set.</summary>
    internal static IReadOnlyList<DeliveryStageLink>? StageLinks(IReadOnlyList<StageLinkInput>? links) =>
        links is null ? null : [.. links.Select(link => new DeliveryStageLink(link.Label, link.Url, link.Description))];

    internal static IReadOnlyList<DeliveryScenario>? Scenarios(IReadOnlyList<ScenarioInput>? scenarios) =>
        scenarios is null
            ? null
            : [.. scenarios.Select(scenario => new DeliveryScenario(
                scenario.Name,
                scenario.Status,
                scenario.Notes,
                scenario.Evidence))];

    internal static IReadOnlyList<DeliveryScenarioEvidence>? Evidence(IReadOnlyList<EvidenceInput>? evidence) =>
        evidence is null
            ? null
            : [.. evidence.Select(part => new DeliveryScenarioEvidence(part.Stem, part.Part, part.Outcome, part.RunAt))];

    internal static IReadOnlyList<DeliverySyncUnitVerdict>? Verdicts(IReadOnlyList<SyncUnitVerdictInput>? verdicts) =>
        verdicts is null
            ? null
            : [.. verdicts.Select(unit => new DeliverySyncUnitVerdict(
                unit.Unit,
                unit.Kind,
                unit.Sync,
                unit.SyncFrom,
                unit.Verdict,
                unit.Action,
                unit.Link,
                [.. (unit.Chapters ?? []).Select(chapter => new DeliverySyncChapterVerdict(chapter.Chapter, chapter.Verdict, chapter.Evidence))]))];

    internal static DeliveryMonitoring? Monitoring(MonitoringInput? monitoring) =>
        monitoring is null ? null : new DeliveryMonitoring(monitoring.Summary, monitoring.Findings);
}
