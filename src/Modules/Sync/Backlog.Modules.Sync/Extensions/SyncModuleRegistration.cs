using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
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

        // The metadata of this module's own [ValidatableType] commands, which the pipeline's validation
        // step reads (local ADR 0085 §12). Called here, as the generator registers the metadata of the
        // assembly whose code calls AddValidation.
        services.AddValidation();

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<ICommandHandler<RegisterFirstDevice.Command, Result<DeviceRegistrationResponse>>, RegisterFirstDevice.Handler>();
            handlers.AddScoped<ICommandHandler<StartEnrolment.Command, Result<EnrolmentStartResponse>>, StartEnrolment.Handler>();
            handlers.AddScoped<ICommandHandler<CompleteOwnerSignIn.Command, Result<Uri>>, CompleteOwnerSignIn.Handler>();
            handlers.AddScoped<ICommandHandler<IssuePairingCode.Command, Result<PairingCodeResponse>>, IssuePairingCode.Handler>();
            handlers.AddScoped<ICommandHandler<RedeemPairingCode.Command, Result<DeviceRegistrationResponse>>, RedeemPairingCode.Handler>();
            handlers.AddScoped<ICommandHandler<IssueDeviceToken.Command, Result<DeviceTokenResponse>>, IssueDeviceToken.Handler>();
            handlers.AddScoped<IQueryHandler<DescribeOwner.Query, Result<DeviceStatusResponse>>, DescribeOwner.Handler>();
            handlers.AddScoped<IQueryHandler<ListDevices.Query, Result<DeviceListResponse>>, ListDevices.Handler>();
            handlers.AddScoped<ICommandHandler<RevokeDevice.Command, Result>, RevokeDevice.Handler>();
            handlers.AddScoped<ICommandHandler<PushTasks.Command, Result<PushTasksResponse>>, PushTasks.Handler>();
            handlers.AddScoped<IQueryHandler<PullTasks.Query, Result<PullTasksResponse>>, PullTasks.Handler>();
            handlers.AddScoped<ICommandHandler<PushSessions.Command, Result<PushSessionsResponse>>, PushSessions.Handler>();
            handlers.AddScoped<IQueryHandler<PullSessions.Query, Result<PullSessionsResponse>>, PullSessions.Handler>();
            handlers.AddScoped<ICommandHandler<PushAnnotations.Command, Result<PushAnnotationsResponse>>, PushAnnotations.Handler>();
            handlers.AddScoped<IQueryHandler<PullAnnotations.Query, Result<PullAnnotationsResponse>>, PullAnnotations.Handler>();
            handlers.AddScoped<ICommandHandler<PushDevbookSubjects.Command, Result<PushDevbookSubjectsResponse>>, PushDevbookSubjects.Handler>();
            handlers.AddScoped<IQueryHandler<PullDevbookSubjects.Query, Result<PullDevbookSubjectsResponse>>, PullDevbookSubjects.Handler>();
            handlers.AddScoped<ICommandHandler<PushFactoryConfigurations.Command, Result<PushFactoryConfigurationsResponse>>, PushFactoryConfigurations.Handler>();
            handlers.AddScoped<IQueryHandler<PullFactoryConfigurations.Query, Result<PullFactoryConfigurationsResponse>>, PullFactoryConfigurations.Handler>();
            handlers.AddScoped<ICommandHandler<PushKnowledgeEvents.Command, Result<PushKnowledgeEventsResponse>>, PushKnowledgeEvents.Handler>();
            handlers.AddScoped<IQueryHandler<PullKnowledgeEvents.Query, Result<PullKnowledgeEventsResponse>>, PullKnowledgeEvents.Handler>();
            handlers.AddScoped<ICommandHandler<PushNotifications.Command, Result<PushNotificationsResponse>>, PushNotifications.Handler>();
            handlers.AddScoped<IQueryHandler<PullNotifications.Query, Result<PullNotificationsResponse>>, PullNotifications.Handler>();
            handlers.AddScoped<ICommandHandler<PostNotificationReply.Command, Result<PostNotificationReplyResponse>>, PostNotificationReply.Handler>();
            handlers.AddScoped<IQueryHandler<ListNotificationReplies.Query, Result<PullNotificationRepliesResponse>>, ListNotificationReplies.Handler>();
            handlers.AddScoped<ICommandHandler<DeleteNotificationReply.Command, Result>, DeleteNotificationReply.Handler>();
            handlers.AddScoped<IQueryHandler<NegotiateNotificationNudge.Query, Result<NotificationNudgeNegotiateResponse>>, NegotiateNotificationNudge.Handler>();
            handlers.AddScoped<ICommandHandler<RegisterPushInstallation.Command, Result<RegisterPushInstallationResponse>>, RegisterPushInstallation.Handler>();
            handlers.AddScoped<IQueryHandler<ListInbox.Query, Result<IReadOnlyList<InboxItem>>>, ListInbox.Handler>();
            handlers.AddScoped<ICommandHandler<CaptureInboxItem.Command, Result<CaptureInboxItem.Response>>, CaptureInboxItem.Handler>();
            handlers.AddScoped<ICommandHandler<AcknowledgeInboxItem.Command, Result>, AcknowledgeInboxItem.Handler>();
            handlers.AddScoped<ICommandHandler<EditCapture.Command, Result<InboxItem>>, EditCapture.Handler>();
            handlers.AddScoped<ICommandHandler<StoreAttachment.Command, Result<StoreAttachment.Response>>, StoreAttachment.Handler>();
            handlers.AddScoped<IQueryHandler<ReadAttachment.Query, Result<AttachmentContent>>, ReadAttachment.Handler>();

            // The remote connector's authorization server (local ADR 0093 §19).
            handlers.AddScoped<ICommandHandler<StartConnectorAuthorization.Command, Result<Uri>>, StartConnectorAuthorization.Handler>();
            handlers.AddScoped<ICommandHandler<CompleteConnectorSignIn.Command, Result<CompleteConnectorSignIn.Response>>, CompleteConnectorSignIn.Handler>();
            handlers.AddScoped<IQueryHandler<DescribeConnectorConsent.Query, Result<DescribeConnectorConsent.Response>>, DescribeConnectorConsent.Handler>();
            handlers.AddScoped<ICommandHandler<DecideConnectorConsent.Command, Result<Uri>>, DecideConnectorConsent.Handler>();
            handlers.AddScoped<ICommandHandler<ExchangeAuthorizationCode.Command, Result<ConnectorTokenResponse>>, ExchangeAuthorizationCode.Handler>();
            handlers.AddScoped<ICommandHandler<RefreshConnectorToken.Command, Result<ConnectorTokenResponse>>, RefreshConnectorToken.Handler>();
            handlers.AddScoped<IQueryHandler<DescribeConnector.Query, Result<ConnectorStatusResponse>>, DescribeConnector.Handler>();
            handlers.AddScoped<ICommandHandler<CreateConnectorSecret.Command, Result<ConnectorSecretResponse>>, CreateConnectorSecret.Handler>();
            handlers.AddScoped<ICommandHandler<RevokeConnectorSecret.Command, Result>, RevokeConnectorSecret.Handler>();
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
