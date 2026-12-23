using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Events.AzureMaps;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Insights.Claude;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.GitHub;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Desktop.Composition;

/// <summary>
/// The ports the desktop shell's screens read and write its stores through (local ADR 0085 §5),
/// each answered by the adapter its owner keeps, over the store the host registered:
/// <list type="bullet">
/// <item>the workspace settings file, the backup, the change history's Clear, the checkpoints and
/// the shell's navigation file: kernel ports <c>Backlog.Infrastructure.FileSystem</c> answers;</item>
/// <item>the Claude accounts: Insights' <see cref="IClaudeAccounts"/>;</item>
/// <item>the pull request pins, the registry the pane reads and the feedback report's issue:
/// Repositories' <see cref="IPullRequestPins"/>, <see cref="IPullRequestRepositories"/> and
/// <see cref="IIssueFiling"/>;</item>
/// <item>the Brain card and the map key: the Brain's <see cref="IBrainFolderCard"/> and Events'
/// <see cref="IEventMapKey"/>.</item>
/// </list>
/// </summary>
/// <remarks>
/// Every port is added only where none is yet, as a singleton, and forwards to the store when first asked for, so
/// a host — or a test — that registers the stores in any order and calls this once gets every
/// port whose store it registered. A port over a store the host left out answers null, which is
/// what a screen that reads it optionally already expects.
/// </remarks>
public static class ShellStorePortsRegistration
{
    /// <summary>Adds the shell's store ports over the stores registered on <paramref name="services"/>.</summary>
    public static IServiceCollection AddShellStorePorts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        Forward<IShellNavigation, ShellNavigationStore>(services);
        Forward<IWorkspaceStorage, WorkspaceSettingsStore>(services);
        Forward<IDesktopHostSettings, WorkspaceSettingsStore>(services);
        Forward<IStorageBackup, BackupWorker>(services);
        Forward<IChangeHistoryCleanup, ChangeHistoryWorker>(services);
        Forward<IAgentCheckpoints, AgentCheckpoints>(services);
        Forward<IEventMapKey, AzureMapsSettingsStore>(services);
        Forward<IBrainFolderCard, BrainFolderSetup>(services);

        services.TryAddSingleton<IClaudeAccounts>(sp =>
            sp.GetService<ClaudeSettingsStore>() is { } claude
                ? new ClaudeAccounts(claude, sp.GetService<IClaudeAccountProbe>())
                : null!);
        services.TryAddSingleton<IPullRequestPins>(sp =>
            sp.GetService<PullRequestPinsStore>() is { } pins ? new GitHubPullRequestPins(pins) : null!);
        services.TryAddSingleton<IPullRequestRepositories>(sp =>
            sp.GetService<GitHubIntegration>() is { } gitHub ? new GitHubPullRequestRepositories(gitHub) : null!);
        services.TryAddSingleton<IIssueFiling>(sp =>
            sp.GetService<GitHubIntegration>() is { } gitHub ? new GitHubIssueFiling(gitHub) : null!);

        return services;
    }

    /// <summary>The port answered by the very store the host registered. A singleton, as every
    /// store here is: a transient factory would hand a disposable store such as the backup worker
    /// to the asking scope, which disposes it when a window or circuit closes.</summary>
    private static void Forward<TPort, TStore>(IServiceCollection services)
        where TPort : class
        where TStore : class, TPort =>
        services.TryAddSingleton<TPort>(sp => sp.GetService<TStore>()!);
}
