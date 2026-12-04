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
using Backlog.Modules.Sync.Features.TranscribeDictation;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Sync.Extensions;

/// <summary>
/// The module's composition root. A host calls this once and gets every device
/// use case the Sync context offers.
/// <para>
/// <see cref="IDeviceTokenIssuer"/> is deliberately not registered here.
/// Minting a token means holding a signing key, and the host that validates
/// those tokens is the one that should hold it — registering an issuer here
/// would put the signing half in the module and the validating half in the
/// service, which is exactly how the two come to disagree.
/// </para>
/// </summary>
public static class SyncModuleRegistration
{
    public static IServiceCollection AddSyncModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ICommandHandler<RegisterFirstDeviceCommand, Result<DeviceRegistrationResponse>>, RegisterFirstDeviceCommandHandler>();
        services.AddScoped<ICommandHandler<StartEnrolmentCommand, Result<EnrolmentStartResponse>>, StartEnrolmentCommandHandler>();
        services.AddScoped<ICommandHandler<CompleteOwnerSignInCommand, Result<Uri>>, CompleteOwnerSignInCommandHandler>();
        services.AddScoped<ICommandHandler<IssuePairingCodeCommand, Result<PairingCodeResponse>>, IssuePairingCodeCommandHandler>();
        services.AddScoped<ICommandHandler<RedeemPairingCodeCommand, Result<DeviceRegistrationResponse>>, RedeemPairingCodeCommandHandler>();
        services.AddScoped<ICommandHandler<IssueDeviceTokenCommand, Result<DeviceTokenResponse>>, IssueDeviceTokenCommandHandler>();
        services.AddScoped<IQueryHandler<DescribeOwnerQuery, Result<DeviceStatusResponse>>, DescribeOwnerQueryHandler>();
        services.AddScoped<IQueryHandler<ListDevicesQuery, Result<DeviceListResponse>>, ListDevicesQueryHandler>();
        services.AddScoped<ICommandHandler<RevokeDeviceCommand, Result>, RevokeDeviceCommandHandler>();

        services.AddScoped<ICommandHandler<PushTasksCommand, Result<PushTasksResponse>>, PushTasksCommandHandler>();
        services.AddScoped<IQueryHandler<PullTasksQuery, Result<PullTasksResponse>>, PullTasksQueryHandler>();
        services.AddScoped<ICommandHandler<PushSessionsCommand, Result<PushSessionsResponse>>, PushSessionsCommandHandler>();
        services.AddScoped<IQueryHandler<PullSessionsQuery, Result<PullSessionsResponse>>, PullSessionsQueryHandler>();
        services.AddScoped<ICommandHandler<PushAnnotationsCommand, Result<PushAnnotationsResponse>>, PushAnnotationsCommandHandler>();
        services.AddScoped<IQueryHandler<PullAnnotationsQuery, Result<PullAnnotationsResponse>>, PullAnnotationsQueryHandler>();
        services.AddScoped<ICommandHandler<PushDevbookSubjectsCommand, Result<PushDevbookSubjectsResponse>>, PushDevbookSubjectsCommandHandler>();
        services.AddScoped<IQueryHandler<PullDevbookSubjectsQuery, Result<PullDevbookSubjectsResponse>>, PullDevbookSubjectsQueryHandler>();
        services.AddScoped<ICommandHandler<PushFactoryConfigurationsCommand, Result<PushFactoryConfigurationsResponse>>, PushFactoryConfigurationsCommandHandler>();
        services.AddScoped<IQueryHandler<PullFactoryConfigurationsQuery, Result<PullFactoryConfigurationsResponse>>, PullFactoryConfigurationsQueryHandler>();
        services.AddScoped<ICommandHandler<PushKnowledgeEventsCommand, Result<PushKnowledgeEventsResponse>>, PushKnowledgeEventsCommandHandler>();
        services.AddScoped<IQueryHandler<PullKnowledgeEventsQuery, Result<PullKnowledgeEventsResponse>>, PullKnowledgeEventsQueryHandler>();
        services.AddScoped<ICommandHandler<PushNotificationsCommand, Result<PushNotificationsResponse>>, PushNotificationsCommandHandler>();
        services.AddScoped<IQueryHandler<PullNotificationsQuery, Result<PullNotificationsResponse>>, PullNotificationsQueryHandler>();
        services.AddScoped<ICommandHandler<PostNotificationReplyCommand, Result<PostNotificationReplyResponse>>, PostNotificationReplyCommandHandler>();
        services.AddScoped<IQueryHandler<ListNotificationRepliesQuery, Result<PullNotificationRepliesResponse>>, ListNotificationRepliesQueryHandler>();
        services.AddScoped<ICommandHandler<DeleteNotificationReplyCommand, Result>, DeleteNotificationReplyCommandHandler>();
        services.AddScoped<IQueryHandler<NegotiateNotificationNudgeQuery, Result<NotificationNudgeNegotiateResponse>>, NegotiateNotificationNudgeQueryHandler>();
        services.AddScoped<ICommandHandler<RegisterPushInstallationCommand, Result<RegisterPushInstallationResponse>>, RegisterPushInstallationCommandHandler>();
        services.AddScoped<IQueryHandler<ListInboxQuery, Result<IReadOnlyList<InboxItem>>>, ListInboxQueryHandler>();
        services.AddScoped<ICommandHandler<CaptureInboxItemCommand, Result<CaptureOutcome>>, CaptureInboxItemCommandHandler>();
        services.AddScoped<ICommandHandler<AcknowledgeInboxItemCommand, Result>, AcknowledgeInboxItemCommandHandler>();
        services.AddScoped<ICommandHandler<EditCaptureCommand, Result<InboxItem>>, EditCaptureCommandHandler>();
        services.AddScoped<ICommandHandler<StoreAttachmentCommand, Result<StoreAttachmentOutcome>>, StoreAttachmentCommandHandler>();
        services.AddScoped<IQueryHandler<ReadAttachmentQuery, Result<AttachmentContent>>, ReadAttachmentQueryHandler>();
        services.AddScoped<ICommandHandler<TranscribeDictationCommand, Result<TranscriptionResponse>>, TranscribeDictationCommandHandler>();
        services.AddScoped<CaptureAttachmentRelease>();

        // The remote connector's authorization server (local ADR 0058 §8).
        services.AddScoped<ICommandHandler<StartConnectorAuthorizationCommand, Result<Uri>>, StartConnectorAuthorizationCommandHandler>();
        services.AddScoped<ICommandHandler<CompleteConnectorSignInCommand, Result<ConnectorSignInOutcome>>, CompleteConnectorSignInCommandHandler>();
        services.AddScoped<IQueryHandler<DescribeConnectorConsentQuery, Result<ConnectorConsentPrompt>>, DescribeConnectorConsentQueryHandler>();
        services.AddScoped<ICommandHandler<DecideConnectorConsentCommand, Result<Uri>>, DecideConnectorConsentCommandHandler>();
        services.AddScoped<ICommandHandler<ExchangeAuthorizationCodeCommand, Result<ConnectorTokenResponse>>, ExchangeAuthorizationCodeCommandHandler>();
        services.AddScoped<ICommandHandler<RefreshConnectorTokenCommand, Result<ConnectorTokenResponse>>, RefreshConnectorTokenCommandHandler>();
        services.AddScoped<IQueryHandler<DescribeConnectorQuery, Result<ConnectorStatusResponse>>, DescribeConnectorQueryHandler>();
        services.AddScoped<ICommandHandler<CreateConnectorSecretCommand, Result<ConnectorSecretResponse>>, CreateConnectorSecretCommandHandler>();
        services.AddScoped<ICommandHandler<RevokeConnectorSecretCommand, Result>, RevokeConnectorSecretCommandHandler>();

        services.TryAddSingleton<ICredentialHasher, Sha256CredentialHasher>();
        services.TryAddSingleton<IPairingCodeGenerator, RandomPairingCodeGenerator>();
        services.TryAddSingleton<IRegistrationCredentialGenerator, RandomRegistrationCredentialGenerator>();
        services.TryAddSingleton<IDeviceAssertionVerifier, EcdsaDeviceAssertionVerifier>();
        services.TryAddSingleton(TimeProvider.System);

        // Who may enrol (local ADR 0058 §1). The host registers the configured owner
        // and its GitHub sign-in first; without them enrolment signs nobody in, which
        // the host allows in Development only.
        services.TryAddSingleton(OwnerEnrolment.Open);
        services.TryAddSingleton<IGitHubOwnerSignIn, NoGitHubOwnerSignIn>();
        services.TryAddSingleton<IEnrolmentTicketStore, InMemoryEnrolmentTicketStore>();

        // The remote connector (local ADR 0058 §8). The host registers its configured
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

        // The spent assertion ids (local ADR 0058 §2). In memory while the service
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

        // No transcription service unless the host brings one (local ADR 0045 §3): the route
        // answers 503 and the phone dictates on the device.
        services.TryAddSingleton<IDictationTranscriber, NoDictationTranscriber>();

        return services;
    }
}
