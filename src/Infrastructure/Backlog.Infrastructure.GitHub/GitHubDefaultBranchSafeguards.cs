using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// What guards a repository's default branch, its tip, and files on it, read in one GraphQL
/// call: whether a protection rule or a ruleset protects the branch, whether either requires
/// status checks before a pull request merges, the commit the branch points at, and the text of
/// each file asked for — <c>.devbook/config.json</c> for a raise (local ADR 0094 §24) and
/// <c>.devbook/factory.json</c> for the Factory map, so either reader asks once.
/// </summary>
public interface IGitHubDefaultBranchSafeguardsClient
{
    /// <summary>
    /// The default branch's safeguards, its tip, and the text of each of
    /// <paramref name="filePaths"/> on it. A part GitHub refuses — a token that may not read
    /// protection, a server without rulesets — comes back null rather than failing the rest.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="filePaths"/> names no file.</exception>
    /// <exception cref="GitHubException">The repository could not be read at all.</exception>
    Task<GitHubDefaultBranchSafeguards> ReadAsync(
        GitHubRepositoryRef repository,
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default);
}

/// <summary>One file read from the default branch's tip.</summary>
/// <param name="Read">Whether the file's part of the answer came back — true with a null
/// <paramref name="Text"/> means the file is not there.</param>
/// <param name="Text">The file's text, or null when it is absent or not read.</param>
public sealed record GitHubFileRead(bool Read, string? Text);

/// <summary>A default branch's safeguards. Each null is a part GitHub did not answer.</summary>
/// <param name="Branch">The default branch's name, or null when the repository has none.</param>
/// <param name="HeadOid">The commit the default branch points at, or null when unread.</param>
/// <param name="Protected">Whether a protection rule applies to it, or a ruleset rule that
/// guards merges: a pull request or required status checks.</param>
/// <param name="RequiresStatusChecks">Whether either requires at least one status check.</param>
/// <param name="Files">Each path asked for, as it was asked, and what was read of it.</param>
public sealed record GitHubDefaultBranchSafeguards(
    string? Branch,
    string? HeadOid,
    bool? Protected,
    bool? RequiresStatusChecks,
    IReadOnlyDictionary<string, GitHubFileRead> Files);

/// <inheritdoc />
public sealed class GitHubDefaultBranchSafeguardsClient(IGitHubTransport transport) : IGitHubDefaultBranchSafeguardsClient
{
    /// <summary>
    /// The query for <paramref name="files"/> files: the default branch's tip, protection rule
    /// and the rules rulesets apply to it, and each file at <c>HEAD</c> — the default branch's
    /// tip — as <c>file0</c>, <c>file1</c>…. Each path travels as a variable, <c>$e0</c>…, so
    /// the query text holds no path.
    /// </summary>
    internal static string Query(int files)
    {
        var variables = string.Concat(Enumerable.Range(0, files).Select(i => $", $e{i}: String!"));
        var objects = string.Concat(Enumerable.Range(0, files).Select(i => $"\n    file{i}: object(expression: $e{i}) {{ ... on Blob {{ text }} }}"));

        return $$"""
            query($owner: String!, $name: String!{{variables}}) {
              repository(owner: $owner, name: $name) {
                defaultBranchRef {
                  name
                  target { oid }
                  branchProtectionRule { requiresStatusChecks requiredStatusCheckContexts }
                  rules(first: 50) { nodes { type parameters { ... on RequiredStatusChecksParameters { requiredStatusChecks { context } } } } }
                }{{objects}}
              }
            }
            """;
    }

    private readonly IGitHubTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public async Task<GitHubDefaultBranchSafeguards> ReadAsync(
        GitHubRepositoryRef repository,
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(filePaths);
        if (filePaths.Count == 0 || filePaths.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Name at least one file, and no blank one.", nameof(filePaths));
        }

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = repository.Owner,
            ["name"] = repository.Name,
        };
        for (var i = 0; i < filePaths.Count; i++) variables[$"e{i}"] = "HEAD:" + filePaths[i].TrimStart('/');

        var errors = new List<JsonElement>();
        var data = await GitHubGraphQl.SendAsync(
            _transport,
            repository,
            Query(filePaths.Count),
            variables,
            cancellationToken,
            tolerate: (refused, partial) =>
            {
                errors.AddRange(refused);
                return partial.TryGetProperty("repository", out var held) && held.ValueKind == JsonValueKind.Object;
            }).ConfigureAwait(false);

        return Read(data, errors, filePaths);
    }

    /// <summary>The answer, given the GraphQL <c>data</c> and the errors GitHub gave beside
    /// it.</summary>
    internal static GitHubDefaultBranchSafeguards Read(JsonElement data, IReadOnlyList<JsonElement> errors, IReadOnlyList<string> filePaths)
    {
        if (!data.TryGetProperty("repository", out var repository) || repository.ValueKind != JsonValueKind.Object)
        {
            throw new GitHubException("GitHub did not return the repository.");
        }

        bool Refused(string field) => errors.Any(error => GitHubGraphQl.PathPassesThrough(error, field));

        var files = new Dictionary<string, GitHubFileRead>(StringComparer.Ordinal);
        for (var i = 0; i < filePaths.Count; i++)
        {
            var field = $"file{i}";
            var read = !Refused(field);
            var text = read
                && repository.TryGetProperty(field, out var file)
                && file.ValueKind == JsonValueKind.Object
                && file.TryGetProperty("text", out var held)
                && held.ValueKind == JsonValueKind.String
                    ? held.GetString()
                    : null;
            files[filePaths[i]] = new GitHubFileRead(read, text);
        }

        if (!repository.TryGetProperty("defaultBranchRef", out var branch) || branch.ValueKind != JsonValueKind.Object)
        {
            // No default branch: an empty repository, which nothing protects — unless the ref
            // itself was refused, which says nothing.
            return Refused("defaultBranchRef")
                ? new GitHubDefaultBranchSafeguards(null, null, null, null, files)
                : new GitHubDefaultBranchSafeguards(null, null, false, false, files);
        }

        var name = branch.TryGetProperty("name", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
        var head = branch.TryGetProperty("target", out var target)
            && target.ValueKind == JsonValueKind.Object
            && target.TryGetProperty("oid", out var oid)
            && oid.ValueKind == JsonValueKind.String
                ? oid.GetString()
                : null;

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
            head,
            Either(ruleProtects, rulesetProtects),
            Either(ruleRequiresChecks, rulesetRequiresChecks),
            files);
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
