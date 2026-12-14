using Backlog.Modules.Devbook.Abstractions;
using Microsoft.AspNetCore.Components;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The sync verdict badges a Devbook pane hangs beside each chapter heading of the
/// document it shows, and beside them the proof mark of a requirement, invariant or
/// quality scenario the repository's trace table holds a row for
/// (<see cref="DevbookProofMark"/>) with the flags the trace raised on it
/// (<see cref="DevbookProofFlags"/>), as the callback <c>FileView.ChapterAdornment</c> takes.
/// <para>
/// Read once per document rather than once per heading: the verdicts of one file are
/// fetched when the callback is built, grouped by anchor, and each heading looks its
/// own up by the anchor the devbook's tools give its title. A verdict filed against the
/// file itself — a unit rooted at a whole file — is drawn at the document's top-level
/// heading, the one a reader takes for the file's title.
/// </para>
/// <para>
/// Null wherever there is nothing to draw — no verdict for the file (no verdict store
/// composed, no repository the alias resolves to, no sweep spoke about it) and no
/// trace row for it — so a pane passing it changes nothing until a sweep has spoken
/// about what it shows or a run has published a trace table.
/// </para>
/// </summary>
internal static class DevbookSyncAdornment
{
    internal static Func<string, int, RenderFragment?>? For(
        IDevbookSyncVerdicts? store,
        IDevbookFolderSource? folders,
        string? repositoryAlias,
        string? documentPath,
        DevbookTraceTable? trace = null)
    {
        if (folders is null || string.IsNullOrWhiteSpace(documentPath)) return null;

        var settings = store is null && trace is null ? null : folders.Folders(repositoryAlias);
        var byAnchor = Verdicts(store, folders, repositoryAlias, documentPath, settings);
        var marks = trace?.ForDocument(documentPath, settings) ?? new Dictionary<string, DevbookTraceRow>();

        if (byAnchor.Count == 0 && marks.Count == 0) return null;

        return (title, level) =>
        {
            var anchor = HeadingAnchor.Of(title);

            if (!byAnchor.TryGetValue(anchor, out var own) && level == 1) byAnchor.TryGetValue(string.Empty, out own);
            marks.TryGetValue(anchor, out var row);

            if (own is null && row is null) return null;

            return builder =>
            {
                if (own is not null)
                {
                    builder.OpenComponent<DevbookSyncVerdictBadges>(0);
                    builder.AddComponentParameter(1, nameof(DevbookSyncVerdictBadges.Verdicts), own);
                    builder.CloseComponent();
                }

                if (row is not null)
                {
                    builder.OpenComponent<DevbookProofMark>(2);
                    builder.AddComponentParameter(3, nameof(DevbookProofMark.Row), row);
                    builder.AddComponentParameter(4, nameof(DevbookProofMark.Table), trace);
                    builder.CloseComponent();

                    builder.OpenComponent<DevbookProofFlags>(5);
                    builder.AddComponentParameter(6, nameof(DevbookProofFlags.Flags), row.Flags);
                    builder.CloseComponent();
                }
            };
        };
    }

    private static Dictionary<string, IReadOnlyList<DevbookSyncVerdict>> Verdicts(
        IDevbookSyncVerdicts? store,
        IDevbookFolderSource folders,
        string? repositoryAlias,
        string documentPath,
        IReadOnlyList<DevbookFolderSetting>? settings)
    {
        var none = new Dictionary<string, IReadOnlyList<DevbookSyncVerdict>>(StringComparer.OrdinalIgnoreCase);
        if (store is null) return none;

        var repository = folders.Resolve(".arc42", repositoryAlias).RepositoryFullName;

        if (string.IsNullOrWhiteSpace(repository)) return none;

        return store.For(repository, documentPath, settings)
            .GroupBy(verdict => verdict.Anchor, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<DevbookSyncVerdict>)[.. group.OrderByDescending(verdict => verdict.RecordedAt)],
                StringComparer.OrdinalIgnoreCase);
    }
}
