using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Storage;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Brain.UI.Extensions;

/// <summary>
/// The Brain module's one registration (guideline ADR 0003): its adapters and the
/// mode it adds to the Devbook pane (local ADR 0092 §8). Called once, from the
/// shared desktop composition; a head adds only what is its own — the folder
/// picker and starting the folder watch.
/// </summary>
public static class BrainModuleRegistration
{
    /// <summary>The id the journal's quick jot is registered under as a
    /// <see cref="ShellOverlay"/>.</summary>
    public const string QuickJotOverlayId = "brain-quick-jot";

    /// <summary>The Brain's adapters, its use cases and its mode on the Devbook pane.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="settings">The Brain folder setting's store, which each head
    /// places where it keeps its own settings.</param>
    public static IServiceCollection AddBrainModule(this IServiceCollection services, Func<IServiceProvider, BrainSettingsStore> settings)
    {
        services.AddBrainAdapters(settings);
        return services.AddBrainPane();
    }

    /// <summary>The UI half alone, for a host or test that registers the Brain's
    /// ports itself. The mode resolves the source when it is first asked for, so
    /// it answers through whichever source is registered last.</summary>
    public static IServiceCollection AddBrainPane(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The writes the screens send (local ADR 0085 §6), over whichever stores are registered:
        // the adapters' in a host, a test's own otherwise. Once, however often this runs.
        services.AddBrainUseCases();

        services.TryAddSingleton(sp => new BrainAtlas(sp.GetRequiredService<IDevbookFolderSource>()));
        services.TryAddSingleton<IDevbookPaneMode>(sp => new BrainPaneMode(sp, sp.GetRequiredService<IDevbookPersonalSource>()));
        // Ctrl+J from anywhere: the journal's quick jot, rendered by the shell's
        // layout outside every page (local ADR 0092 §15). It draws nothing in a host
        // that composes no journal.
        // Once, however often this runs: overlays are many, one per id.
        if (!services.Any(descriptor => descriptor.ImplementationInstance is ShellOverlay { Id: QuickJotOverlayId }))
        {
            services.AddSingleton(new ShellOverlay(QuickJotOverlayId, typeof(BrainQuickJot)));
        }

        // The Lobes atlas over the Brain and every registered devbook; without it
        // the atlas says there is nothing to map.
        services.TryAddSingleton<IDevbookLobesSource>(sp => new BrainLobesSource(
            sp.GetRequiredService<DevbookAtlasService>(),
            sp.GetRequiredService<BrainAtlas>(),
            sp.GetRequiredService<DevbookScope>(),
            sp));
        return services;
    }
}
