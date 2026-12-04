using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// What guards a repository's default branch, and one file from it, read in one GraphQL call:
/// whether a protection rule or a ruleset protects the branch, whether either requires status
/// checks before a pull request merges, and the text of the file asked for.
/// </summary>
public interface IGitHubDefaultBranchSafeguardsClient
{
    /// <summary>
    /// The default branch's safeguards and the text of <paramref name="filePath"/> on it. A
    /// part GitHub refuses — a token that may not read protection, a server without rulesets —
    /// comes back null rather than failing the rest.
    /// </summary>
    /// <exception cref="GitHubException">The repository could not be read at all.</exception>
    Task<GitHubDefaultBranchSafeguards> ReadAsync(
        GitHubRepositoryRef repository,
        string filePath,
        CancellationToken cancellationToken = default);
}

/// <summary>A default branch's safeguards. Each null is a part GitHub did not answer.</summary>
/// <param name="Branch">The default branch's name, or null when the repository has none.</param>
/// <param name="Protected">Whether a protection rule applies to it, or a ruleset rule that
/// guards merges: a pull request or required status checks.</param>
/// <param name="RequiresStatusChecks">Whether either requires at least one status check.</param>
/// <param name="FileRead">Whether the file's part of the answer came back — true with a null
/// <paramref name="FileText"/> means the file is not there.</param>
/// <param name="FileText">The file's text, or null when it is absent or not read.</param>
public sealed record GitHubDefaultBranchSafeguards(
    string? Branch,
    bool? Protected,
    bool? RequiresStatusChecks,
    bool FileRead,
    string? FileText);

/// <inheritdoc />
public sealed class GitHubDefaultBranchSafeguardsClient(IGitHubTransport transport) : IGitHubDefaultBranchSafeguardsClient
{
    /// <summary>
    /// The query: the default branch's protection rule and the rules rulesets apply to it, and
    /// the file at <c>HEAD</c> — the default branch's tip. The path travels as a variable.
    /// </summary>
    internal const string Query = """
        query($owner: String!, $name: String!, $expression: String!) {
          repository(owner: $owner, name: $name) {
            defaultBranchRef {
              name
              branchProtectionRule { requiresStatusChecks requiredStatusCheckContexts }
              rules(first: 50) { nodes { type parameters { ... on RequiredStatusChecksParameters { requiredStatusChecks { context } } } } }
            }
            file: object(expression: $expression) { ... on Blob { text } }
          }
        }
        """;

    private readonly IGitHubTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public async Task<GitHubDefaultBranchSafeguards> ReadAsync(
        GitHubRepositoryRef repository,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var errors = new List<JsonElement>();
        var data = await GitHubGraphQl.SendAsync(
            _transport,
            repository,
            Query,
            new Dictionary<string, object?>
            {
                ["owner"] = repository.Owner,
                ["name"] = repository.Name,
                ["expression"] = "HEAD:" + filePath.TrimStart('/'),
            },
            cancellationToken,
            tolerate: (refused, partial) =>
            {
                errors.AddRange(refused);
                return partial.TryGetProperty("repository", out var held) && held.ValueKind == JsonValueKind.Object;
            }).ConfigureAwait(false);

        return Read(data, errors);
    }

    /// <summary>The answer, given the GraphQL <c>data</c> and the errors GitHub gave beside
    /// it.</summary>
    internal static GitHubDefaultBranchSafeguards Read(JsonElement data, IReadOnlyList<JsonElement> errors)
    {
        if (!data.TryGetProperty("repository", out var repository) || repository.ValueKind != JsonValueKind.Object)
        {
            throw new GitHubException("GitHub did not return the repository.");
        }

        bool Refused(string field) => errors.Any(error => GitHubGraphQl.PathPassesThrough(error, field));

        var fileRead = !Refused("file");
        var fileText = fileRead
            && repository.TryGetProperty("file", out var file)
            && file.ValueKind == JsonValueKind.Object
            && file.TryGetProperty("text", out var text)
            && text.ValueKind == JsonValueKind.String
                ? text.GetString()
                : null;

        if (!repository.TryGetProperty("defaultBranchRef", out var branch) || branch.ValueKind != JsonValueKind.Object)
        {
            // No default branch: an empty repository, which nothing protects — unless the ref
            // itself was refused, which says nothing.
            return Refused("defaultBranchRef")
                ? new GitHubDefaultBranchSafeguards(null, null, null, fileRead, fileText)
                : new GitHubDefaultBranchSafeguards(null, false, false, fileRead, fileText);
        }

        var name = branch.TryGetProperty("name", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;

        bool? ruleProtects = null;
        bool? ruleRequiresChecks = null;
        if (!Refused("branchProtectionRule") && branch.TryGetProperty("branchProtectionRule", out var rule))
        {
            ruleProtects = rule.ValueKind == JsonValueKind.Object;
            ruleRequiresChecks = ruleProtects == true
                && rule.TryGetProperty("requiresStatusChecks", out var requires)
                && requires.ValueKind == JsonValueKind.True
                && rule.TryGetProperty("requiredStatusCheckContexts", out var contexts)
                && contexts.ValueKind == JsonValueKind.Array
                && contexts.GetArrayLength() > 0;
        }

        bool? rulesetProtects = null;
        bool? rulesetRequiresChecks = null;
        if (!Refused("rules")
            && branch.TryGetProperty("rules", out var rules)
            && rules.ValueKind == JsonValueKind.Object
            && rules.TryGetProperty("nodes", out var nodes)
            && nodes.ValueKind == JsonValueKind.Array)
        {
            // Only a rule that guards a merge protects the branch: a ruleset that only forbids
            // deleting it or force-pushing to it still lets anything merge unreviewed.
            var applied = nodes.EnumerateArray().Where(node => node.ValueKind == JsonValueKind.Object).ToList();
            rulesetProtects = applied.Any(GuardsMerges);
            rulesetRequiresChecks = applied.Any(RequiresChecks);
        }

        return new GitHubDefaultBranchSafeguards(
            name,
            Either(ruleProtects, rulesetProtects),
            Either(ruleRequiresChecks, rulesetRequiresChecks),
            fileRead,
            fileText);
    }

    /// <summary>True when either says so; false only when both answered and neither did; null
    /// when the one that did not answer could have.</summary>
    private static bool? Either(bool? a, bool? b) =>
        a == true || b == true ? true : a is null || b is null ? null : false;

    private static bool GuardsMerges(JsonElement node) =>
        node.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
        && type.GetString() is "PULL_REQUEST" or "REQUIRED_STATUS_CHECKS";

    private static bool RequiresChecks(JsonElement node) =>
        node.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
        && string.Equals(type.GetString(), "REQUIRED_STATUS_CHECKS", StringComparison.Ordinal)
        && node.TryGetProperty("parameters", out var parameters)
        && parameters.ValueKind == JsonValueKind.Object
        && parameters.TryGetProperty("requiredStatusChecks", out var checks)
        && checks.ValueKind == JsonValueKind.Array
        && checks.GetArrayLength() > 0;
}
