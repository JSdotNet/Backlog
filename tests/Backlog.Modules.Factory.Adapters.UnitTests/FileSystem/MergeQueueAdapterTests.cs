using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Notifications;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Factory.Adapters.UnitTests.FileSystem;

/// <summary>
/// The merge queue's adapters (local ADR 0079 §7): its merges and pauses kept on disk across a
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

        second.Resume("JSdotNet/Example");

        Assert.Null(first.Find("JSdotNet/Example"));
        Assert.Empty(first.Pauses());
    }

    [Fact]
    public async Task A_spot_check_is_a_question_with_Looks_right_and_Revert_read_back_from_the_answer()
    {
        var notifications = new AnsweringNotifications();
        var notices = new MergeQueueNotices(() => notifications);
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
        var notices = new MergeQueueNotices(() => notifications);

        await notices.PausedAsync(new MergeNotice("JSdotNet/Example", 41, null, "main", "run-41"), "main turned red.", Cancellation);

        var draft = Assert.Single(notifications.Published);
        Assert.Equal(NotificationKind.Alert, draft.Kind);
        Assert.Equal(NotificationSeverity.Critical, draft.Severity);
        Assert.Contains("paused", draft.BodyMarkdown, StringComparison.Ordinal);
    }

    // Differs from RecordingNotifications: answers a question with the choice the test sets.
    private sealed class AnsweringNotifications : INotifications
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
