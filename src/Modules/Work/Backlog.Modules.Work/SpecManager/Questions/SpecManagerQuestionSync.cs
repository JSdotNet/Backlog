using System.Collections.Concurrent;

using Backlog.Modules.Work.SpecManager.Api;
using Backlog.Modules.Work.SpecManager.OAuth;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Work.SpecManager.Questions;

/// <summary>
/// One pull of every connected spec-manager product's questions: publishes the ones that
/// reach the person, closes the ones answered or withdrawn there. Reads <c>state=open</c>
/// and <c>state=answered</c> with <c>changedSince</c> less
/// <see cref="SpecManagerConnector.ClockSkewAllowance"/>; a whole pull leaves it out, since
/// only a whole list shows a deleted question is gone.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-spec-manager-question-reaches-the-person-as-a-question</remarks>
internal sealed partial class SpecManagerQuestionSync
{
    private readonly SpecManagerClient _client;
    private readonly SpecManagerSignIn _signIn;
    private readonly IConnectedTargets? _targets;
    private readonly NotificationPublishing _notifications;
    private readonly NotificationSnapshotReads? _held;
    private readonly ISpecManagerLinkedWorkLookup _linked;
    private readonly TimeProvider _time;
    private readonly bool _defaultInstallation;
    private readonly ILogger _log;

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastPull = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _me = new(StringComparer.OrdinalIgnoreCase);

    public SpecManagerQuestionSync(
        SpecManagerClient client,
        SpecManagerSignIn signIn,
        IConnectedTargets? targets,
        NotificationPublishing notifications,
        NotificationSnapshotReads? held,
        ISpecManagerLinkedWorkLookup linked,
        TimeProvider time,
        bool defaultInstallation,
        ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(linked);
        ArgumentNullException.ThrowIfNull(time);

        _client = client;
        _signIn = signIn;
        _targets = targets;
        _notifications = notifications;
        _held = held;
        _linked = linked;
        _time = time;
        _defaultInstallation = defaultInstallation;
        _log = log ?? NullLogger.Instance;

        _signIn.AccountChanged += () => _me.Clear();
    }

    /// <summary>The spec-manager products among the connected targets that are switched on.</summary>
    public IReadOnlyList<ConnectedTarget> Products() =>
        [.. (_targets?.List() ?? [])
            .Where(target => target.Enabled && string.Equals(target.ConnectorId, SpecManagerConnector.ConnectorId, StringComparison.Ordinal))];

    /// <summary>
    /// Pulls every product once — whole when <paramref name="whole"/> or when a product has
    /// not been pulled yet this run — and answers whether every product answered. Nobody
    /// signed in pulls nothing. One product that refuses or cannot be reached is logged and
    /// leaves the others to be pulled.
    /// </summary>
    public async Task<bool> PullAsync(bool whole, CancellationToken cancellationToken)
    {
        if (_signIn.Account is null) return false;

        var answered = true;

        foreach (var target in Products())
        {
            try
            {
                await PullProductAsync(target, whole, cancellationToken).ConfigureAwait(false);
            }
            catch (SpecManagerSignInRequiredException)
            {
                return false;
            }
            catch (Exception ex) when (SpecManagerSignIn.IsUnreachable(ex, cancellationToken))
            {
                answered = false;
                ProductQuestionsUnreadable(_log, ex, target.Target);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One product's surprise is not the others': they are still pulled.
                answered = false;
                ProductPullFailed(_log, ex, target.Target);
            }
        }

        return answered;
    }

    private async Task PullProductAsync(ConnectedTarget target, bool whole, CancellationToken cancellationToken)
    {
        var product = target.Target.Trim();
        var startedAt = _time.GetUtcNow();

        DateTimeOffset? since = !whole && _lastPull.TryGetValue(product, out var last)
            ? last - SpecManagerConnector.ClockSkewAllowance
            : null;

        var me = await MeAsync(product, cancellationToken).ConfigureAwait(false);
        var open = await _client.GetQuestionsAsync(product, BacklogQuestionStates.Open, since, cancellationToken).ConfigureAwait(false);
        var answered = await _client.GetQuestionsAsync(product, BacklogQuestionStates.Answered, since, cancellationToken).ConfigureAwait(false);
        var held = await HeldAsync(product, cancellationToken).ConfigureAwait(false);
        var heldByKey = held?.ToLookup(entry => entry.Value, entry => entry.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var question in open)
        {
            var key = SpecManagerQuestionMapper.SourceKey(product, question.Id);

            if (!SpecManagerQuestionMapper.Concerns(question, me, target.OnlyQuestionsAssignedToMe))
            {
                await CloseHeldAsync(heldByKey, key, question.Id, SpecManagerQuestionMapper.WithdrawnReason, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (heldByKey?.Contains(key) == true) continue;

            if (await RoundAsync(question.Id, cancellationToken).ConfigureAwait(false) is not { } round) continue;

            await PublishAsync(question, product, me, SpecManagerQuestionIds.For(_client.Root, question.Id, round), cancellationToken).ConfigureAwait(false);
        }

        foreach (var question in answered)
        {
            if (question.Answer is not { } answer) continue;

            var key = SpecManagerQuestionMapper.SourceKey(product, question.Id);
            await CloseHeldAsync(heldByKey, key, question.Id, SpecManagerQuestionMapper.AnsweredReason(answer), cancellationToken).ConfigureAwait(false);
        }

        // Only a whole list says what is gone: a question deleted in spec-manager is in no
        // answer, the changed-since ones included.
        if (since is null && held is not null)
        {
            var listed = open.Concat(answered)
                .Select(question => SpecManagerQuestionMapper.SourceKey(product, question.Id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var (id, _) in held.Where(entry => !listed.Contains(entry.Value)))
            {
                await CloseAsync(id, SpecManagerQuestionMapper.WithdrawnReason, cancellationToken).ConfigureAwait(false);
            }
        }

        _lastPull[product] = startedAt;
    }

    private async Task PublishAsync(BacklogQuestionDto question, string product, string? me, Guid id, CancellationToken cancellationToken)
    {
        var linked = question.ItemId is { } itemId
            ? await _linked.FindAsync(itemId, cancellationToken).ConfigureAwait(false)
            : null;

        var draft = SpecManagerQuestionMapper.ToDraft(question, product, _client.Root, _defaultInstallation, me, linked) with { Id = id };
        var published = await _notifications.Publish.Handle(new PublishNotification.Command(draft), cancellationToken).ToIdAsync().ConfigureAwait(false);

        Error? refused = published switch { Failure f => f.Error, _ => null };
        if (refused is { } error)
        {
            // Never the question's text: only which one, and the rule it broke.
            QuestionNotPublished(
                _log,
                question.Id,
                product,
                error.Code,
                error.Message);
        }
    }

    /// <summary>
    /// Which round of <paramref name="questionId"/> to publish now that it reaches the person
    /// and none is held open here, or null when it must not be published again. Rounds closed
    /// here as withdrawn are passed over, since a notification never reopens; a round settled
    /// any other way ends the walk. Rounds are derived
    /// (<see cref="SpecManagerQuestionIds.For(string, string, int)"/>), so every desktop agrees.
    /// </summary>
    private async Task<int?> RoundAsync(string questionId, CancellationToken cancellationToken)
    {
        if (_held is null) return 0;

        for (var round = 0; round < MaxRounds; round++)
        {
            var known = await _held.Get.Handle(new GetNotificationSnapshot.Query(SpecManagerQuestionIds.For(_client.Root, questionId, round)), cancellationToken).ConfigureAwait(false);

            if (known is null) return round;

            var withdrawn = known.State == NotificationState.Closed
                && string.Equals(known.CloseReason, SpecManagerQuestionMapper.WithdrawnReason, StringComparison.Ordinal);

            if (!withdrawn) return null;
        }

        QuestionRoundsExhausted(_log, questionId, MaxRounds);
        return null;
    }

    /// <summary>How often one question may come back before it is left alone: a bound on
    /// the walk, never reached by a person reassigning it.</summary>
    internal const int MaxRounds = 100;

    /// <summary>Closes every notification this desktop holds open for the question named by
    /// <paramref name="key"/>, whatever its round; with no list of what it holds, the first
    /// round's is asked for.</summary>
    private async Task CloseHeldAsync(ILookup<string, Guid>? held, string key, string questionId, string reason, CancellationToken cancellationToken)
    {
        if (held is null)
        {
            await CloseAsync(SpecManagerQuestionIds.For(_client.Root, questionId), reason, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var id in held[key])
        {
            await CloseAsync(id, reason, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Closes one notification; one already settled, or never published here,
    /// is left as it is.</summary>
    private async Task CloseAsync(Guid id, string reason, CancellationToken cancellationToken) =>
        _ = await _notifications.Close.Handle(new CloseNotification.Command(id, reason), cancellationToken).ConfigureAwait(false);

    /// <summary>The questions of <paramref name="product"/> this desktop holds open, by
    /// notification id, or null when this host cannot say — and then every close is asked
    /// for and answered "not found" where there is nothing to close.</summary>
    private async Task<Dictionary<Guid, string>?> HeldAsync(string product, CancellationToken cancellationToken)
    {
        if (_held is null) return null;

        var prefix = product + "/";
        var held = new Dictionary<Guid, string>();

        foreach (var notification in await _held.ListOpen.Handle(new ListOpenNotifications.Query(), cancellationToken).ConfigureAwait(false))
        {
            if (notification.Kind != NotificationKind.Question) continue;
            if (!string.Equals(notification.Source.Context, SpecManagerQuestionMapper.SourceContext, StringComparison.Ordinal)) continue;
            if (!notification.Source.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            held[notification.Id] = notification.Source.Key;
        }

        return held;
    }

    /// <summary>The person's member id in <paramref name="product"/>, read once per sign-in
    /// from the members' <c>isYou</c>; null while the product will not say.</summary>
    private async Task<string?> MeAsync(string product, CancellationToken cancellationToken)
    {
        if (_me.TryGetValue(product, out var known)) return known;

        var members = await _client.GetMembersAsync(product, cancellationToken).ConfigureAwait(false);
        var me = members?.FirstOrDefault(member => member.IsYou)?.UserId;

        if (!string.IsNullOrWhiteSpace(me)) _me[product] = me;

        return me;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The questions of {Product} could not be read from spec-manager; the next pull asks again.")]
    private static partial void ProductQuestionsUnreadable(ILogger logger, Exception exception, string product);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pulling the questions of {Product} failed; the next pull asks again.")]
    private static partial void ProductPullFailed(ILogger logger, Exception exception, string product);

    [LoggerMessage(Level = LogLevel.Warning, Message = "spec-manager question {QuestionId} of {Product} was not published: {Code} {Message}")]
    private static partial void QuestionNotPublished(ILogger logger, string questionId, string product, string code, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "spec-manager question {QuestionId} came back more than {Rounds} times; it is not published again.")]
    private static partial void QuestionRoundsExhausted(ILogger logger, string questionId, int rounds);
}
