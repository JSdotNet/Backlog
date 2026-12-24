using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Mcp;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Notifications.Extensions;

/// <summary>Which part an instance plays for the notifications it sees
/// (<c>.devbook/domain/notifications/domain.md#owner-instance</c>).</summary>
public enum NotificationsRole
{
    /// <summary>A desktop: owns and writes the notifications it publishes.</summary>
    Owner,

    /// <summary>The phone: shows notifications and never publishes or changes one.</summary>
    Viewer
}

/// <summary>
/// The module's composition root (local ADR 0085 §6). Registers every use case's handler under its handler
/// interface — transient, as the sync loop and the startup pass send from the root provider and each takes
/// only singletons — the one write gate they share, and <see cref="INotificationChangeNotice"/>, raised from
/// the aggregate's <see cref="NotificationUpdated"/> after the commit. Each context adds its handler with
/// <see cref="AddNotificationAnswerHandler{THandler}"/> and its probe with
/// <see cref="AddNotificationSubjectProbe{TProbe}"/>. An owner needs <see cref="INotificationRepository"/> —
/// whose adapter answers <see cref="INotificationReads"/> too — and <see cref="IDeviceIdentitySource"/>, and
/// starts <see cref="NotificationsStartup"/> once built; as a viewer every write and status read is refused
/// with <c>notifications.viewer_only</c>.
/// </summary>
public static class NotificationsModuleRegistration
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, NotificationsRole role = NotificationsRole.Owner)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (role is not (NotificationsRole.Owner or NotificationsRole.Viewer))
            throw new ArgumentOutOfRangeException(nameof(role), role, "An instance is an owner or a viewer.");

        services.TryAddSingleton(TimeProvider.System);

        // The handlers are added, not tried, as each comes wrapped in its pipeline: a second call adds
        // none of them twice, as it adds nothing else twice.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>))) return services;

        services.TryAddSingleton(sp => new NotificationsInstance(role, sp.GetService<IDeviceIdentitySource>()));

        // The gate that makes the first valid reply win, one per process: every write handler passes it.
        services.TryAddSingleton<NotificationWriteGate>();

        if (role == NotificationsRole.Viewer)
        {
            // A viewer holds no notification of its own; the handlers refuse before they reach the store.
            services.TryAddSingleton<NoNotificationStore>();
            services.TryAddSingleton<INotificationRepository>(sp => sp.GetRequiredService<NoNotificationStore>());
            services.TryAddSingleton<INotificationReads>(sp => sp.GetRequiredService<NoNotificationStore>());
        }
        else
        {
            // The host's store answers the read port over the same rows.
            services.TryAddSingleton(sp => sp.GetRequiredService<INotificationRepository>() as INotificationReads
                ?? throw new InvalidOperationException("The host's INotificationRepository answers INotificationReads too."));
        }

        services.TryAddSingleton(sp => new AnswerDelivery(
            sp.GetServices<INotificationAnswerHandler>(),
            sp.GetRequiredService<INotificationRepository>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILogger<AnswerDelivery>>()));

        // What every committed command that stored a notification raises, once per notification, after the
        // commit (local ADR 0086 §6). A singleton: the screens subscribe once, and the writers send from
        // scopes of their own and from none. The event handler is transient, as the sync loop sends from
        // the root provider and its replies raise one.
        services.TryAddSingleton<NotificationChangeNotice>();
        services.TryAddSingleton<INotificationChangeNotice>(sp => sp.GetRequiredService<NotificationChangeNotice>());
        services.AddEventHandlers(handlers =>
            handlers.AddTransient<IDomainEventHandler<NotificationUpdated>, AnnounceNotificationChange>());

        // The metadata of the [ValidatableType] commands Notifications.Contracts publishes, which the pipeline's
        // validation step reads (local ADR 0085 §12).
        services.AddNotificationsContractsValidation();

        services.AddHandlers(handlers =>
        {
            handlers.AddTransient<ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>, PublishNotificationHandler>();
            handlers.AddTransient<ICommandHandler<CloseNotification.Command, Result>, CloseNotificationHandler>();
            handlers.AddTransient<ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>, CloseNotificationsForSubjectHandler>();
            handlers.AddTransient<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>, AcceptNotificationReplyHandler>();
            handlers.AddTransient<ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>>, AnswerNotificationHandler>();
            handlers.AddTransient<ICommandHandler<AcknowledgeNotification.Command, Result>, AcknowledgeNotificationHandler>();
            handlers.AddTransient<ICommandHandler<AcknowledgeNotificationReply.Command, Result>, AcknowledgeNotificationReplyHandler>();
            handlers.AddTransient<ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response>, ReplayNotificationAnswersHandler>();
            handlers.AddTransient<IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>>, GetNotificationAnswerHandler>();
            handlers.AddTransient<IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>>, GetNotificationStatusHandler>();
            handlers.AddTransient<IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>>, ListNotificationsHandler>();
            handlers.AddTransient<IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>, ListOpenNotificationsHandler>();
            handlers.AddTransient<IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>, GetNotificationSnapshotHandler>();
            handlers.AddTransient<IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>, ListSettledNotificationIdsHandler>();
            NotificationsMcpTools.AddToolHandlers(handlers);
        });

        // The parameter objects a caller that sends several of them takes: data only, each a handler. A
        // viewer has no centre of its own and nothing to carry, so only the writes it refuses.
        services.TryAddTransient<NotificationPublishing>();

        if (role == NotificationsRole.Viewer) return services;

        services.TryAddTransient<NotificationScreen>();
        services.TryAddTransient<NotificationSnapshotReads>();

        services.TryAddSingleton(sp => new NotificationsStartup(
            sp.GetRequiredService<INotificationRepository>(),
            sp.GetRequiredService<ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>>(),
            sp.GetRequiredService<IDeviceIdentitySource>(),
            sp.GetRequiredService<ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response>>(),
            sp.GetServices<INotificationSubjectProbe>(),
            sp.GetService<ILogger<NotificationsStartup>>()));

        return services;
    }

    /// <summary>Registers <typeparamref name="THandler"/> to receive the accepted answers to its
    /// source's questions. A singleton; registering the same type twice adds it once.</summary>
    public static IServiceCollection AddNotificationAnswerHandler<THandler>(this IServiceCollection services)
        where THandler : class, INotificationAnswerHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationAnswerHandler, THandler>());
        return services;
    }

    /// <summary>Registers <typeparamref name="TProbe"/> to say, at startup, whether a subject of
    /// its context still lives. A singleton; registering the same type twice adds it once.</summary>
    public static IServiceCollection AddNotificationSubjectProbe<TProbe>(this IServiceCollection services)
        where TProbe : class, INotificationSubjectProbe
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationSubjectProbe, TProbe>());
        return services;
    }
}
