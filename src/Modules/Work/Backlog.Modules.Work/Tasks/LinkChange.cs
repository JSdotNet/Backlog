using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>link_change</c>: records the pull request an entry's work opened, as a projection of target
/// type <c>pull-request</c>, never <c>issue</c>, which the detail pane would read as a GitHub issue.
/// </summary>
/// <remarks>
/// Not idempotent: <c>TaskItem.AddProjectionRef</c> appends, so a retry records a second row.
/// Term: .devbook/domain/work/domain.task.md#projection-ref
/// </remarks>
public static class LinkChange
{
    [OutsideUnitOfWork("Links the entry through the LinkTaskToIssue handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string Repository, string ExternalId, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>
    /// The external object an entry's work produced, recorded against the entry.
    /// </summary>
    /// <param name="TargetType">The vocabulary this context keeps for what was
    /// linked — <c>pull-request</c> here, never <c>issue</c>, which is a different
    /// object with its own screen reading it.</param>
    public sealed record Response(Guid Id, string Repository, string ExternalId, string TargetType);

    /// <param name="link">The screens' link use case, which records the pull request against the entry.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    public sealed class Handler(ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>> link, IRepositoryDirectory repositories) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var scope = RepositoryScope.Resolve(repositories, command.Repository).ValueOrThrow();
            var number = (command.ExternalId ?? string.Empty).Trim();

            if (number.Length == 0)
            {
                throw McpFailure.From(Error.Validation(
                    "change.required",
                    "A pull request number is required."));
            }

            // The entry's existence is the module's answer rather than a read of our
            // own: the link already refuses a missing id with
            // `entry.not_found`, and a pre-read here would be a second opinion about
            // the same fact that could disagree with it under a concurrent delete.
            var linked = await link
                .Handle(
                    new LinkTaskToIssue.Command(command.Id, scope.Id, number, EntryProjectionDto.PullRequestTargetType, command.ExpectedUpdatedAt),
                    cancellationToken)
                .ConfigureAwait(false);

            var entry = linked.ValueOrThrow().Entry;

            return new Response(entry.Id, scope.Id, number, EntryProjectionDto.PullRequestTargetType);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "link_change";

        [McpServerTool(Name = Name, Title = "Link a pull request to a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Records the pull request one backlog entry's work produced, against that entry. Not idempotent: linking "
            + "the same pull request twice records it twice.")]
        public Task<Response> LinkChangeAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
            string repository,
            [Description("The pull request number, e.g. 582.")]
            string externalId,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, repository, externalId, expectedUpdatedAt), cancellationToken);
    }
}
