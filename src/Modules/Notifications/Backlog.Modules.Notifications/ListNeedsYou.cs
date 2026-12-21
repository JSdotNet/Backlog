using System.ComponentModel;
using System.Security.Claims;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications;

/// <summary><c>list_needs_you</c>: the questions waiting on the person, for the herdr mods' grant alone
/// (<c>herdr:mods</c>, local ADR 0093 §11).</summary>
public static class ListNeedsYou
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    public sealed record Query(
        string? Repository = null,
        ClaimsPrincipal? Caller = null);

    /// <summary>Reads every open question, newest first, each naming its repository; narrowed to a repository,
    /// a project manager's grant sees the questions held for it first (local ADR 0094 §17).</summary>
    public sealed class Handler(
        IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>> list,
        NotificationsInstance instance,
        IQuestionRepositoryReader? repositories = null,
        IHeldQuestions? held = null) : IQueryHandler<Query, NeedsYouListPayload>
    {
        /// <summary><c>list_needs_you</c> as the caller asks it: the held questions
        /// only for a project manager's grant (local ADR 0094 §17), whose repository the host already
        /// holds the call to.</summary>
        public async Task<NeedsYouListPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var (repository, caller) = query;


            var listed = await Listed().Handle(new ListNotifications.Query(), cancellationToken).ConfigureAwait(false);
            var open = listed.Where(view => view.IsOpenQuestion).OrderByDescending(view => view.CreatedAt).ToList();

            // Each question says which repository it belongs to, so a caller can group them; one the
            // host cannot place, or whose read fails, carries none.
            var placed = new List<NeedsYouPayload>(open.Count);

            foreach (var view in open)
            {
                var belongs = await ReadAsync(() => repositories!.RepositoryOfAsync(view, cancellationToken)).ConfigureAwait(false);

                placed.Add(NeedsYouPayload.From(view) with { Repository = belongs });
            }

            if (!string.IsNullOrWhiteSpace(repository))
            {
                var kept = placed.Where(question => string.Equals(question.Repository, repository.Trim(), StringComparison.OrdinalIgnoreCase));

                // The questions Backlog still holds from the person go to the project manager first
                // (local ADR 0094 §17): listed beside the published ones, oldest held first.
                var holding = NeedsYouTools.IsProjectManager(caller)
                    ? await HeldOfAsync(repository.Trim(), cancellationToken).ConfigureAwait(false)
                    : [];

                return new NeedsYouListPayload([.. holding, .. kept]);
            }

            return new NeedsYouListPayload(placed);
        }

        /// <summary>A repository read through the host's reader: null where the host composed none,
        /// named none, or the read failed — one question that cannot be placed never fails the list.</summary>
        private async Task<string?> ReadAsync(Func<Task<string?>> read)
        {
            if (repositories is null) return null;

            try
            {
                var belongs = await read().ConfigureAwait(false);

                return string.IsNullOrWhiteSpace(belongs) ? null : belongs.Trim();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>The held questions of <paramref name="repository"/>'s sessions; none where the
        /// host holds none or cannot place a session.</summary>
        private async Task<IReadOnlyList<NeedsYouPayload>> HeldOfAsync(string repository, CancellationToken cancellationToken)
        {
            if (held is null || repositories is null) return [];

            var kept = new List<NeedsYouPayload>();

            foreach (var question in await held.ListAsync(cancellationToken).ConfigureAwait(false))
            {
                var belongs = await ReadAsync(() => repositories.RepositoryOfSessionAsync(question.SessionId, cancellationToken)).ConfigureAwait(false);

                if (string.Equals(belongs, repository, StringComparison.OrdinalIgnoreCase)) kept.Add(NeedsYouPayload.From(question) with { Repository = belongs });
            }

            return kept;
        }

        private IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>> Listed() =>
            instance.IsViewer ? throw McpFailure.From(NotificationsErrors.NotAvailable()) : list;
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, NeedsYouListPayload> handler)
    {
        public const string Name = NeedsYouTools.ListNeedsYou;

        [McpServerTool(Name = Name, Title = "List the questions waiting on the person", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Every open question waiting on the person in the Backlog app, newest first: its id, title, summary, "
            + "its Markdown body (the evidence the asker gave), severity, where it came from, the context that asked it, what it is about, when it was asked, the repository it belongs to (owner/name, left out when none is known), and how it may be answered - its choices "
            + "with their ids and labels, whether several may be picked, and whether it takes text or a note. "
            + "Answer one with answer_question. Optionally only the questions of one repository's sessions: under a "
            + "project manager's grant that list also holds, marked held with heldUntil, the questions Backlog holds for "
            + "it before the person sees them. Read-only.")]
        public Task<NeedsYouListPayload> ListNeedsYouAsync(
            [Description("Optional. The repository in owner/name form, e.g. JSdotNet/Backlog: only the questions its sessions asked. "
                + "Omit it for every open question. A project manager's grant must name its own.")]
            string? repository = null,
            CancellationToken cancellationToken = default,
            RequestContext<CallToolRequestParams>? request = null) =>
            handler.Handle(new Query(repository, request?.User), cancellationToken);
    }
}
