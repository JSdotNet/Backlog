using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;
using Backlog.Modules.Devbook.Adapters.FileSystem.Documents;
using Backlog.Modules.Devbook.Adapters.FileSystem.Instructions;
using Backlog.Modules.Devbook.Adapters.Roslyn;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook.Extensions;

/// <summary>
/// Wires the Devbook context's own services: the area providers and stores the
/// panels read, the menu, scope and source selection the pane is built on, the
/// chapter writer, the instruction-source discovery, and the two consumers of the
/// Copilot launcher.
/// </summary>
/// <remarks>
/// <para>
/// Both desktop heads used to register these line by line, and the two copies had
/// drifted (issue #738). What genuinely differs between the heads is a parameter
/// here, never a branch: which Copilot launcher the host may start, and how long
/// one reader's domain store lives.
/// </para>
/// <para>
/// The adapters behind the module's ports are the host's to compose, not this
/// project's: a host registers <see cref="IDevbookFolderSource"/>,
/// <see cref="GitHubSettingsStore"/>, <see cref="IAppFeatureSettings"/> and an
/// <see cref="IFolderEditorLauncher"/> before resolving anything registered here.
/// <c>AddDesktopComposition</c> does that for both desktop heads and calls this.
/// </para>
/// </remarks>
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

        services.AddSingleton<DesignDevbookProvider>();
        services.AddSingleton<AiDevbookProvider>();
        services.AddSingleton<TechnologyDevbookService>();
        services.AddSingleton<DevbookAtlasService>();
        services.AddSingleton<InstructionSourceDiscovery>();
        services.AddSingleton<DevbookMenu>();
        services.AddSingleton(sp => new DevbookCopilotCli(copilotCliLauncher(sp)));
        services.AddSingleton<DevbookScope>();
        // The Lobes atlas's one read, IDevbookLobesSource, is the personal
        // devbook's to register (local ADR 0040 §2); the takeover resolves it, so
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
        // source when the level is opened (local ADR 0046 §3). One reader per app,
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

        return services;
    }
}
