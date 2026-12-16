namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// A pull request a session linked itself to — Claude writes a <c>pr-link</c> line into
/// the transcript when a session opens or adopts one.
/// </summary>
/// <param name="Repository"><c>owner/name</c>, as the line spelled it.</param>
/// <param name="Number">The pull request's number in that repository.</param>
/// <param name="Url">Where it lives.</param>
/// <param name="LinkedAt">When the session recorded the link, where the line dated it.</param>
public sealed record AgentPullRequest(string Repository, int Number, string Url, DateTimeOffset? LinkedAt);

/// <summary>
/// What a session spent on one model: the assistant's own token counts, summed over the
/// messages it answered with that model, once per message. The session's own transcript
/// only, so not the spend of the agents it spawned.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-a-messages-tokens-are-counted-once</remarks>
public sealed record AgentModelUsage(
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheCreationInputTokens,
    long CacheReadInputTokens);
