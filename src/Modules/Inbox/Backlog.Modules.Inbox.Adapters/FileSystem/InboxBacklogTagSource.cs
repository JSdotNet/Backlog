using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Inbox.Adapters.FileSystem;

/// <summary>
/// Answers the Inbox's <see cref="IBacklogTagSource"/> port over Work's published <see cref="ITaskItems"/>: the words
/// the backlog files entries under. Only general tags, without a sigil, since <see cref="InboxBacklogTarget.Compose"/>
/// drops any tag that does not open with a letter.
/// </summary>
internal sealed class InboxBacklogTagSource(ITaskItems tasks) : IBacklogTagSource
{
    public async Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default)
    {
        var entries = await tasks.ListAsync(cancellationToken).ConfigureAwait(false);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();

        // First appearance wins, the way the roadmap's source keeps its order:
        // the backlog lists its entries in rank order and the picker should not
        // shuffle a vocabulary the reader already knows.
        foreach (var tag in entries.SelectMany(entry => entry.Tags))
        {
            if (string.IsNullOrWhiteSpace(tag) || !char.IsAsciiLetter(tag[0])) continue;
            if (seen.Add(tag)) tags.Add(tag);
        }

        return tags;
    }
}
