using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.AzureFoundry;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.Adapters;

/// <summary>
/// Wires the adapters that answer the Inbox's ports from Azure Foundry (local ADR
/// 0074 §2): the plan drafter, the triage advisor (local ADR 0023) and the recording
/// transcriber (local ADR 0049).
/// </summary>
/// <remarks>
/// <para>
/// A host calls this after registering the Foundry clients the adapters hold —
/// <c>AddAzureFoundryChatClient()</c> and a transcription client — and
/// <c>AzureFoundrySettingsStore</c>. A host that wants a stand-in for one of them
/// replaces its registration after this call.
/// </para>
/// <para>
/// The drafter and the advisor take <paramref name="windowStateLifetime"/>, as
/// long-lived as the window's state that reaches them through <c>IInboxItems</c>.
/// The transcriber is a singleton, because the Inbox's background worker resolves
/// it from the root provider.
/// </para>
/// </remarks>
public static class InboxAdaptersRegistration
{
    public static IServiceCollection AddInboxAdapters(this IServiceCollection services, ServiceLifetime windowStateLifetime)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Add(new ServiceDescriptor(typeof(IInboxPlanDrafter), typeof(AzureFoundryInboxPlanDrafter), windowStateLifetime));
        services.Add(new ServiceDescriptor(typeof(IInboxTriageAdvisor), typeof(AzureFoundryInboxTriageAdvisor), windowStateLifetime));
        services.AddSingleton<IInboxRecordingTranscriber, AzureFoundryInboxRecordingTranscriber>();

        return services;
    }
}
