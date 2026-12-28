using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>
/// The rules of a setup run over its saved state: which step runs next, what a step's end does to the
/// steps that need it, and how a run saved before a restart continues after it. Every method returns a
/// new state and changes nothing it was given.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public static class SetupRunEngine
{
    /// <summary>A new run of <paramref name="review"/>'s steps, leaving out the keys in <paramref name="leftOut"/>.
    /// A need on a step left out counts as met: the person chose to do without it here.</summary>
    public static SetupRunState Start(SetupReview review, IReadOnlyCollection<string> leftOut, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(leftOut);

        var skipped = leftOut.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var steps = review.Steps
            .Where(step => !skipped.Contains(step.Key))
            .Select(step => step with { Needs = [.. step.Needs.Where(need => !skipped.Contains(need))] })
            .ToList();

        return Settle(new SetupRunState(now, steps, review.ByHand, review.AlreadyDone) { NotChecked = review.NotChecked });
    }

    /// <summary>The first waiting step, in run order, whose needs are all done; with none, the first step in place
    /// that waits for no restart, for its check alone. Null when none can run now or the person asked to stop.</summary>
    public static SetupStepRecord? Next(SetupRunState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.StopRequested || state.Steps.Any(step => step.Status is SetupStepStatus.Running))
        {
            return null;
        }

        return state.Steps.FirstOrDefault(step => step.Status is SetupStepStatus.Waiting && NeedsMet(state, step))
            ?? state.Steps.FirstOrDefault(step => step is { Status: SetupStepStatus.Waiting, InPlace: true } && !state.WaitsForRestart(step));
    }

    /// <summary>Marks <paramref name="key"/> running.</summary>
    public static SetupRunState Begin(SetupRunState state, string key, DateTimeOffset now) =>
        Replace(state, key, step => step with
        {
            Status = SetupStepStatus.Running,
            Message = string.Empty,
            Output = string.Empty,
            StartedAt = now,
            FinishedAt = null
        });

    /// <summary>Records that the check of the running step <paramref name="key"/> answered not done: from here a check
    /// that gives no answer no longer ends it as done. It keeps running when its needs are met, and waits for
    /// them, or is held back, otherwise.</summary>
    public static SetupRunState CheckedNotDone(SetupRunState state, string key)
    {
        var answered = Replace(state, key, step => step with { InPlace = false });

        return answered.Find(key) is { } step && !NeedsMet(answered, step)
            ? Settle(Replace(answered, key, unmet => unmet with { Status = SetupStepStatus.Waiting, StartedAt = null }))
            : answered;
    }

    /// <summary>Records how <paramref name="key"/> ended, then holds back every step that needs a failed one.
    /// A restart asked for is remembered with its time, so the run knows when it happened.</summary>
    public static SetupRunState Complete(SetupRunState state, string key, SetupStepOutcome outcome, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(outcome);

        if (state.Find(key) is { } ended)
        {
            outcome = LimitRestarts(ended, outcome);
        }

        // The list may say a step ends in a restart that its exit code does not ask for.
        if (outcome is { Result: SetupStepResult.Done, AlreadyDone: false } && state.Find(key) is { NeedsRestart: true })
        {
            outcome = outcome with { Result = SetupStepResult.RestartNeeded, Message = "Done, restart needed" };
        }

        var status = outcome.Result switch
        {
            SetupStepResult.Done => SetupStepStatus.Done,
            SetupStepResult.Failed => SetupStepStatus.Failed,
            SetupStepResult.RestartNeeded => SetupStepStatus.RestartNeeded
        };

        var next = Replace(state, key, step => step with
        {
            Status = status,
            Message = outcome.Message,
            Output = outcome.Output,
            RunsAgainAfterRestart = outcome.RunsAgainAfterRestart,
            InPlace = step.InPlace && (outcome.NotChecked || status is not SetupStepStatus.Done),
            FinishedAt = now
        });

        if (status is SetupStepStatus.RestartNeeded)
        {
            next = next with { RestartRequestedAt = now, RestartDeferred = false };
        }

        return Settle(next);
    }

    /// <summary>The outcome that counts for <paramref name="step"/>: failed when it asks to run again after a restart
    /// it was already given, so a step cannot ask without end.</summary>
    public static SetupStepOutcome LimitRestarts(SetupStepRecord step, SetupStepOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(outcome);

        return step.RunsAgainAfterRestart && outcome is { Result: SetupStepResult.RestartNeeded, RunsAgainAfterRestart: true }
            ? new SetupStepOutcome(SetupStepResult.Failed, "Not installed: it asked for a restart again after the restart", outcome.Output)
            : outcome;
    }

    /// <summary>
    /// Holds back every waiting step that needs a failed or held-back step, however far down, except a step in
    /// place, whose check comes first, and closes the run when nothing is left that could still run: a step waiting for a step by hand is held back then,
    /// while one waiting for a restart keeps waiting for it.
    /// </summary>
    public static SetupRunState Settle(SetupRunState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var steps = state.Steps.ToList();
        bool changed;
        do
        {
            changed = false;
            for (var index = 0; index < steps.Count; index++)
            {
                var step = steps[index];
                if (step.Status is not SetupStepStatus.Waiting || step.InPlace)
                {
                    continue;
                }

                var blocker = step.Needs
                    .Select(need => steps.FirstOrDefault(other => string.Equals(other.Key, need, StringComparison.OrdinalIgnoreCase)))
                    .FirstOrDefault(other => other is { Status: SetupStepStatus.Failed or SetupStepStatus.HeldBack });

                if (blocker is not null)
                {
                    steps[index] = step with
                    {
                        Status = SetupStepStatus.HeldBack,
                        HeldBy = blocker.Key,
                        Message = blocker.Status is SetupStepStatus.Failed
                            ? $"Waits for {blocker.Name}, which failed."
                            : $"Waits for {blocker.Name}, which is held back."
                    };
                    changed = true;
                }
            }
        }
        while (changed);

        var settled = state with { Steps = steps };
        if (settled.Steps.Any(step => step.Status is SetupStepStatus.Running) || Next(settled) is not null || settled.StopRequested)
        {
            return settled with { Finished = false };
        }

        // Nothing can run now. A step that waits for the restart keeps waiting; one that waits for a step by
        // hand the person has not done is held back with its name, and so are the steps that need it.
        var waitsForHand = settled.Steps.Where(step => IsStuck(step) && UndoneHands(settled, step).Count > 0).ToHashSet();
        if (waitsForHand.Count > 0)
        {
            return Settle(settled with
            {
                Steps = [.. settled.Steps.Select(step => waitsForHand.Contains(step)
                    ? step with { Status = SetupStepStatus.HeldBack, Message = $"Waits for you: {string.Join(", ", UndoneHands(settled, step))}." }
                    : step)]
            });
        }

        var closed = settled.Steps
            .Select(step => IsStuck(step) ? step with { Status = SetupStepStatus.HeldBack, Message = "Waits for a step that did not run." } : step)
            .ToList();

        return settled with
        {
            Steps = closed,
            Finished = closed.All(step => step.Status is not (SetupStepStatus.Waiting or SetupStepStatus.RestartNeeded))
        };

        bool IsStuck(SetupStepRecord step) => step.Status is SetupStepStatus.Waiting && !settled.WaitsForRestart(step);
    }

    /// <summary>
    /// Continues a saved run. A step interrupted by the app closing runs again; one that restarted the PC
    /// itself runs again without asking for that restart a second time. When the run waited for a
    /// restart and the PC started after it was asked for, the steps that asked are done, or run again when they
    /// could not finish before it, and the steps that waited for them can run.
    /// </summary>
    /// <param name="state">The saved run.</param>
    /// <param name="bootedAt">When this PC last started.</param>
    /// <returns>The run to continue, and whether a restart happened since it was saved.</returns>
    public static (SetupRunState State, bool Restarted) Resume(SetupRunState state, DateTimeOffset bootedAt)
    {
        ArgumentNullException.ThrowIfNull(state);

        var restarted = state.RestartRequestedAt is { } asked && bootedAt > asked;
        var steps = state.Steps
            .Select(step => step.Status switch
            {
                SetupStepStatus.Running => step with
                {
                    Status = SetupStepStatus.Waiting,
                    Message = string.Empty,
                    NeedsRestart = step.NeedsRestart && !(bootedAt > step.StartedAt)
                },
                SetupStepStatus.RestartNeeded when restarted && step.RunsAgainAfterRestart => step with { Status = SetupStepStatus.Waiting, Message = string.Empty },
                SetupStepStatus.RestartNeeded when restarted => step with { Status = SetupStepStatus.Done, Message = "Done, restarted" },
                _ => step
            })
            .ToList();

        var resumed = state with
        {
            Steps = steps,
            StopRequested = false,
            RestartRequestedAt = restarted ? null : state.RestartRequestedAt,
            RestartDeferred = !restarted && state.RestartDeferred
        };

        return (restarted ? Reopen(resumed) : Settle(resumed), restarted);
    }

    /// <summary>Runs <paramref name="key"/> again: it and every step held back waits once more.</summary>
    public static SetupRunState Retry(SetupRunState state, string key)
    {
        var reset = Replace(state, key, step => step with { Status = SetupStepStatus.Waiting, Message = string.Empty });

        return Reopen(reset with { StopRequested = false });
    }

    /// <summary>Ticks or unticks a step by hand; a held-back step that waited for it may run again.</summary>
    public static SetupRunState SetHandDone(SetupRunState state, string key, bool done)
    {
        ArgumentNullException.ThrowIfNull(state);

        var byHand = state.ByHand
            .Select(hand => string.Equals(hand.Key, key, StringComparison.OrdinalIgnoreCase) ? hand with { Done = done } : hand)
            .ToList();

        return Reopen(state with { ByHand = byHand });
    }

    /// <summary>Asks the run to stop once the running step ends.</summary>
    public static SetupRunState Stop(SetupRunState state) => state with { StopRequested = true };

    /// <summary>Goes on without the restart; the steps that need it keep waiting.</summary>
    public static SetupRunState Defer(SetupRunState state) => Settle(state with { RestartDeferred = true });

    /// <summary>Whether the run waits for the person to restart: a restart was asked for and not set aside.</summary>
    public static bool AwaitsRestart(SetupRunState state) =>
        state.RestartRequestedAt is not null && !state.RestartDeferred;

    /// <summary>Every held-back step waits again, then <see cref="Settle"/> holds back those whose reason stands.</summary>
    private static SetupRunState Reopen(SetupRunState state) =>
        Settle(state with
        {
            Steps = [.. state.Steps.Select(step => step.Status is SetupStepStatus.HeldBack && !IsCircular(step)
                ? step with { Status = SetupStepStatus.Waiting, HeldBy = null, Message = string.Empty }
                : step)],
            Finished = false
        });

    private static bool IsCircular(SetupStepRecord step) => step.HeldBy == step.Key;

    private static bool NeedsMet(SetupRunState state, SetupStepRecord step) => step.Needs.All(need => IsMet(state, need));

    /// <summary>A need is met by a step that is done or by a step by hand the person ticked; a need that
    /// names neither was dropped when the run started.</summary>
    private static bool IsMet(SetupRunState state, string need)
    {
        if (state.Find(need) is { } step)
        {
            return step.Status is SetupStepStatus.Done;
        }

        return state.ByHand.FirstOrDefault(hand => string.Equals(hand.Key, need, StringComparison.OrdinalIgnoreCase)) is not { Done: false };
    }

    /// <summary>The names of the steps by hand <paramref name="step"/> needs that the person has not done.</summary>
    private static IReadOnlyList<string> UndoneHands(SetupRunState state, SetupStepRecord step) =>
        [.. state.ByHand
            .Where(hand => !hand.Done && step.Needs.Contains(hand.Key, StringComparer.OrdinalIgnoreCase))
            .Select(hand => hand.Name)];

    private static SetupRunState Replace(SetupRunState state, string key, Func<SetupStepRecord, SetupStepRecord> change)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        return state with
        {
            Steps = [.. state.Steps.Select(step => string.Equals(step.Key, key, StringComparison.OrdinalIgnoreCase) ? change(step) : step)]
        };
    }
}
