using System;
using System.Collections.Generic;
using System.Linq;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Where one tool stands in a run that is still going.</summary>
public enum DevToolRunStepState
{
    /// <summary>Not reached yet.</summary>
    Queued,

    /// <summary>The step the run is on now.</summary>
    Running,

    /// <summary>Finished and got there.</summary>
    Done,

    /// <summary>Finished and did not get there.</summary>
    Failed
}

/// <summary>One tool's place in a run that is still going: what it is, the versions it is taken
/// from and to, where it stands, and once finished its duration and any failure.</summary>
/// <param name="Key">The row's catalog key, so the pane can put a failure back on the row it belongs to.</param>
/// <param name="Name">The row's display name, as it read when the run started.</param>
/// <param name="FromVersion">The version the machine had, or <see langword="null"/> for an install.</param>
/// <param name="ToVersion">The version the step is taking it to.</param>
/// <param name="State">Where the step stands.</param>
public sealed record DevToolRunQueueItem(
    string Key,
    string Name,
    string? FromVersion,
    string? ToVersion,
    DevToolRunStepState State)
{
    /// <summary>A tool Update all has no update for is taken only when it is a missing marketplace or
    /// an application the app can install.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/domain.invariants.md#invariant-the-only-missing-tools-update-all-takes-are-marketplaces-and-installable-applications</remarks>
    public static readonly Guard<DevToolInfo> UpdateAllTakesOnlyMissingMarketplacesAndInstallableApplications = Rule.Guard<DevToolInfo>(
        "dev-pc-management.machine-registry.update-all-takes-only-missing-marketplaces-and-installable-applications",
        tool => tool.Kind switch
        {
            DevToolKind.Marketplace => !tool.Installed,
            DevToolKind.Application => tool.CanInstall,
            _ => false
        },
        tool => $"{tool.Name} has no update, and is neither a missing marketplace nor an application the app can install.");

    /// <summary>How long the step took. Null until it has finished.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>What the port said about a failed step. Null for every other
    /// state.</summary>
    public string? Error { get; init; }

    /// <summary>Whether Update all takes this row. The port runs by it and the pane draws its queue
    /// by it, so the two cannot disagree about what a run holds.</summary>
    public static bool InUpdateAll(DevToolInfo tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        return tool.CanUpdate || UpdateAllTakesOnlyMissingMarketplacesAndInstallableApplications.Check(tool);
    }

    /// <summary>The queue item a row starts a run as: queued, read off the row as
    /// it stood before the run — the same reading <see cref="DevToolRunStep.For"/>
    /// takes once the step has finished.</summary>
    public static DevToolRunQueueItem Queue(DevToolInfo tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var step = DevToolRunStep.For(tool, succeeded: true, TimeSpan.Zero);
        return new DevToolRunQueueItem(tool.Key, tool.Name, step.FromVersion, step.ToVersion, DevToolRunStepState.Queued);
    }
}

/// <summary>
/// A snapshot of a run that is still going: every step it will take, in order,
/// with where each stands, and the transcript so far.
///
/// <para>A whole snapshot each time rather than a delta, so a reader that missed
/// one report — a render that coalesced two — still draws the right queue from the
/// next. The run reports one when it has decided what it will do, and again as each
/// step starts and as each finishes.</para>
/// </summary>
public sealed record DevToolRunProgress(
    IReadOnlyList<DevToolRunQueueItem> Items,
    IReadOnlyList<DevToolCommand> Commands)
{
    /// <summary>How many steps the run takes.</summary>
    public int Total => Items.Count;

    /// <summary>How many steps finished and got there.</summary>
    public int Done => Items.Count(item => item.State is DevToolRunStepState.Done);

    /// <summary>How many steps finished and did not.</summary>
    public int Failed => Items.Count(item => item.State is DevToolRunStepState.Failed);

    /// <summary>How many steps are going now.</summary>
    public int Running => Items.Count(item => item.State is DevToolRunStepState.Running);

    /// <summary>How many steps have finished, either way — what the progress bar
    /// fills by.</summary>
    public int Finished => Done + Failed;
}
