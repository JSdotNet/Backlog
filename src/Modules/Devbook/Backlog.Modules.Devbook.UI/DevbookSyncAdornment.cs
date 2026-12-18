using Backlog.Modules.Devbook.Abstractions;
using Microsoft.AspNetCore.Components;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The sync verdict badges a Devbook pane hangs beside each chapter heading, with the
/// proof mark (<see cref="DevbookProofMark"/>) and flags (<see cref="DevbookProofFlags"/>)
/// of a rule chapter the trace table holds, as the callback <c>FileView.ChapterAdornment</c>
/// takes. Verdicts are read once per document and looked up by anchor; a file-level verdict
/// sits at the top-level heading. Null wherever there is nothing to draw.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/features.md#sync-verdicts-beside-a-chapter</remarks>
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
