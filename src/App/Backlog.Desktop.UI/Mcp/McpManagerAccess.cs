using System.Collections.Frozen;
using System.Security.Claims;
using System.Text.Json;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Mcp;

using JSdotNet.Domain.Rules;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The four tools the app's own Manager grant may call beyond its scopes (local ADR 0080 §2–§3):
/// a project manager reads the questions waiting on the person (<c>list_needs_you</c>) and its
/// repository's sessions (<c>list_sessions</c>), answers the questions its repository's plan and
/// chapters settle (<c>answer_question</c>), and queues a session request for a ready entry
/// (<c>start_session</c>). Each tool's own scope stays as it was — <see cref="McpScopes.HerdrMods"/>,
/// or <see cref="McpScopes.RunsWrite"/> for <c>list_sessions</c> — so no other grant gains them.
/// <para>
/// <b>Only the grant the app made.</b> <c>sessions:dispatch</c> can be granted to any agent, so
/// holding it is not enough: the token's grant must be the one <see cref="McpTokenRetirement"/>
/// makes on start, named <see cref="McpTokenRetirement.ManagerGrantName"/> — which
/// <see cref="McpGrantTokens"/> marks with <see cref="AppGrantClaim"/> — never a person-made,
/// delegated, static or tokenless caller.
/// </para>
/// <para>
/// <b>Only a session's own question.</b> <c>answer_question</c> under this grant answers a
/// question a Claude session asked about itself (<see cref="MayAnswer"/>): a delivery run's
/// gate, a device pairing or any other context's question stays the person's.
/// </para>
/// <para>
/// ADR 0080 §2 gives a project manager a grant of its own, bound to its repository. Grants carry
/// no repository today, so the project manager runs its calls under the Manager grant and keeps
/// to its repository itself; the narrower grant is a later change.
/// </para>
/// </summary>
public static class McpManagerAccess
{
    /// <summary>The claim a grant token carries when the app made its grant itself
    /// (<see cref="McpTokenRetirement.CreatedBy"/>, not delegated): the grant's name.</summary>
    public const string AppGrantClaim = "backlog_app_grant";

    /// <summary>The tools the Manager grant reaches beyond its scopes.</summary>
    public static IReadOnlySet<string> Tools { get; } = new[]
    {
        "list_needs_you", "answer_question", "start_session", "list_sessions",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Only the app creates a session request: beyond its scopes, <c>start_session</c> — and the
    /// other <see cref="Tools"/> — reach a caller only when its grant is the one the app made on
    /// start under <see cref="McpTokenRetirement.ManagerGrantName"/>, never one a person or an
    /// agent made, a delegated, static or tokenless caller
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-request-queue</c>, local ADR
    /// 0079). Asked by <see cref="Admits"/>.
    /// </summary>
    public static readonly Guard<ClaimsPrincipal?> OnlyTheAppCreatesARequest =
        Rule.Guard<ClaimsPrincipal?>(
            "sessions.session-request-queue.only-the-app-creates-a-request",
            user => McpScopePolicies.CallerOf(user) is not null
                && !McpScopePolicies.IsUnauthenticated(user)
                && !string.Equals(user!.Identity?.AuthenticationType, McpScopePolicies.StaticAuthenticationType, StringComparison.Ordinal)
                && string.Equals(user.FindFirst(AppGrantClaim)?.Value, McpTokenRetirement.ManagerGrantName, StringComparison.Ordinal),
            "Only the grant the app makes for its Manager reaches this tool beyond its scopes.");

    /// <summary>The tool whose call is also checked against the question it answers.</summary>
    public const string AnswerQuestion = "answer_question";

    /// <summary>Whether <paramref name="user"/> may call <paramref name="toolName"/> as the app's
    /// Manager grant: a grant token whose grant the app made under
    /// <see cref="McpTokenRetirement.ManagerGrantName"/>, still holding
    /// <see cref="McpScopes.SessionsDispatch"/>, and the tool is one of <see cref="Tools"/>,
    /// spelled exactly. False says only that this list does not admit the call; the tool's own
    /// policy may still.</summary>
    public static bool Admits(ClaimsPrincipal? user, string? toolName) =>
        toolName is not null
        && Tools.Contains(toolName)
        && user is not null
        && OnlyTheAppCreatesARequest.Check(user)
        && McpScopePolicies.ScopesOf(user).Contains(McpScopes.SessionsDispatch);

    /// <summary>Whether the Manager grant may answer <paramref name="question"/>: an open
    /// question a Claude session asked about itself — source <c>sessions</c>, subject
    /// <c>sessions/session/&lt;transcript id&gt;</c>, the question relay's (local ADR 0041).</summary>
    public static bool MayAnswer(NotificationView? question) =>
        question is { IsOpen: true, AnswerSpec: not null }
        && string.Equals(question.Source.Context, "sessions", StringComparison.Ordinal)
        && question.Subject is { Context: "sessions", Type: "session" } subject
        && !string.IsNullOrWhiteSpace(subject.Id);

    /// <summary>Whether the <c>answer_question</c> call in <paramref name="arguments"/> answers a
    /// question <see cref="MayAnswer"/> allows, read from <paramref name="centre"/>. No centre, no
    /// id, or a question it does not hold → false.</summary>
    public static async Task<bool> MayAnswerAsync(
        INotificationCentre? centre,
        IDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken = default)
    {
        if (centre is null || arguments is null) return false;
        if (!arguments.TryGetValue("notificationId", out var raw) || raw.ValueKind != JsonValueKind.String) return false;
        if (!Guid.TryParse(raw.GetString(), out var id)) return false;

        var held = await centre.ListAsync(cancellationToken).ConfigureAwait(false);
        return MayAnswer(held.FirstOrDefault(view => view.Id == id));
    }
}
