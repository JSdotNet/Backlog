namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// How the Sessions context names the things a notification can be about, and the reason
/// each closes with when it ends. Plain strings, since this project may not see the
/// Notifications context; one spelling, so what is published about a run is what its end closes.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#subject</remarks>
public static class SessionNotificationSubjects
{
    /// <summary>The subject context every Sessions subject is named under.</summary>
    public const string Context = "sessions";

    /// <summary>An agent session, by <see cref="AgentSession.Id"/>.</summary>
    public const string Session = "session";

    /// <summary>A delivery run, by its run id.</summary>
    public const string Run = "run";

    /// <summary>A pull request, by <see cref="PullRequestId"/>.</summary>
    public const string PullRequest = "pull-request";

    /// <summary>A schedule or loop alert of local ADR 0094 §14, by its <see cref="SessionAlert.Key"/>:
    /// one subject per occurrence of a cause, so closing one cause closes nothing else.</summary>
    public const string Alert = "alert";

    /// <summary>Why a notification about a session closes: it was archived or deleted.</summary>
    public const string SessionEndedReason = "Session archived";

    /// <summary>Why a notification about a run closes: it finished or was abandoned.</summary>
    public const string RunEndedReason = "Run finished";

    /// <summary>Why a notification about a pull request closes: it merged.</summary>
    public const string PullRequestMergedReason = "Pull request merged";

    /// <summary>Why a notification about a pull request closes: it closed without merging.</summary>
    public const string PullRequestClosedReason = "Pull request closed";

    /// <summary>Why the Personal Validation question about a run closes unanswered: the
    /// gate was decided at the desktop, so the stage moved on without it.</summary>
    public const string ValidationDecidedReason = "Validation decided at the desktop";

    /// <summary>Why the Personal Validation question about a run closes unanswered: the
    /// repository's project manager decided it (local ADR 0094 §17).</summary>
    public const string ValidationDecidedByProjectManagerReason = "Validation decided by the project manager";

    /// <summary>Why the Personal Validation question about a run closes unanswered: the
    /// stand-in decided it (local ADR 0094 §26).</summary>
    public const string ValidationDecidedByStandInReason = "Validation decided by the stand-in";

    /// <summary>The choice that approves a run's Personal Validation.</summary>
    public const string ApproveChoice = "approve";

    /// <summary>The choice that rejects a run's Personal Validation. Recorded as a rejection
    /// with no words of the person's, and the entry is blocked.</summary>
    public const string RejectChoice = "reject";

    /// <summary>The choice that approves a run's Personal Validation and, with the person's
    /// words, files a follow-up entry after the gated entry. Takes text; offered only when
    /// the run names its entry.</summary>
    public const string ApproveFollowUpChoice = "approve-follow-up";

    /// <summary>The choice that sends a run's Personal Validation back for another round
    /// with the person's words. Takes text; recorded as a rejection with those words.</summary>
    public const string ReviseChoice = "revise";

    /// <summary>The choice that withdraws a run's Personal Validation question on every
    /// device and records no gate decision. Takes no text; drawn as a small quiet action.
    /// An older build, which knows no such id, would record its answer as Revise.</summary>
    public const string DismissChoice = "dismiss";

    /// <summary>
    /// The source key of the Personal Validation question about a run: the run and the
    /// worktree it is recorded in, so the answer finds the run file after a restart, when
    /// nothing in memory remembers either.
    /// </summary>
    public static string ValidationSourceKey(string runId, string worktree)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(worktree);

        return $"{runId.Trim()}@{worktree.Trim()}";
    }

    /// <summary>The run and worktree a <see cref="ValidationSourceKey"/> names, or null for
    /// a key that is not one.</summary>
    public static (string RunId, string Worktree)? ParseValidationSourceKey(string? key)
    {
        var at = key?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        if (at <= 0 || at == key!.Length - 1) return null;

        return (key[..at], key[(at + 1)..]);
    }

    /// <summary>A pull request's subject id: <c>owner/name#number</c>, the repository as
    /// GitHub spells it in lower case so two spellings of one repository are one subject.</summary>
    public static string PullRequestId(string repository, int number)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        return $"{repository.Trim().ToLowerInvariant()}#{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>The repository and number a <see cref="PullRequestId"/> names, or null for
    /// an id that is not one.</summary>
    public static (string Repository, int Number)? ParsePullRequestId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;

        var hash = id.LastIndexOf('#');
        if (hash <= 0 || !id[..hash].Contains('/')) return null;

        return int.TryParse(id[(hash + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0
            ? (id[..hash], number)
            : null;
    }
}
