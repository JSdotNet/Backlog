using System.Runtime.CompilerServices;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;
using Backlog.UI.Components.Markdown;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The Proof fold a Devbook pane hangs under each rule chapter of the document it
/// shows (<see cref="DevbookProofFold"/>), as the callback <c>FileView.ChapterInsert</c>
/// takes: a requirement, an invariant or a quality scenario, by its own <c>meta</c>
/// block or by the trace table's row for it.
/// <para>
/// The file is split once, when the callback is built, and each heading asks by its
/// position among the file's headings — the order <see cref="MarkdownChapters.Split"/>
/// gives and the file view asks in. Null for a document with no rule chapter, so a
/// pane passing it draws every other file exactly as before.
/// </para>
/// </summary>
internal static class DevbookProofInsert
{
    private static readonly ConditionalWeakTable<string, Reading> Cache = new();

    private sealed record Reading(string Path, DevbookTraceTable? Trace, DevbookScenarioCatalog? Catalog, IReadOnlyDictionary<int, DevbookProof> Proofs);

    internal static Func<int, string, int, RenderFragment?>? For(
        IDevbookFolderSource? folders,
        string? repositoryAlias,
        string? documentPath,
        string? body,
        DevbookTraceTable? trace,
        IDevbookImageSource? images)
    {
        if (string.IsNullOrWhiteSpace(documentPath) || string.IsNullOrWhiteSpace(body)) return null;

        var settings = folders?.Folders(repositoryAlias);
        var scenarios = ScenarioImages(images);
        var catalog = scenarios?.Catalog;

        // The pane asks on every render; the same text, trace and catalog read the same.
        if (!Cache.TryGetValue(body, out var kept)
            || kept.Path != documentPath || !ReferenceEquals(kept.Trace, trace) || !ReferenceEquals(kept.Catalog, catalog))
        {
            var chapters = MarkdownChapters.Split(body);
            var rows = trace?.ForDocument(documentPath, settings);
            var read = new Dictionary<int, DevbookProof>();
            for (var position = 0; position < chapters.Count; position++)
            {
                if (DevbookProof.For(documentPath, chapters[position], trace, catalog, settings, rows) is { } proof) read[position] = proof;
            }

            kept = new Reading(documentPath, trace, catalog, read);
            Cache.AddOrUpdate(body, kept);
        }

        var proofs = kept.Proofs;

        if (proofs.Count == 0) return null;

        var store = scenarios?.Store;
        return (position, _, _) => proofs.TryGetValue(position, out var proof)
            ? builder =>
            {
                builder.OpenComponent<DevbookProofFold>(0);
                builder.SetKey(proof.Address);
                builder.AddComponentParameter(1, nameof(DevbookProofFold.Proof), proof);
                builder.AddComponentParameter(2, nameof(DevbookProofFold.Store), store);
                builder.CloseComponent();
            }
            : null;
    }

    /// <summary>Two hooks under one heading — an arc42 section's C4 view and its Proof
    /// fold — drawn one after the other; either alone when the other has nothing.</summary>
    internal static Func<int, string, int, RenderFragment?>? Combine(
        Func<int, string, int, RenderFragment?>? first,
        Func<int, string, int, RenderFragment?>? second)
    {
        if (first is null) return second;
        if (second is null) return first;

        return (position, title, level) =>
        {
            var one = first(position, title, level);
            var two = second(position, title, level);
            if (one is null) return two;
            if (two is null) return one;
            return builder =>
            {
                builder.AddContent(0, one);
                builder.AddContent(1, two);
            };
        };
    }

    /// <summary>The scenario images the pane cascades, whether it is the pane's own or
    /// the one an arc42 panel's C4 images hand on to.</summary>
    private static DevbookScenarioImages? ScenarioImages(IDevbookImageSource? images) => images switch
    {
        DevbookScenarioImages scenarios => scenarios,
        C4ViewImages c4 => ScenarioImages(c4.Next),
        _ => null
    };
}
