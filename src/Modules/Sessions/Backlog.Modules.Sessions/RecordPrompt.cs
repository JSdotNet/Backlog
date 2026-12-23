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
/// <c>record_prompt</c> of <c>delivery.surface.lifecycle@1</c>: appends a prompt to the run's
/// history. The first one recorded becomes the run's original prompt.
/// </summary>
public static class RecordPrompt
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Worktree,
        string RunId,
        string Prompt,
        string? Kind = null,
        string? Label = null,
        string? SessionId = null);

    /// <summary>Appends the prompt through the surface's port.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : ICommandHandler<Command>
    {
        public Task Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            return surface.RecordPromptAsync(command.Worktree, command.RunId, command.Prompt, command.Kind, command.Label, cancellationToken);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command> handler)
    {
        public const string Name = "record_prompt";

        [McpServerTool(
            Name = Name,
            Title = "Record a prompt against a run",
            ReadOnly = false,
            Idempotent = false,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Appends a prompt to the run's history — the request the run was started from, and each one after it. The "
            + "first recorded becomes the run's original prompt. Appends rather than replaces, so calling it twice with "
            + "the same text records it twice.")]
        public Task RecordPromptAsync(
            [Description("The full path of the worktree the run is running in.")]
            string worktree,
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("The prompt text.")]
            string prompt,
            [Description("Optional. What kind of prompt it is, e.g. user or revise.")]
            string? kind = null,
            [Description("Optional. A short label for the prompt, as the pane lists it.")]
            string? label = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(worktree, runId, prompt, kind, label, sessionId), cancellationToken);
    }
}
