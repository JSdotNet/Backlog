using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Tests;

/// <summary>
/// The Notifications use cases a boundary sends (<see cref="NotificationPublishing"/>), recording what a boundary publishes, every
/// notification it closes by id, and every subject it closes, with its reason, and answers
/// each close of a subject with one notification closed. What a boundary's own tests
/// assert on: that its question, its alert or its end reached Notifications, about the
/// right subject, with the right content — never how Notifications stores it.
/// </summary>
internal sealed class RecordingNotifications :
    ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>,
    ICommandHandler<CloseNotification.Command, Result>,
    ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>,
    IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>>
{
    /// <summary>This double as the parameter a boundary takes.</summary>
    public NotificationPublishing Port => new(this, this, this, this);

    public static implicit operator NotificationPublishing(RecordingNotifications recording) =>
        (recording ?? throw new ArgumentNullException(nameof(recording))).Port;

    public async Task<Result<PublishNotification.Response>> Handle(PublishNotification.Command command, CancellationToken cancellationToken = default) =>
        (await PublishAsync(command.Draft, cancellationToken).ConfigureAwait(false)) is Ok<Guid>(var id)
            ? new PublishNotification.Response(id)
            : throw new InvalidOperationException("The recording publishes every draft.");

    public Task<Result> Handle(CloseNotification.Command command, CancellationToken cancellationToken = default) =>
        CloseAsync(command.NotificationId, command.Reason, cancellationToken);

    public async Task<Result<CloseNotificationsForSubject.Response>> Handle(CloseNotificationsForSubject.Command command, CancellationToken cancellationToken = default) =>
        (await CloseForSubjectAsync(command.Subject, command.Reason, cancellationToken).ConfigureAwait(false)) is Ok<int>(var closed)
            ? new CloseNotificationsForSubject.Response(closed)
            : throw new InvalidOperationException("The recording closes every subject.");

    public Task<Result<NotificationAnswer?>> Handle(GetNotificationAnswer.Query query, CancellationToken cancellationToken = default) =>
        GetAnswerAsync(query.NotificationId, cancellationToken);

    private readonly List<(NotificationSubject Subject, string Reason)> _closed = [];
    private readonly List<(Guid Id, NotificationDraft Draft)> _published = [];
    private readonly List<(Guid Id, string? Reason)> _closedById = [];
    private readonly List<ChangeSet?> _publishedUnder = [];
    private readonly Lock _gate = new();

    /// <summary>Thrown from <see cref="CloseForSubjectAsync"/> and <see cref="PublishAsync"/>
    /// when set, so a test can show the boundary's own write does not depend on them.</summary>
    public Exception? Fails { get; set; }

    /// <summary>Every subject closed so far, in order.</summary>
    public IReadOnlyList<(NotificationSubject Subject, string Reason)> Closed
    {
        get
        {
            lock (_gate) return [.. _closed];
        }
    }

    /// <summary>Every notification published so far, with the id it was given, in order.</summary>
    public IReadOnlyList<(Guid Id, NotificationDraft Draft)> Published
    {
        get
        {
            lock (_gate) return [.. _published];
        }
    }

    /// <summary>Every notification closed by its id so far, with its reason, in order.</summary>
    public IReadOnlyList<(Guid Id, string? Reason)> ClosedById
    {
        get
        {
            lock (_gate) return [.. _closedById];
        }
    }

    /// <summary>The change set current at each publish (local ADR 0086 §7), in order: what
    /// the entry point that published named, or null when it named none.</summary>
    public IReadOnlyList<ChangeSet?> PublishedUnder
    {
        get
        {
            lock (_gate) return [.. _publishedUnder];
        }
    }

    public Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default)
    {
        if (Fails is { } failure) throw failure;

        var id = draft.Id ?? Guid.NewGuid();
        lock (_gate)
        {
            _published.Add((id, draft));
            _publishedUnder.Add(ChangeContext.Current);
        }

        return Task.FromResult(Result.Success(id));
    }

    public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default)
    {
        lock (_gate) _closedById.Add((notificationId, reason));
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default)
    {
        if (Fails is { } failure) throw failure;

        lock (_gate) _closed.Add((subject, reason));
        return Task.FromResult(Result.Success(1));
    }

    public Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success<NotificationAnswer?>(null));
}
