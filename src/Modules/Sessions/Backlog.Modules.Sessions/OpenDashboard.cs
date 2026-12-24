using System.ComponentModel;
using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SurfaceTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>open_dashboard</c> of <c>delivery.surface.lifecycle@1</c>: says whether the run surface is
/// there to watch. Takes no arguments and hands out no URL: Backlog is the surface, open or not
/// running. It never navigates; a window changes only on the person's click.
/// </summary>
public static class OpenDashboard
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(string? SessionId = null);

    /// <summary>Asks the surface whether it can be watched.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : ICommandHandler<Command, SurfaceOpenedPayload>
    {
        public async Task<SurfaceOpenedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            var opened = await surface.OpenDashboardAsync(cancellationToken).ConfigureAwait(false);

            return Projections.SurfaceOpened(opened);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, SurfaceOpenedPayload> handler)
    {
        public const string Name = "open_dashboard";

        [McpServerTool(
            Name = Name,
            Title = "Show the run surface",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Reports whether Backlog's Sessions pane is available for the person to watch the run in — available, or "
            + "not attached to a running window, or switched off. It never changes what the window shows: the person "
            + "opens the pane themselves. It never answers with a "
            + "URL: this application is the surface rather than a page to open, so a caller that wanted a link has "
            + "already got its answer. Call it once per session.")]
        public Task<SurfaceOpenedPayload> OpenDashboardAsync(
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(sessionId), cancellationToken);
    }
}
