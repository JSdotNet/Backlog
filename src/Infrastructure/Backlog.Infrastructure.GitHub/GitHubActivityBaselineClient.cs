using System.Globalization;
using System.Text.Json;
using static Backlog.Infrastructure.IsoTimestamps;

namespace Backlog.Infrastructure.GitHub;

/// <summary>One contiguous stretch of time the baseline is asked about.</summary>
public sealed record ActivityBlock(DateTimeOffset From, DateTimeOffset To);

/// <summary>What one block came back with: how many pull requests were merged and
/// how many issues were closed in it, across every repository asked about.</summary>
public sealed record ActivityBlockCounts(
    DateTimeOffset From,
    DateTimeOffset To,
    int MergedPullRequests,
    int ClosedIssues);

/// <summary>
/// A whole baseline: one row per block, in the order they were asked for.
/// <para>
/// <see cref="Complete"/> false means at least one query was refused or came back
/// unreadable, so at least one row is a floor. Reported rather than thrown, because
/// eleven weeks of history with one gap is worth drawing and an exception is not.
/// </para>
/// </summary>
public sealed record GitHubActivityBaseline(IReadOnlyList<ActivityBlockCounts> Blocks, bool Complete)
{
    public static GitHubActivityBaseline Empty { get; } = new([], true);
}

/// <summary>
/// Counts, and nothing else: how much was merged and closed in each of a series of
/// time blocks. A port apart from <see cref="IGitHubActivityClient"/>, whose per-pull
/// request walk is affordable only over a recent window; this costs two calls per
/// block per owner, so a year can be drawn.
/// </summary>
public interface IGitHubActivityBaselineClient
{
    /// <summary>
    /// Merged pull request and closed issue counts per block, for work authored by
    /// <paramref name="author"/> in <paramref name="repositories"/>.
    /// </summary>
    Task<GitHubActivityBaseline> GetBaselineAsync(
        IReadOnlyList<GitHubRepositoryRef> repositories,
        IReadOnlyList<ActivityBlock> blocks,
        string author,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// <see cref="IGitHubActivityBaselineClient"/> over the search API's
/// <c>total_count</c>.
/// </summary>
/// <remarks>
/// Search is right for a count: its thousand-hit cap and minute of index lag bite a
/// listing, not an exact <c>total_count</c> over blocks long closed; the list endpoints
/// would be a page walk. One query per owner, so each goes out on that owner's identity.
/// </remarks>
public sealed class GitHubActivityBaselineClient(IGitHubTransport transport) : IGitHubActivityBaselineClient
{
    /// <summary>How many search queries are in flight at once. The same reasoning
    /// as the activity client's batch size: the <c>gh</c> transport launches a
    /// process per call, and a year of weekly blocks is over a hundred of them.</summary>
    private const int MaxConcurrentQueries = 4;

    public async Task<GitHubActivityBaseline> GetBaselineAsync(
        IReadOnlyList<GitHubRepositoryRef> repositories,
        IReadOnlyList<ActivityBlock> blocks,
        string author,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentException.ThrowIfNullOrWhiteSpace(author);

        if (blocks.Count == 0 || repositories.Count == 0) return GitHubActivityBaseline.Empty;

        var owners = repositories
            .GroupBy(repository => repository.Owner, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Select(repository => repository.FullName).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            .ToList();

        var queries = new List<Query>(blocks.Count * owners.Count * 2);

        for (var index = 0; index < blocks.Count; index++)
        {
            foreach (var owned in owners)
            {
                queries.Add(new Query(index, Kind.PullRequest, PullRequestPath(author, blocks[index], owned)));
                queries.Add(new Query(index, Kind.Issue, IssuePath(author, blocks[index], owned)));
            }
        }

        var merged = new int[blocks.Count];
        var closed = new int[blocks.Count];
        var complete = true;

        foreach (var batch in queries.Chunk(MaxConcurrentQueries))
        {
            var answers = await Task
                .WhenAll(batch.Select(query => CountAsync(query, cancellationToken)))
                .ConfigureAwait(false);

            foreach (var answer in answers)
            {
                if (answer.Count is not { } count)
                {
                    complete = false;
                    continue;
                }

                if (answer.Query.Of == Kind.PullRequest) merged[answer.Query.Block] += count;
                else closed[answer.Query.Block] += count;
            }
        }

        return new GitHubActivityBaseline(
            [.. blocks.Select((block, index) =>
                new ActivityBlockCounts(block.From, block.To, merged[index], closed[index]))],
            complete);
    }

    private static string PullRequestPath(string author, ActivityBlock block, IEnumerable<string> repositories) =>
        SearchPath($"author:{author}+is:pr+is:merged+merged:{Range(block)}", repositories);

    private static string IssuePath(string author, ActivityBlock block, IEnumerable<string> repositories) =>
        SearchPath($"author:{author}+is:issue+is:closed+closed:{Range(block)}", repositories);

    /// <summary>
    /// One search, asking for a single row.
    /// <para>
    /// <c>per_page=1</c> because the rows are not wanted at all — only
    /// <c>total_count</c> is, and asking for a hundred rows to read one number
    /// would be a hundred times the response for nothing.
    /// </para>
    /// </summary>
    private static string SearchPath(string qualifiers, IEnumerable<string> repositories) =>
        $"search/issues?q={qualifiers}{string.Concat(repositories.Select(name => $"+repo:{name}"))}&per_page=1";

    private static string Range(ActivityBlock block) => $"{Rfc3339(block.From)}..{Rfc3339(block.To)}";

    /// <summary>
    /// One query's count, or null when it could not be answered.
    /// <para>
    /// Null rather than zero, and that distinction is the whole of
    /// <see cref="GitHubActivityBaseline.Complete"/>: a refused query and a block
    /// in which nothing was merged look identical once they are both a zero.
    /// </para>
    /// </summary>
    private async Task<(Query Query, int? Count)> CountAsync(Query query, CancellationToken cancellationToken)
    {
        try
        {
            var response = await transport
                .SendAsync(HttpMethod.Get, query.Path, body: null, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (response.ValueKind != JsonValueKind.Object) return (query, null);

            return response.TryGetProperty("total_count", out var total)
                && total.ValueKind == JsonValueKind.Number
                && total.TryGetInt32(out var count)
                    ? (query, count)
                    : (query, null);
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException)
        {
            return (query, null);
        }
    }

    private enum Kind
    {
        PullRequest,
        Issue
    }

    private sealed record Query(int Block, Kind Of, string Path);
}
