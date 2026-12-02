using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Infrastructure.FileSystem.Inbox;

/// <summary>
/// The cross-context joins the Inbox takes part in, answered by adapters that
/// may see both contexts: an inbox item becomes backlog entries
/// (<see cref="IInboxBacklogTarget"/> over <see cref="ITaskItems"/>), and the
/// backlog's tags are offered to the inbox's picker
/// (<see cref="IBacklogTagSource"/> over the same port), its open tasks to
/// a batch's dependency proposal (<see cref="IInboxTaskReferences"/>, the same),
/// and its open plans to "Add to an existing plan…" (<see cref="IBacklogPlanSource"/>,
/// over the same port and the plan's).
/// <para>
/// Registered here — in one place both hosts call — so the lifetime cannot
/// drift between the desktop app and the web harness. All four capture a
/// service the Tasks module registers as <c>Scoped</c>, so they must be
/// <c>Scoped</c> too: a singleton over a scoped dependency is a captive
/// dependency that a validating root provider refuses to build.
/// </para>
/// <para>
/// The Inbox's other outward port, <see cref="IInboxPlanDrafter"/>, is not
/// here. It is answered by the Azure Foundry adapter, which a host registers
/// beside that adapter's chat client — and may leave out, in which case the
/// module answers <c>inbox.plan.not_configured</c>.
/// </para>
/// </summary>
public static class InboxCrossContextAdapterRegistration
{
    /// <summary>
    /// Registers the inbox cross-context adapters. Call after
    /// <c>AddTasksModule</c>, which supplies the scoped port they capture.
    /// </summary>
    public static IServiceCollection AddInboxCrossContextAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IInboxBacklogTarget, InboxBacklogTarget>();
        services.AddScoped<IBacklogTagSource, InboxBacklogTagSource>();
        services.AddScoped<IInboxTaskReferences, InboxTaskReferences>();
        services.AddScoped<IBacklogPlanSource, InboxBacklogPlanSource>();

        // To Brain: refused in words, and nothing written, until a host composes
        // the Brain — Backlog.Modules.Brain.Adapters' registration then replaces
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
