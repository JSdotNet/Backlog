using System.Globalization;
using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Who said something on a pull request, and when, and what each of them may do in the
/// repository: the reviews, the review comments on its lines and the comments on its
/// conversation, and one person's permission. Never the words: a ship flow reads only who
/// spoke and when, so no comment text leaves GitHub through this client.
/// </summary>
public interface IGitHubReviewActivityClient
{
    /// <summary>
    /// Every review that says something — commented or asked for changes, not a bare approval
    /// or a dismissed one — every review comment and every conversation comment on pull
    /// request <paramref name="number"/>, by author and time. The latest hundred of each.
    /// </summary>
    /// <exception cref="GitHubException">The pull request could not be read.</exception>
    Task<IReadOnlyList<GitHubReviewActivity>> ReadAsync(
        GitHubRepositoryRef repository,
        int number,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// What <paramref name="login"/> may do in the repository, from the collaborator
    /// permission endpoint: <c>admin</c>, <c>maintain</c>, <c>write</c>, <c>triage</c>,
    /// <c>read</c> or <c>none</c> — the role name where GitHub gives one, else the
    /// permission.
    /// </summary>
    /// <exception cref="GitHubException">The permission could not be read.</exception>
    Task<string> ReadPermissionAsync(
        GitHubRepositoryRef repository,
        string login,
        CancellationToken cancellationToken = default);
}

/// <summary>One thing said on a pull request: who, whether a bot account said it, and when.</summary>
/// <param name="Login">The author's login.</param>
/// <param name="IsBot">Whether the author is a bot account.</param>
/// <param name="At">When it was submitted, created or last edited, whichever is latest.</param>
public sealed record GitHubReviewActivity(string Login, bool IsBot, DateTimeOffset At);

/// <inheritdoc />
public sealed class GitHubReviewActivityClient(IGitHubTransport transport) : IGitHubReviewActivityClient
{
    private readonly IGitHubTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public async Task<IReadOnlyList<GitHubReviewActivity>> ReadAsync(
        GitHubRepositoryRef repository,
        int number,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var pull = number.ToString(CultureInfo.InvariantCulture);
        var root = $"repos/{repository.Owner}/{repository.Name}";

        var reviews = await _transport.SendAsync(HttpMethod.Get, $"{root}/pulls/{pull}/reviews?per_page=100", cancellationToken: cancellationToken).ConfigureAwait(false);
        var lineComments = await _transport.SendAsync(HttpMethod.Get, $"{root}/pulls/{pull}/comments?per_page=100&sort=updated&direction=desc", cancellationToken: cancellationToken).ConfigureAwait(false);
        var conversation = await _transport.SendAsync(HttpMethod.Get, $"{root}/issues/{pull}/comments?per_page=100&sort=updated&direction=desc", cancellationToken: cancellationToken).ConfigureAwait(false);

        return [.. ReadReviews(reviews), .. ReadComments(lineComments), .. ReadComments(conversation)];
    }

    /// <inheritdoc />
    public async Task<string> ReadPermissionAsync(
        GitHubRepositoryRef repository,
        string login,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        var payload = await _transport.SendAsync(
            HttpMethod.Get,
            $"repos/{repository.Owner}/{repository.Name}/collaborators/{Uri.EscapeDataString(login.Trim())}/permission",
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ReadPermission(payload);
    }

    /// <summary>The role name where GitHub gives one — it tells <c>maintain</c> from
    /// <c>write</c> — else the permission, else <c>none</c>.</summary>
    internal static string ReadPermission(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) return "none";

        var role = String(payload, "role_name");
        var permission = String(payload, "permission");

        return (string.IsNullOrWhiteSpace(role) ? permission : role)?.Trim().ToLowerInvariant() ?? "none";
    }

    /// <summary>The reviews that say something: commented or changes requested.</summary>
    internal static IEnumerable<GitHubReviewActivity> ReadReviews(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Array) yield break;

        foreach (var review in payload.EnumerateArray())
        {
            if (String(review, "state") is not ("COMMENTED" or "CHANGES_REQUESTED")) continue;
            if (Activity(review, "submitted_at") is { } activity) yield return activity;
        }
    }

    /// <summary>Comments, on lines or on the conversation, at their latest edit.</summary>
    internal static IEnumerable<GitHubReviewActivity> ReadComments(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Array) yield break;

        foreach (var comment in payload.EnumerateArray())
        {
            if (Activity(comment, "updated_at", "created_at") is { } activity) yield return activity;
        }
    }

    private static GitHubReviewActivity? Activity(JsonElement item, params string[] times)
    {
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("user", out var user)
            || user.ValueKind != JsonValueKind.Object
            || String(user, "login") is not { Length: > 0 } login)
        {
            return null;
        }

        DateTimeOffset? at = null;
        foreach (var name in times)
        {
            if (String(item, name) is { } text
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                && (at is null || parsed > at))
            {
                at = parsed;
            }
        }

        if (at is null) return null;

        var isBot = string.Equals(String(user, "type"), "Bot", StringComparison.OrdinalIgnoreCase)
            || login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase);

        return new GitHubReviewActivity(login, isBot, at.Value);
    }

    private static string? String(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
