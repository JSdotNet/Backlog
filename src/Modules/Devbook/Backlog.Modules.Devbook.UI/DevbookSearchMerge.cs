using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// One devbook a search asks: the Brain, or one configured repository
/// (<c>.devbook/domain/devbook/features.md#unified-search</c>).
/// </summary>
/// <param name="Key">The scope member it stands for: <see cref="BrainScope.Value"/>
/// for the Brain, else the repository's alias — the value every search port
/// already takes as its repository alias.</param>
/// <param name="Label">What its chip and its group heading say.</param>
public sealed record DevbookSearchSource(string Key, string Label)
{
    /// <summary>The Brain, by the name every scope calls it.</summary>
    public static DevbookSearchSource Brain { get; } = new(BrainScope.Value, BrainScope.Name);

    /// <summary>A configured repository, labelled with its alias.</summary>
    public static DevbookSearchSource Repository(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        return new DevbookSearchSource(alias, alias);
    }

    public bool IsBrain => BrainScope.Is(Key);
}

/// <summary>
/// What one source answered: its hits, best first, or the sentence saying why it
/// could not be searched.
/// </summary>
public sealed record DevbookSearchGroup(DevbookSearchSource Source, IReadOnlyList<DevbookSearchHit> Hits, string? UnavailableMessage)
{
    public static DevbookSearchGroup For(DevbookSearchSource source, IReadOnlyList<DevbookSearchHit> hits) => new(source, hits, null);

    public static DevbookSearchGroup NotSearchable(DevbookSearchSource source, string message) => new(source, [], message);

    /// <summary>Whether this source has no database to search, rather than no
    /// chapter that matched.</summary>
    public bool IsUnavailable => UnavailableMessage is not null;
}

/// <summary>
/// How one search across several devbooks puts its answer together: one group per
/// source with the Brain's first.
/// </summary>
public static class DevbookSearchMerge
{
    /// <summary>
    /// The sources' answers in the order they are shown: the Brain's first, then
    /// the repositories in the order they were asked — their configured order.
    /// A source that answered and matched nothing has no group; one that could
    /// not be searched keeps its group, so it is named rather than silently left
    /// out.
    /// </summary>
    public static IReadOnlyList<DevbookSearchGroup> Group(IEnumerable<DevbookSearchGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        return
        [
            .. groups
                .Where(group => group.IsUnavailable || group.Hits.Count > 0)
                .Select((group, order) => (group, order))
                .OrderBy(entry => entry.group.Source.IsBrain ? 0 : 1)
                .ThenBy(entry => entry.order)
                .Select(entry => entry.group)
        ];
    }
}

/// <summary>
/// A result the reader pressed: which devbook it came from and its address there.
/// The pane opens it in place when that devbook is the one it shows, and hands it
/// to the shell to switch to when it is not.
/// </summary>
public sealed record DevbookSearchOpen(DevbookSearchSource Source, string Reference);
