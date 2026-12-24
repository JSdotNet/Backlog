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
namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>A run with the fields the surface tests are about and defaults for
/// the rest.</summary>
internal static class Runs
{
    internal static DeliveryRun SurfaceRun(
        string id = "run-1",
        string worktree = @"D:\Repos\Backlog",
        string status = "in_progress",
        IReadOnlyList<DeliveryRunStage>? stages = null,
        IReadOnlyList<string>? sessionIds = null) =>
        new(
            id,
            Dashboard: "backlog",
            worktree,
            WorktreeName: "Backlog",
            EnvironmentId: "this-machine",
            Environment: "This machine",
            SkillId: "flow-code",
            Title: "Expose the delivery surface",
            status,
            ChangeKind: "new-functionality",
            References: [],
            StartedAt: new DateTimeOffset(2026, 9, 24, 8, 0, 0, TimeSpan.Zero),
            UpdatedAt: new DateTimeOffset(2026, 9, 24, 9, 0, 0, TimeSpan.Zero),
            stages ?? [new DeliveryRunStage("Scope Discovery", "done", 1200, 1)],
            TokenUsage: null,
            Context: null,
            InsightsByCategory: [],
            InsightsByServer: [])
        {
            SessionIds = sessionIds ?? []
        };
}
