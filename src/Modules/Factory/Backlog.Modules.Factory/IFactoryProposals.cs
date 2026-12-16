using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory;

/// <summary>A pull request opened to propose a repository's <c>.devbook/factory.json</c>.</summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="Number">The pull request's number.</param>
/// <param name="Url">Where it is on GitHub.</param>
public sealed record FactoryProposal(string Repository, int Number, string Url);

/// <summary>
/// How the Factory proposes a change to a repository's <c>.devbook/factory.json</c> (local ADR
/// 0081 as amended): a pull request from its own <c>factory/&lt;alias-slug&gt;</c> branch, opened
/// and read through Repository Management, which owns pull request state (local ADR 0042).
/// Nothing is ever written to the default branch, or to a branch a run uses, and nothing throws
/// for GitHub's sake: a refusal is a failed result worded for a person.
/// </summary>
public interface IFactoryProposals
{
    /// <summary>Writes <paramref name="configuration"/> as the file on <paramref name="branch"/>,
    /// cut from the default branch's head when it is not there yet, and opens a pull request from
    /// it into the default branch.</summary>
    Task<Result<FactoryProposal>> OpenAsync(
        string repositoryAlias,
        string branch,
        string configuration,
        string commitMessage,
        string title,
        string body,
        CancellationToken cancellationToken = default);

    /// <summary>Writes <paramref name="configuration"/> as the file in another commit on the
    /// branch of the pull request still pending, and answers the branch's head
    /// afterwards.</summary>
    Task<Result<string>> CommitAsync(
        FactoryPendingPullRequest pending,
        string configuration,
        string commitMessage,
        CancellationToken cancellationToken = default);

    /// <summary>The pending pull request's state as Repository Management reads it;
    /// <see cref="FactoryPendingState.Unknown"/> when it cannot.</summary>
    Task<FactoryPendingState> ReadStateAsync(FactoryPendingPullRequest pending, CancellationToken cancellationToken = default);
}

/// <summary>The proposals of a host that cannot open a pull request: every proposal is refused,
/// and a pending pull request's state is unknown.</summary>
public sealed class UnavailableFactoryProposals : IFactoryProposals
{
    /// <summary>The refusal's code.</summary>
    public const string UnavailableCode = "factory.proposal_unavailable";

    private static readonly Error Unavailable = new(
        UnavailableCode,
        "Backlog cannot open a pull request for this repository, so the edit is kept on this device as a draft.");

    /// <inheritdoc />
    public Task<Result<FactoryProposal>> OpenAsync(
        string repositoryAlias,
        string branch,
        string configuration,
        string commitMessage,
        string title,
        string body,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<FactoryProposal>(Unavailable));

    /// <inheritdoc />
    public Task<Result<string>> CommitAsync(
        FactoryPendingPullRequest pending,
        string configuration,
        string commitMessage,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<string>(Unavailable));

    /// <inheritdoc />
    public Task<FactoryPendingState> ReadStateAsync(FactoryPendingPullRequest pending, CancellationToken cancellationToken = default) =>
        Task.FromResult(FactoryPendingState.Unknown);
}

/// <summary>The branches a repository's configuration proposals are made from.</summary>
public static class FactoryBranches
{
    /// <summary>
    /// A new branch for one pull request: <see cref="For"/>, then when it was opened and a short
    /// random part, <c>factory/&lt;alias-slug&gt;-yyyyMMdd-HHmmss-xxxxxx</c>. Each proposal gets its
    /// own, so it is always cut from the default branch's head: a branch left by a pull request that
    /// was squash-merged, rebased or closed is never written on again.
    /// </summary>
    public static string Fresh(string repositoryAlias, DateTimeOffset at) => For(repositoryAlias) + Stamp(at);

    /// <summary>
    /// A new branch for the one-time export, <c>factory/export-&lt;alias-slug&gt;-yyyyMMdd-HHmmss-xxxxxx</c>:
    /// named apart from <see cref="Fresh"/>'s so the export's pull request is told from an edit's,
    /// and new each time, as <see cref="Fresh"/> is.
    /// </summary>
    public static string Export(string repositoryAlias, DateTimeOffset at) =>
        "factory/export-" + For(repositoryAlias)["factory/".Length..] + Stamp(at);

    private static string Stamp(DateTimeOffset at) =>
        "-" + at.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
        + "-" + Guid.NewGuid().ToString("N")[..6];

    /// <summary><c>factory/&lt;alias-slug&gt;</c>: the alias in lower case, every run of anything
    /// but a letter or a digit one hyphen, none at either end — the stem every proposal branch
    /// starts with.</summary>
    public static string For(string repositoryAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        var slug = new System.Text.StringBuilder(repositoryAlias.Length);
        foreach (var c in repositoryAlias.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }

        var text = slug.ToString().TrimEnd('-');
        return "factory/" + (text.Length == 0 ? "configuration" : text);
    }
}
