using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;

namespace Backlog.HostComposition.UnitTests.PortGuard;

/// <summary>A decision that lets a port be called past the use cases.</summary>
/// <param name="Callers">The assemblies the decision covers; none listed means every one.</param>
internal sealed record AcceptedPort(string Reason, params string[] Callers);

/// <summary>
/// Ports a screen or module may call for good, each with the decision that says so. A port is listed
/// only when a decision record or chapter names it as a surface to call, or requires the act it
/// performs, and only for the callers that decision covers. A port that merely seems harmless, or that
/// a decision mentions without saying who may write through it, stays in <see cref="PortBaseline"/>.
/// </summary>
internal static class AcceptedPorts
{
    private static readonly AcceptedPort ShellStore =
        new("The shell reads and writes this store through its port (local ADR 0085 §5, the table of stores).", "Backlog.Desktop.UI");

    public static readonly IReadOnlyDictionary<Type, AcceptedPort> All = new Dictionary<Type, AcceptedPort>
    {
        [typeof(IAgentCheckpoints)] = ShellStore,
        [typeof(IBrainFolderCard)] = ShellStore,
        [typeof(IChangeHistoryCleanup)] = ShellStore,
        [typeof(IClaudeAccounts)] = ShellStore,
        [typeof(IDesktopHostSettings)] = ShellStore,
        [typeof(IEventMapKey)] = ShellStore,
        [typeof(IIssueFiling)] = ShellStore,
        [typeof(IShellNavigation)] = ShellStore,
        [typeof(IStorageBackup)] = ShellStore,
        [typeof(IWorkspaceStorage)] = ShellStore,
        [typeof(IPullRequestPins)] = new("The pull request pane keeps its pins through this port (local ADR 0085 §5, the table of stores).", "Backlog.Modules.Repositories.UI"),
        [typeof(IRepositoryFollowers)] = new("Repositories' own port to the modules downstream of it, answered by the shell with their handlers (local ADR 0085 §5).", "Backlog.Modules.Repositories.UI"),
        [typeof(IPullRequests)] = new("Repositories publishes it to every reader by exception: it owns the one pull request cache (local ADR 0085 §6)."),
        [typeof(IDeliverySurfaceLifecycle)] = new("The capability the Factory writes its runs through, an exception to \"no façade\" (.devbook/domain/sessions/context.md, local ADR 0085 §7).", "Backlog.Modules.Factory"),
        // Work only: the chapter opens it to the other contexts, not to Sessions' own pane.
        [typeof(ISessionRequestStore)] = new("Work's queue actions and link_session write through it, an exception to \"no façade\" (.devbook/domain/sessions/context.md, local ADR 0085 §7).", "Backlog.Modules.Work"),
        [typeof(ISurfaceNavigator)] = new("Moves the window to another surface and saves no data (local ADR 0098 §5)."),
        [typeof(IUserConsent)] = new("Asks for Windows Hello before an act that is hard to undo, which the decision requires (local ADR 0093 §17)."),
    };

    public static bool Allow(PortCall call) =>
        All.TryGetValue(call.Port, out var accepted)
        && (accepted.Callers.Length == 0 || accepted.Callers.Contains(call.Caller.Assembly.GetName().Name));
}
