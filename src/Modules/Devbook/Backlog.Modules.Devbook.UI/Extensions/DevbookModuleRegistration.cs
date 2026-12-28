using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Devbook.FileSystem.Documents;
using Backlog.Modules.Devbook.FileSystem.Instructions;
using Backlog.Modules.Devbook.Roslyn;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Extensions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook.Extensions;

/// <summary>
/// Wires the Devbook context's own services: area providers and stores, the menu, scope
/// and source selection, the chapter writer, instruction-source discovery, and the two
/// consumers of the Copilot launcher.
/// </summary>
/// <remarks>What differs between the desktop heads is a parameter, never a branch. The
/// host registers the module's adapters first, such as <see cref="IDevbookFolderSource"/>,
/// <see cref="GitHubSettingsStore"/>, <see cref="IAppFeatureSettings"/> and <see cref="IFolderEditorLauncher"/>.</remarks>
public static class DevbookModuleRegistration
{
    /// <param name="services">The container to register into.</param>
    /// <param name="copilotCliLauncher">The launcher the Devbook's "open in Copilot
    /// CLI" offers start through. A head on the person's machine starts the CLI; a
    /// host that may not start a process passes one that says so when pressed.</param>
    /// <param name="domainStoreLifetime">How long one <see cref="DomainDevbookStore"/>
    /// lives: the window's lifetime. Scoped in a host with a window or a circuit per
    /// reader, as both desktop heads are, so two readers never share one store's
    /// state; a singleton only in a host that can never show two.</param>
    public static IServiceCollection AddDevbookModule(
        this IServiceCollection services,
        Func<IServiceProvider, ICopilotCliLauncher> copilotCliLauncher,
        ServiceLifetime domainStoreLifetime)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(copilotCliLauncher);

        // The writes the panes send and the MCP tools' handlers, each in its pipeline.
        services.AddDevbookUseCases();

        services.AddSingleton<DesignDevbookProvider>();
        services.AddSingleton<AiDevbookProvider>();
        services.AddSingleton<TechnologyDevbookService>();
        // The adapters behind the atlas's graph-file fallback and the open-folder button:
        // disk only and the same in every host, so they are registered here rather than
        // with the adapters a host builds from its settings.
        services.AddSingleton<IDevbookGraphDocuments, DevbookGraphDocuments>();
        services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        services.AddSingleton<DevbookAtlasService>();
        services.AddSingleton<InstructionSourceDiscovery>();
        services.AddSingleton<DevbookMenu>();
        services.AddSingleton(sp => new DevbookCopilotCli(copilotCliLauncher(sp)));
        services.AddSingleton<DevbookScope>();
        // The Lobes atlas's one read, IDevbookLobesSource, is the personal
        // devbook's to register (local ADR 0092 §8); the takeover resolves it, so
        // a host that composes none draws an atlas with nothing to map.
        // One search over the Brain and every configured repository's devbook.
        // Built from what the host composed, so a host with no Brain or no model
        // gets a search without them.
        services.AddSingleton(DevbookUnifiedSearch.From);
        // The comparisons GitHub drew this session, shared by the branch overview
        // and the review so a branch compared for one is not compared for the other.
        services.AddSingleton<DevbookBranchComparisons>();
        // Every branch, what each changes in the devbook, and where the clone
        // stands: loaded once per repository per session when the pane opens. A
        // singleton so every window and the settings screen share the one load.
        services.AddSingleton<DevbookBranchOverview>();
        services.AddSingleton<DevbookUpdateService>();

        // Shared by the Devbook pane and the settings screen, and a singleton so
        // the branch list somebody fetched in one is already there in the other.
        services.AddSingleton<DevbookSourceSelection>();
        // Reviewing the branch the pane reads, commit by commit. A singleton
        // because what GitHub answered is kept for the session, in memory only.
        services.AddSingleton<DevbookBranchReview>();
        services.AddSingleton<DevbookFolderOpenService>();
        services.AddSingleton<Arc42DevbookStore>();
        // The C4 model beside the architecture chapters. Registered next to the
        // arc42 store because it answers the same scope question against the same
        // clone.
        services.AddSingleton<C4DevbookStore>();
        // The Code level of the C4 zoom navigation: a component's types read from its C#
        // source when the level is opened (local ADR 0090 §3). One reader per app,
        // because it remembers each folder until a file in it moves.
        services.AddSingleton<CSharpCodeReader>();
        services.AddSingleton<C4DevbookCode>();
        services.AddSingleton<DevbookChapterWriter>();
        // The scenario pages and their runs: what the menu marks, what a scenario
        // page shows above its body, and what a `scenario:` image resolves to. One
        // per app, since it only caches committed files and drops them when the
        // folder source says they moved.
        services.AddSingleton<DevbookScenarioStore>();
        // The trace table each repository's evidence source published: what the proof
        // mark beside a requirement's or invariant's heading reads. One per app, since
        // it keeps one table per repository and drops them when the folders move.
        services.AddSingleton<DevbookTraceStore>(sp => new DevbookTraceStore(sp.GetRequiredService<IDevbookFolderSource>()));
        services.Add(new ServiceDescriptor(
            typeof(DomainDevbookStore),
            sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()),
            domainStoreLifetime));
        // The Quality tab's reading of each repository, kept while its trace and files
        // stand. As long-lived as the domain store it reads through.
        services.Add(new ServiceDescriptor(
            typeof(DevbookQualityStore),
            sp => new DevbookQualityStore(
                sp.GetRequiredService<DomainDevbookStore>(),
                sp.GetService<DevbookTraceStore>(),
                sp.GetService<DevbookScenarioStore>(),
                sp.GetService<IDevbookFolderSource>()),
            domainStoreLifetime));

        return services;
    }
}
