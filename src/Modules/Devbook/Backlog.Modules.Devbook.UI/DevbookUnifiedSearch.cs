using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// One question asked of the Brain and every configured repository's devbook at
/// once (<c>.devbook/domain/devbook/features.md#unified-search</c>).
/// <para>
/// Each source is searched in its own database through the port one devbook
/// already answers through — <see cref="IDevbookSearch"/>, by words — so nothing
/// here opens SQLite or learns where a database lives. What this adds is the
/// asking of several and the putting together, which <see cref="DevbookSearchMerge"/>
/// does.
/// </para>
/// <para>
/// Words are the only tier: no question is embedded (local ADR 0004, as amended
/// by local ADR 0083). They answer synchronously, on the keystroke that asked.
/// </para>
/// </summary>
public sealed class DevbookUnifiedSearch
{
    private readonly Func<IReadOnlyList<DevbookSearchSource>> _sources;
    private readonly IDevbookSearch _repositoryWords;
    private readonly IDevbookSearch? _brainWords;
    private readonly Func<string?>? _brainFolderProblem;

    /// <param name="sources">The devbooks there are to search, in the order their
    /// chips are drawn: the Brain first, then the repositories as configured.</param>
    /// <param name="repositoryWords">Search by words, for a repository alias.</param>
    /// <param name="brainWords">Search by words over the Brain, or null in a host
    /// that composes no Brain.</param>
    /// <param name="brainFolderProblem">Why the Brain folder cannot be read, when it
    /// cannot — said instead of "no index" for a Brain that has no folder.</param>
    public DevbookUnifiedSearch(
        Func<IReadOnlyList<DevbookSearchSource>> sources,
        IDevbookSearch repositoryWords,
        IDevbookSearch? brainWords,
        Func<string?>? brainFolderProblem = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(repositoryWords);

        _sources = sources;
        _repositoryWords = repositoryWords;
        _brainWords = brainWords;
        _brainFolderProblem = brainFolderProblem;
    }

    /// <summary>
    /// The search the way the hosts compose it: the Brain through its own folder
    /// source, every configured repository with a devbook through the repository
    /// ports. Resolved rather than injected, as the pane resolves the Brain, so a
    /// host — or a test — that composes no Brain gets a search without it instead of failing on construction.
    /// </summary>
    public static DevbookUnifiedSearch From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var scope = services.GetRequiredService<DevbookScope>();
        var repositories = services.GetRequiredService<GitHubSettingsStore>();
        var personal = services.GetService<IDevbookPersonalSource>();

        return new DevbookUnifiedSearch(
            () => Sources(scope, repositories, personal),
            services.GetRequiredService<IDevbookSearch>(),
            personal is null ? null : new DevbookFullTextSearch(personal),
            personal is null
                ? null
                : () => personal.Resolve(personal.FolderKey) is { Available: false, Message: { Length: > 0 } message } ? message : null);
    }

    /// <summary>The Brain, when the host composes one, then
    /// every configured repository that has a devbook to read, in the registry's
    /// order. A repository with no devbook folders is not a source: it has no
    /// devbook, which is different from a devbook with no index yet.</summary>
    private static IReadOnlyList<DevbookSearchSource> Sources(DevbookScope scope, GitHubSettingsStore repositories, IDevbookPersonalSource? personal)
    {
        var sources = new List<DevbookSearchSource>();
        if (personal is not null && scope.BrainOffered) sources.Add(DevbookSearchSource.Brain);

        foreach (var repository in repositories.Current.Repositories)
        {
            if (scope.VisibleAreas(repository.Alias).Count > 0) sources.Add(DevbookSearchSource.Repository(repository.Alias));
        }

        return sources;
    }

    /// <summary>What the chips offer besides Everywhere, in their order.</summary>
    public IReadOnlyList<DevbookSearchSource> Sources() => _sources();

    /// <summary>
    /// The words answer, grouped: every source under Everywhere
    /// (<paramref name="only"/> null), or the one source a chip names.
    /// Synchronous, so the panel draws it on the keystroke that asked.
    /// <paramref name="brainFilter"/> narrows the Brain's group to the notes it
    /// keeps, by path — the life lens, while the pane shows the Brain (local ADR
    /// 0076 §1); null keeps every note.
    /// </summary>
    public IReadOnlyList<DevbookSearchGroup> Search(string? query, DevbookSearchSource? only, int limit, Func<string, bool>? brainFilter = null) =>
        DevbookSearchMerge.Group(Words(query, only, limit, brainFilter));

    /// <summary>The words answer per source, in the order the sources were asked
    /// and not yet grouped.</summary>
    public IReadOnlyList<DevbookSearchGroup> Words(string? query, DevbookSearchSource? only, int limit, Func<string, bool>? brainFilter = null) =>
        [.. Asked(only).Select(source => WordsOf(source, query, limit, source.IsBrain ? brainFilter : null))];

    private IEnumerable<DevbookSearchSource> Asked(DevbookSearchSource? only)
    {
        var sources = _sources();
        return only is null
            ? sources
            : sources.Where(source => string.Equals(source.Key, only.Key, StringComparison.OrdinalIgnoreCase));
    }

    private DevbookSearchGroup WordsOf(DevbookSearchSource source, string? query, int limit, Func<string, bool>? filter)
    {
        var search = source.IsBrain ? _brainWords : _repositoryWords;
        if (search is null) return DevbookSearchGroup.NotSearchable(source, BrainIndexMissing);

        var answer = search.Search(query, AliasOf(source), scope: null, AskFor(limit, filter));

        return answer.IsUnavailable
            ? DevbookSearchGroup.NotSearchable(source, source.IsBrain ? BrainUnavailableMessage() : answer.UnavailableMessage!)
            : DevbookSearchGroup.For(source, Kept(answer.Hits, filter, limit));
    }

    /// <summary>How many hits to ask a source for: more under a filter, so the
    /// notes it drops do not leave the group short. A heuristic: a Brain whose
    /// matches are mostly of the other life can still come back short.</summary>
    private static int AskFor(int limit, Func<string, bool>? filter) =>
        filter is null ? limit : Math.Max(limit, limit * FilterHeadroom);

    /// <summary>The hits <paramref name="filter"/> keeps, up to
    /// <paramref name="limit"/>; every hit without one.</summary>
    private static IReadOnlyList<DevbookSearchHit> Kept(IReadOnlyList<DevbookSearchHit> hits, Func<string, bool>? filter, int limit) =>
        filter is null ? hits : [.. hits.Where(hit => filter(hit.Chapter.Path)).Take(limit)];

    /// <summary>How many times the limit a filtered source is asked for.</summary>
    private const int FilterHeadroom = 4;

    /// <summary>The alias a search port takes: null for the Brain, whose source
    /// answers the unscoped question.</summary>
    private static string? AliasOf(DevbookSearchSource source) => source.IsBrain ? null : source.Key;

    /// <summary>The Brain in its own words. The repository sentence speaks of
    /// "this repository's devbook index", which the Brain is not; and a Brain with
    /// no folder at all is told that, not that an index is missing.</summary>
    private string BrainUnavailableMessage() => _brainFolderProblem?.Invoke() ?? BrainIndexMissing;

    private const string BrainIndexMissing =
        "Search needs the Brain's index, which has not been built yet. Backlog builds it in the background when the Brain is opened — try again in a moment.";
}
