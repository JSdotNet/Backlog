using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>resume_repository</c>: the person's resume of a repository paused after three failed
/// sessions in a row (local ADR 0094 §19), through the herdr mods' grant.
/// </summary>
public static class ResumeRepository
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(string Repository, string? SessionId = null);

    /// <summary>Resumes the repository and reads the limits back.</summary>
    /// <param name="store">What the person set.</param>
    /// <param name="reader">The limits as they stand.</param>
    public sealed class Handler(IAgentLimitStore store, IAgentLimitsReader reader) : ICommandHandler<Command, AgentLimitsPayload>
    {
        public async Task<AgentLimitsPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var repository = command.Repository;

            if (string.IsNullOrWhiteSpace(repository) || !repository.Contains('/', StringComparison.Ordinal))
            {
                throw McpFailure.From(Error.Validation("agent_limits.repository", $"repository must be owner/name, not '{repository}'."));
            }

            await store.ResumeRepositoryAsync(repository.Trim(), cancellationToken).ConfigureAwait(false);

            return AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, AgentLimitsPayload> handler)
    {
        public const string Name = "resume_repository";

        [McpServerTool(Name = Name, Title = "Resume a paused repository", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Resumes a repository paused after three failed sessions in a row: its requests can be claimed again, and "
            + "only sessions requested from now count towards its next pause. Answers the limits read back after the "
            + "write. Idempotent.")]
        public Task<AgentLimitsPayload> ResumeRepositoryAsync(
            [Description("The repository, as owner/name.")]
            string repository,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, sessionId), cancellationToken);
    }
}
