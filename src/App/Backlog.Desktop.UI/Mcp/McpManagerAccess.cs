using System.Collections.Frozen;
using System.Security.Claims;
using System.Text.Json;

using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Mcp;

using JSdotNet.Domain.Rules;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The four tools the app's own Manager grant may call beyond its scopes: <c>list_needs_you</c>,
/// <c>list_sessions</c>, <c>answer_question</c> and <c>start_session</c>. Only the grant
/// <see cref="McpTokenRetirement"/> makes on start (marked with <see cref="AppGrantClaim"/>)
/// qualifies, never a person-made, delegated, static or tokenless one; under it
/// <c>answer_question</c> answers only a session's question about itself (<see cref="MayAnswer"/>).
/// A project manager's own bound grant is <see cref="McpProjectManagerAccess"/>.
/// </summary>
/// <remarks>Decision: local ADR 0093 §11 (the <c>sessions:dispatch</c> row)</remarks>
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
    /// <c>sessions/session/&lt;transcript id&gt;</c>, the question relay's (local ADR 0094 §8).</summary>
    public static bool MayAnswer(NotificationView? question) =>
        question is { IsOpen: true, AnswerSpec: not null }
        && string.Equals(question.Source.Context, "sessions", StringComparison.Ordinal)
        && question.Subject is { Context: "sessions", Type: "session" } subject
        && !string.IsNullOrWhiteSpace(subject.Id);

    /// <summary>Whether the <c>answer_question</c> call in <paramref name="arguments"/> answers a
    /// question <see cref="MayAnswer"/> allows, read from <paramref name="centre"/>. No centre, no
    /// id, or a question it does not hold → false.</summary>
    public static async Task<bool> MayAnswerAsync(
        NotificationScreen? centre,
        IDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken = default)
    {
        if (centre is null || arguments is null) return false;
        if (!arguments.TryGetValue("notificationId", out var raw) || raw.ValueKind != JsonValueKind.String) return false;
        if (!Guid.TryParse(raw.GetString(), out var id)) return false;

        var held = await centre.List.Handle(new ListNotifications.Query(), cancellationToken).ConfigureAwait(false);
        return MayAnswer(held.FirstOrDefault(view => view.Id == id));
    }
}
