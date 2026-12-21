using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Features.AcknowledgeInboxItem;
using Backlog.Modules.Sync.Features.Connector;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.DeleteNotificationReply;
using Backlog.Modules.Sync.Features.DescribeOwner;
using Backlog.Modules.Sync.Features.EditCapture;
using Backlog.Modules.Sync.Features.Devices;
using Backlog.Modules.Sync.Features.IssueDeviceToken;
using Backlog.Modules.Sync.Features.Enrolment;
using Backlog.Modules.Sync.Features.IssuePairingCode;
using Backlog.Modules.Sync.Features.ListInbox;
using Backlog.Modules.Sync.Features.ListNotificationReplies;
using Backlog.Modules.Sync.Features.NegotiateNotificationNudge;
using Backlog.Modules.Sync.Features.PostNotificationReply;
using Backlog.Modules.Sync.Features.PullAnnotations;
using Backlog.Modules.Sync.Features.PullDevbookSubjects;
using Backlog.Modules.Sync.Features.PullFactoryConfigurations;
using Backlog.Modules.Sync.Features.PullKnowledgeEvents;
using Backlog.Modules.Sync.Features.PullNotifications;
using Backlog.Modules.Sync.Features.PullSessions;
using Backlog.Modules.Sync.Features.PullTasks;
using Backlog.Modules.Sync.Features.PushAnnotations;
using Backlog.Modules.Sync.Features.PushDevbookSubjects;
using Backlog.Modules.Sync.Features.PushFactoryConfigurations;
using Backlog.Modules.Sync.Features.PushKnowledgeEvents;
using Backlog.Modules.Sync.Features.PushNotifications;
using Backlog.Modules.Sync.Features.PushSessions;
using Backlog.Modules.Sync.Features.PushTasks;
using Backlog.Modules.Sync.Features.ReadAttachment;
using Backlog.Modules.Sync.Features.RedeemPairingCode;
using Backlog.Modules.Sync.Features.RegisterPushInstallation;
using Backlog.Modules.Sync.Features.RegisterFirstDevice;
using Backlog.Modules.Sync.Features.StoreAttachment;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Sync.Extensions;

/// <summary>
/// The module's composition root. A host calls this once and gets every device
/// use case the Sync context offers.
/// <para>
/// <see cref="IDeviceTokenIssuer"/> is deliberately not registered here: the host that
/// validates the tokens holds the signing key, so signing and validating cannot disagree.
/// </para>
/// </summary>
public static class SyncModuleRegistration
{
    public static IServiceCollection AddSyncModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<ICommandHandler<RegisterFirstDeviceCommand, Result<DeviceRegistrationResponse>>, RegisterFirstDeviceCommandHandler>();
            handlers.AddScoped<ICommandHandler<StartEnrolmentCommand, Result<EnrolmentStartResponse>>, StartEnrolmentCommandHandler>();
            handlers.AddScoped<ICommandHandler<CompleteOwnerSignInCommand, Result<Uri>>, CompleteOwnerSignInCommandHandler>();
            handlers.AddScoped<ICommandHandler<IssuePairingCodeCommand, Result<PairingCodeResponse>>, IssuePairingCodeCommandHandler>();
            handlers.AddScoped<ICommandHandler<RedeemPairingCodeCommand, Result<DeviceRegistrationResponse>>, RedeemPairingCodeCommandHandler>();
            handlers.AddScoped<ICommandHandler<IssueDeviceTokenCommand, Result<DeviceTokenResponse>>, IssueDeviceTokenCommandHandler>();
            handlers.AddScoped<IQueryHandler<DescribeOwnerQuery, Result<DeviceStatusResponse>>, DescribeOwnerQueryHandler>();
            handlers.AddScoped<IQueryHandler<ListDevicesQuery, Result<DeviceListResponse>>, ListDevicesQueryHandler>();
            handlers.AddScoped<ICommandHandler<RevokeDeviceCommand, Result>, RevokeDeviceCommandHandler>();
            handlers.AddScoped<ICommandHandler<PushTasksCommand, Result<PushTasksResponse>>, PushTasksCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullTasksQuery, Result<PullTasksResponse>>, PullTasksQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushSessionsCommand, Result<PushSessionsResponse>>, PushSessionsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullSessionsQuery, Result<PullSessionsResponse>>, PullSessionsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushAnnotationsCommand, Result<PushAnnotationsResponse>>, PushAnnotationsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullAnnotationsQuery, Result<PullAnnotationsResponse>>, PullAnnotationsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushDevbookSubjectsCommand, Result<PushDevbookSubjectsResponse>>, PushDevbookSubjectsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullDevbookSubjectsQuery, Result<PullDevbookSubjectsResponse>>, PullDevbookSubjectsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushFactoryConfigurationsCommand, Result<PushFactoryConfigurationsResponse>>, PushFactoryConfigurationsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullFactoryConfigurationsQuery, Result<PullFactoryConfigurationsResponse>>, PullFactoryConfigurationsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushKnowledgeEventsCommand, Result<PushKnowledgeEventsResponse>>, PushKnowledgeEventsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullKnowledgeEventsQuery, Result<PullKnowledgeEventsResponse>>, PullKnowledgeEventsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PushNotificationsCommand, Result<PushNotificationsResponse>>, PushNotificationsCommandHandler>();
            handlers.AddScoped<IQueryHandler<PullNotificationsQuery, Result<PullNotificationsResponse>>, PullNotificationsQueryHandler>();
            handlers.AddScoped<ICommandHandler<PostNotificationReplyCommand, Result<PostNotificationReplyResponse>>, PostNotificationReplyCommandHandler>();
            handlers.AddScoped<IQueryHandler<ListNotificationRepliesQuery, Result<PullNotificationRepliesResponse>>, ListNotificationRepliesQueryHandler>();
            handlers.AddScoped<ICommandHandler<DeleteNotificationReplyCommand, Result>, DeleteNotificationReplyCommandHandler>();
            handlers.AddScoped<IQueryHandler<NegotiateNotificationNudgeQuery, Result<NotificationNudgeNegotiateResponse>>, NegotiateNotificationNudgeQueryHandler>();
            handlers.AddScoped<ICommandHandler<RegisterPushInstallationCommand, Result<RegisterPushInstallationResponse>>, RegisterPushInstallationCommandHandler>();
            handlers.AddScoped<IQueryHandler<ListInboxQuery, Result<IReadOnlyList<InboxItem>>>, ListInboxQueryHandler>();
            handlers.AddScoped<ICommandHandler<CaptureInboxItemCommand, Result<CaptureOutcome>>, CaptureInboxItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<AcknowledgeInboxItemCommand, Result>, AcknowledgeInboxItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<EditCaptureCommand, Result<InboxItem>>, EditCaptureCommandHandler>();
            handlers.AddScoped<ICommandHandler<StoreAttachmentCommand, Result<StoreAttachmentOutcome>>, StoreAttachmentCommandHandler>();
            handlers.AddScoped<IQueryHandler<ReadAttachmentQuery, Result<AttachmentContent>>, ReadAttachmentQueryHandler>();

            // The remote connector's authorization server (local ADR 0093 §19).
            handlers.AddScoped<ICommandHandler<StartConnectorAuthorizationCommand, Result<Uri>>, StartConnectorAuthorizationCommandHandler>();
            handlers.AddScoped<ICommandHandler<CompleteConnectorSignInCommand, Result<ConnectorSignInOutcome>>, CompleteConnectorSignInCommandHandler>();
            handlers.AddScoped<IQueryHandler<DescribeConnectorConsentQuery, Result<ConnectorConsentPrompt>>, DescribeConnectorConsentQueryHandler>();
            handlers.AddScoped<ICommandHandler<DecideConnectorConsentCommand, Result<Uri>>, DecideConnectorConsentCommandHandler>();
            handlers.AddScoped<ICommandHandler<ExchangeAuthorizationCodeCommand, Result<ConnectorTokenResponse>>, ExchangeAuthorizationCodeCommandHandler>();
            handlers.AddScoped<ICommandHandler<RefreshConnectorTokenCommand, Result<ConnectorTokenResponse>>, RefreshConnectorTokenCommandHandler>();
            handlers.AddScoped<IQueryHandler<DescribeConnectorQuery, Result<ConnectorStatusResponse>>, DescribeConnectorQueryHandler>();
            handlers.AddScoped<ICommandHandler<CreateConnectorSecretCommand, Result<ConnectorSecretResponse>>, CreateConnectorSecretCommandHandler>();
            handlers.AddScoped<ICommandHandler<RevokeConnectorSecretCommand, Result>, RevokeConnectorSecretCommandHandler>();
        });

        services.AddScoped<CaptureAttachmentRelease>();

        services.TryAddSingleton<ICredentialHasher, Sha256CredentialHasher>();
        services.TryAddSingleton<IPairingCodeGenerator, RandomPairingCodeGenerator>();
        services.TryAddSingleton<IRegistrationCredentialGenerator, RandomRegistrationCredentialGenerator>();
        services.TryAddSingleton<IDeviceAssertionVerifier, EcdsaDeviceAssertionVerifier>();
        services.TryAddSingleton(TimeProvider.System);

        // Who may enrol (local ADR 0093 §15). The host registers the configured owner
        // and its GitHub sign-in first; without them enrolment signs nobody in, which
        // the host allows in Development only.
        services.TryAddSingleton(OwnerEnrolment.Open);
        services.TryAddSingleton<IGitHubOwnerSignIn, NoGitHubOwnerSignIn>();
        services.TryAddSingleton<IEnrolmentTicketStore, InMemoryEnrolmentTicketStore>();

        // The remote connector (local ADR 0093 §19). The host registers its configured
        // settings and token issuer first; without them nothing is authorized. The
        // short-lived steps stay in memory in a deployment too, as enrolment tickets do; the
        // client and its refresh tokens must outlive a restart, so a deployed host registers
        // durable stores before this call.
        services.TryAddSingleton(ConnectorSettings.Unconfigured);
        services.TryAddSingleton<IConnectorAuthorizationStore, InMemoryConnectorAuthorizationStore>();
        services.TryAddSingleton<IConnectorClientStore, InMemoryConnectorClientStore>();
        services.TryAddSingleton<IConnectorRefreshTokenStore, InMemoryConnectorRefreshTokenStore>();

        // Singletons because the in-memory adapters are the store: a scoped
        // registration would give every request an empty one. TryAdd rather
        // than Add so a host can register the Cosmos-backed adapters before
        // this call and keep them — replacing the store is expected, and is
        // meant to be one line rather than a fork of this method.
        services.TryAddSingleton<IDeviceRegistry, InMemoryDeviceRegistry>();
        services.TryAddSingleton<IPairingCodeStore, InMemoryPairingCodeStore>();

        // The spent assertion ids (local ADR 0093 §16). In memory while the service
        // runs one replica; a restart forgets them, bounded by an assertion's five
        // minutes.
        services.TryAddSingleton<IAssertionReplayCache, InMemoryAssertionReplayCache>();

        services.TryAddSingleton<ITaskReplica, InMemoryTaskReplica>();
        services.TryAddSingleton<ISessionReplica, InMemorySessionReplica>();
        services.TryAddSingleton<IAnnotationReplica, InMemoryAnnotationReplica>();
        services.TryAddSingleton<IDevbookSubjectReplica, InMemoryDevbookSubjectReplica>();
        services.TryAddSingleton<IFactoryConfigurationReplica, InMemoryFactoryConfigurationReplica>();
        services.TryAddSingleton<IKnowledgeEventReplica, InMemoryKnowledgeEventReplica>();
        services.TryAddSingleton<INotificationReplica, InMemoryNotificationReplica>();
        services.TryAddSingleton<INotificationNudgeChannel, NoNotificationNudgeChannel>();
        services.TryAddSingleton<INotificationPushChannel, NoNotificationPushChannel>();
        services.TryAddSingleton<IAttachmentStore, InMemoryAttachmentStore>();

        return services;
    }
}
