using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Notifications;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Notifications.Contracts;

namespace Backlog.Modules.Factory.Adapters.UnitTests.FileSystem;

/// <summary>
/// The merge queue's adapters (local ADR 0094 §27): its merges and pauses kept on disk across a
/// restart, and the spot-check asked as a question with Looks right and Revert and read back from
/// the person's answer.
/// </summary>
public sealed class MergeQueueAdapterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "merge-queue-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Merges_and_pauses_survive_a_new_store_over_the_same_folder()
    {
        var at = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        var first = new MergeQueueStore(() => _root);
        var merge = new QueuedMerge { RunId = "run-41", Repository = "JSdotNet/Example", PullRequest = 41, Target = "main", MergedAt = at, WatchUntil = at.AddHours(2), SpotCheck = true };
        merge.RevertPullRequest = 900;
        first.Save(merge);
        first.Pause(new RepositoryPause("JSdotNet/Example", "main", 41, "main turned red.", at));

        var second = new MergeQueueStore(() => _root);

        var kept = Assert.Single(second.List());
        Assert.Equal(900, kept.RevertPullRequest);
        Assert.True(kept.SpotCheck);
        Assert.Equal("main turned red.", second.Find("jsdotnet/example")!.Reason);
        Assert.Single(second.Pauses());

        Assert.NotNull(second.Resume("JSdotNet/Example", PauseCause.TargetRed, at.AddHours(1)));

        Assert.Null(first.Find("JSdotNet/Example"));
        Assert.Empty(first.Pauses());
        // A red target lifting on its own is no resume the failures in a row count from.
        Assert.Null(first.LastResumedAt("jsdotnet/example"));
        Assert.Null(first.LastResumedAt("JSdotnet/Other"));
    }

    /// <summary>A pause keeps its cause, and one written before causes were recorded reads as a
    /// red target's, which lifts on its own once the target is green.</summary>
    [Fact]
    public void A_pause_keeps_its_cause_and_one_kept_before_causes_reads_as_a_red_target()
    {
        var at = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var store = new MergeQueueStore(() => _root);
        store.Pause(new RepositoryPause("JSdotNet/Example", "main", 0, "Three runs stopped blocked.", at, PauseCause.FailuresInARow));

        // The file as a release before causes wrote it: the same shape, no cause.
        store.Pause(new RepositoryPause("JSdotNet/Older", "main", 41, "main turned red.", at, PauseCause.FailuresInARow));
        var older = Directory.GetFiles(Path.Combine(_root, MergeQueueStore.FolderName, "pauses"), "*older*.json").Single();
        File.WriteAllText(older, """
            { "repository": "JSdotNet/Older", "target": "main", "pullRequest": 41, "reason": "main turned red.", "pausedAt": "2026-12-04T09:00:00+00:00" }
            """);

        Assert.Equal(PauseCause.FailuresInARow, new MergeQueueStore(() => _root).Find("JSdotNet/Example")!.Cause);
        Assert.Equal(PauseCause.TargetRed, new MergeQueueStore(() => _root).Find("JSdotNet/Older")!.Cause);
    }

    /// <summary>A red target's pause never replaces a failures pause: it is kept beneath it,
    /// across a new store, and a resume lifts a pause only when it has the cause asked for — in
    /// the same step as that check (local ADR 0094 §27).</summary>
    [Fact]
    public void A_failures_pause_keeps_a_red_targets_beneath_it_and_resume_lifts_only_the_cause_asked_for()
    {
        var at = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var store = new MergeQueueStore(() => _root);
        store.Pause(new RepositoryPause("JSdotNet/Example", "main", 0, "Its last 3 runs stopped blocked.", at, PauseCause.FailuresInARow));
        store.Pause(new RepositoryPause("JSdotNet/Example", "main", 41, "main turned red.", at.AddMinutes(1)));

        var reread = new MergeQueueStore(() => _root);
        var held = reread.Find("JSdotNet/Example")!;
        Assert.Equal(PauseCause.FailuresInARow, held.Cause);
        Assert.Equal("main turned red.", held.Beneath!.Reason);

        Assert.Null(reread.Resume("JSdotNet/Example", PauseCause.TargetRed, at.AddHours(1)));
        Assert.Null(reread.LastResumedAt("JSdotNet/Example"));
        Assert.Equal(PauseCause.FailuresInARow, reread.Find("JSdotNet/Example")!.Cause);

        Assert.Equal(PauseCause.FailuresInARow, reread.Resume("JSdotNet/Example", PauseCause.FailuresInARow, at.AddHours(1))!.Cause);
        Assert.Equal(PauseCause.TargetRed, store.Find("JSdotNet/Example")!.Cause);
        Assert.Equal(at.AddHours(1), store.LastResumedAt("JSdotNet/Example"));

        Assert.NotNull(store.Resume("JSdotNet/Example", PauseCause.TargetRed, at.AddHours(2)));
        Assert.Null(store.Find("JSdotNet/Example"));
        Assert.Equal(at.AddHours(1), store.LastResumedAt("JSdotNet/Example"));
        Assert.Null(store.Resume("JSdotNet/Unpaused", PauseCause.TargetRed, at));
    }

    [Fact]
    public async Task A_spot_check_is_a_question_with_Looks_right_and_Revert_read_back_from_the_answer()
    {
        var notifications = new AnsweringNotifications();
        var notices = new MergeQueueNotices(() => notifications.AsPublishing());
        var merge = new MergeNotice("JSdotNet/Example", 41, "https://github.com/JSdotNet/Example/pull/41", "main", "run-41");

        var handle = await notices.SpotCheckAsync(merge, Cancellation);
        var unanswered = await notices.ReadSpotCheckAsync(handle!, Cancellation);
        notifications.Choice = MergeQueueNotices.Revert;
        var answered = await notices.ReadSpotCheckAsync(handle!, Cancellation);

        var draft = Assert.Single(notifications.Published);
        Assert.Equal(NotificationKind.Question, draft.Kind);
        Assert.Equal(["Looks right", "Revert"], draft.Answer!.Choices.Select(choice => choice.Label));
        Assert.Equal("https://github.com/JSdotNet/Example/pull/41", draft.DeepLink);
        Assert.Null(unanswered);
        Assert.Equal(SpotCheckAnswer.Revert, answered);
    }

    [Fact]
    public async Task A_red_target_is_a_critical_alert_that_says_the_repository_is_paused()
    {
        var notifications = new AnsweringNotifications();
        var notices = new MergeQueueNotices(() => notifications.AsPublishing());

        var merge = new MergeNotice("JSdotNet/Example", 41, null, "main", "run-41");
        await notices.PausedAsync(merge, "main turned red.", PauseCause.TargetRed, Cancellation);
        await notices.PausedAsync(merge, "main turned red.", PauseCause.FailuresInARow, Cancellation);

        Assert.Equal(2, notifications.Published.Count);
        var draft = notifications.Published[0];
        Assert.Equal(NotificationKind.Alert, draft.Kind);
        Assert.Equal(NotificationSeverity.Critical, draft.Severity);
        Assert.Contains("until `main` is green again", draft.BodyMarkdown, StringComparison.Ordinal);
        Assert.Contains("until you resume it on the Factory map", notifications.Published[1].BodyMarkdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pause_after_failures_in_a_row_is_a_critical_alert_that_says_the_person_resumes_it()
    {
        var notifications = new AnsweringNotifications();
        var notices = new MergeQueueNotices(() => notifications.AsPublishing());
        var pause = new RepositoryPause("JSdotNet/Example", "main", 0, "Its last 3 runs stopped blocked.", DateTimeOffset.UnixEpoch, PauseCause.FailuresInARow);

        await notices.FailuresPausedAsync(pause, Cancellation);
        await notices.ResumedAsync(pause, Cancellation);

        Assert.Equal(2, notifications.Published.Count);
        var paused = notifications.Published[0];
        Assert.Equal(NotificationSeverity.Critical, paused.Severity);
        Assert.Contains("resume it on the Factory map", paused.BodyMarkdown, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Info, notifications.Published[1].Severity);
        Assert.Contains("resumed on the Factory map", notifications.Published[1].BodyMarkdown, StringComparison.Ordinal);
    }

    // Differs from RecordingNotifications: answers a question with the choice the test sets.
    private sealed class AnsweringNotifications : IPublishingDouble
    {
        public List<NotificationDraft> Published { get; } = [];

        public string? Choice { get; set; }

        public Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default)
        {
            Published.Add(draft);
            return Task.FromResult(Result.Success(Guid.NewGuid()));
        }

        public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(0));

        public Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success<NotificationAnswer?>(Choice is null
                ? null
                : new NotificationAnswer(notificationId, new NotificationSource("factory", "merge"), Guid.NewGuid(), Guid.NewGuid(), [Choice], null, DateTimeOffset.UnixEpoch)));
    }
}
