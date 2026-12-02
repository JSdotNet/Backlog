using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.AzureFoundry;
using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        services.AddScoped<IInboxBacklogTarget, InboxBacklogTarget>();
        services.AddScoped<IBacklogTagSource, InboxBacklogTagSource>();
        services.AddScoped<IInboxTaskReferences, InboxTaskReferences>();
        services.AddScoped<IBacklogPlanSource, InboxBacklogPlanSource>();

        // To Brain: refused in words, and nothing written, until a host composes
        // the Brain — Backlog.Infrastructure.Brain's registration then replaces
        // this with the target over the Brain's note writer (local ADR 0040).
        services.TryAddScoped<IInboxBrainTarget, NoBrainTarget>();

        // To Event, over Events' published contract and its flag. Both optional:
        // a host that composed neither leaves the route withdrawn.
        services.TryAddScoped<IInboxEventTarget>(sp =>
            new InboxEventTarget(sp.GetService<IKnowledgeEvents>(), sp.GetService<IAppFeatureSettings>()));

        // Where an item's files are kept: under the workspace's inbox folder,
        // read per call so a moved workspace takes them along. A singleton,
        // because the sync loop's intake resolves it from the root provider; the
        // settings store it reads is one too. Not a join between contexts, but
        // registered with them because both hosts that call this own a workspace.
        services.TryAddSingleton<IInboxAttachmentFiles>(sp =>
            new WorkspaceInboxAttachmentFiles(() => sp.GetRequiredService<WorkspaceSettingsStore>().InboxDirectory));

        // The recordings transcribed here, beside those files and for the same reasons
        // (local ADR 0049 §1): the background worker resolves it from the root provider.
        services.TryAddSingleton<IInboxTranscriptionRecords>(sp =>
            new FileInboxTranscriptionRecords(() => sp.GetRequiredService<WorkspaceSettingsStore>().InboxDirectory));

        return services;
    }
}
