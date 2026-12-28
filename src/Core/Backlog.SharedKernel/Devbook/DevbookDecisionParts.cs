using Backlog.SharedKernel.Markdown;

namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// A decision record read as its parts: the standing choice under the title,
/// <c>## Why</c>, <c>## Rejected</c>, <c>## Consequences</c> and an open
/// <c>## Proposed</c> candidate; a legacy record's sections fill the same parts
/// (.devbook/domain/devbook/requirements.md#requirement-a-decision-record-opens-as-its-parts).
/// With a <c>## Decision</c>, the text under the title is the <see cref="Lead"/>, not the
/// choice. A section no part claims stays in <see cref="OtherSections"/>; the History rows
/// stay on <see cref="DevbookDocument.History"/>.
/// </summary>
public sealed record DevbookDecisionParts(
    DevbookDecisionChoice Choice,
    DevbookDecisionSection? Why,
    DevbookDecisionSection? Rejected,
    DevbookDecisionSection? Consequences,
    IReadOnlyList<DevbookConsequence> ConsequenceItems,
    DevbookDecisionSection? Proposed,
    IReadOnlyList<DevbookDecisionSection> OtherSections)
{
    private static readonly string[] AlternativesHeadings = ["Alternatives considered", "Considered options", "Options considered"];

    /// <summary>The text under the title when <c>## Decision</c> holds the choice: shown
    /// above the parts as a note, never as the choice. Empty for a record in the new
    /// shape, whose text under the title is the choice.</summary>
    public IReadOnlyList<DevbookBlock> Lead { get; init; } = [];

    /// <summary>The record's footnotes, which any part may point at: the section the file ends
    /// on does not hold them.</summary>
    public IReadOnlyList<DevbookBlock> Notes { get; init; } = [];

    /// <summary>
    /// The parts of the record at <paramref name="path"/> from its parsed blocks. Pure:
    /// a caller holding a document in another spelling — a configured arc42 folder —
    /// reads its parts from the same blocks under the conventional path.
    /// </summary>
    public static DevbookDecisionParts Read(string path, IReadOnlyList<DevbookBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(blocks);

        var (underTitle, sections) = Split([.. blocks.Where(block => block is not DevbookFootnotesBlock)]);
        var claimed = new HashSet<DevbookDecisionSection>();

        DevbookDecisionSection? Take(params string[] headings)
        {
            foreach (var heading in headings)
            {
                var section = sections.FirstOrDefault(candidate => !claimed.Contains(candidate) && Is(candidate, heading));
                if (section is null) continue;

                claimed.Add(section);
                return section;
            }

            return null;
        }

        foreach (var status in sections.Where(section => Is(section, "Status"))) claimed.Add(status);
        foreach (var history in sections.Where(section => Is(section, "History"))) claimed.Add(history);

        var decision = Take("Decision");
        var choice = decision is not null ? ChoiceOf(decision.Blocks) : ChoiceOf(underTitle);
        var why = Take("Why") ?? Take("Context");
        var rejected = Take("Rejected") ?? Take(AlternativesHeadings);
        var consequences = Take("Consequences");
        var proposed = Take("Proposed");

        return new DevbookDecisionParts(
            choice,
            why,
            rejected,
            consequences,
            consequences is null ? [] : [.. consequences.Items.Select(item => new DevbookConsequence(item, DebtLinks(path, item)))],
            proposed,
            [.. sections.Where(section => !claimed.Contains(section))])
        {
            Lead = decision is null ? [] : underTitle,
            Notes = [.. blocks.OfType<DevbookFootnotesBlock>()],
        };
    }

    /// <summary>The blocks between the title and the first <c>##</c>, and each
    /// <c>##</c> section with its blocks, <c>###</c> and deeper included.</summary>
    private static (List<DevbookBlock> UnderTitle, List<DevbookDecisionSection> Sections) Split(IReadOnlyList<DevbookBlock> blocks)
    {
        var underTitle = new List<DevbookBlock>();
        var sections = new List<DevbookDecisionSection>();
        string? heading = null;
        var current = underTitle;
        var seenTitle = false;

        void Close()
        {
            if (heading is not null) sections.Add(new DevbookDecisionSection(heading, [.. current]));
        }

        foreach (var block in blocks)
        {
            if (block is DevbookHeadingBlock { Level: 1 })
            {
                seenTitle = true;
                continue;
            }

            if (block is DevbookHeadingBlock { Level: 2 } section)
            {
                Close();
                heading = section.Text;
                current = [];
                continue;
            }

            if (seenTitle || heading is not null) current.Add(block);
        }

        Close();
        return (underTitle, sections);
    }

    /// <summary>The headline is the paragraph the choice opens on. A choice that opens
    /// on a subsection, or on anything else, has none, and reads whole in order: a
    /// paragraph lifted out of its <c>###</c> would headline one part of the choice as if
    /// it were all of it.</summary>
    private static DevbookDecisionChoice ChoiceOf(IReadOnlyList<DevbookBlock> blocks)
    {
        var headline = blocks.FirstOrDefault() as DevbookParagraphBlock;
        return headline is null
            ? new DevbookDecisionChoice([], blocks)
            : new DevbookDecisionChoice(headline.Content, [.. blocks.Where(block => !ReferenceEquals(block, headline))])
            {
                HeadlineBlockIndex = headline.BlockIndex,
            };
    }

    private static bool Is(DevbookDecisionSection section, string heading) =>
        string.Equals(section.Heading.Trim(), heading, StringComparison.OrdinalIgnoreCase);

    /// <summary>The debt records an item links, as repository paths: each relative
    /// link resolved against the record's folder, its anchor dropped, kept when the
    /// result is a <c>tdr/</c> record.</summary>
    private static IReadOnlyList<string> DebtLinks(string recordPath, IReadOnlyList<MdInline> item) =>
        [.. item.OfType<MdLink>()
            .Select(link => Resolve(recordPath, link.Url))
            .OfType<string>()
            .Where(DevbookDocument.IsDebtRecordPath)
            .Distinct(StringComparer.Ordinal)];

    private static string? Resolve(string recordPath, string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Contains("://", StringComparison.Ordinal) || url.StartsWith('#')) return null;

        var target = url.Split('#', 2)[0].Replace('\\', '/');
        if (target.Length == 0) return null;

        var segments = new List<string>();
        if (!target.StartsWith('/'))
        {
            var normalized = recordPath.Replace('\\', '/');
            var folder = normalized.LastIndexOf('/') is var slash and >= 0 ? normalized[..slash] : string.Empty;
            segments.AddRange(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (var segment in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return string.Join('/', segments);
    }
}

/// <summary>The standing choice: its first paragraph as the headline, and every other
/// block of it below — a legacy <c>## Decision</c> often runs to <c>###</c>
/// subsections.</summary>
public sealed record DevbookDecisionChoice(IReadOnlyList<MdInline> Headline, IReadOnlyList<DevbookBlock> Detail)
{
    /// <summary>The <see cref="DevbookBlock.BlockIndex"/> of the paragraph
    /// <see cref="Headline"/> was read from; null when there is no headline, or its place in
    /// the file is unknown.</summary>
    public int? HeadlineBlockIndex { get; init; }
}

/// <summary>One <c>##</c> section of a record, its heading as written and its blocks.</summary>
public sealed record DevbookDecisionSection
{
    public DevbookDecisionSection(string heading, IReadOnlyList<DevbookBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(blocks);

        var items = new List<IReadOnlyList<MdInline>>();
        var groups = new List<DevbookItemGroup>();
        var passages = new List<DevbookDecisionPassage>();
        var tableRows = 0;
        foreach (var block in blocks)
        {
            var first = items.Count;
            switch (block)
            {
                case DevbookListBlock list:
                    items.AddRange(list.Items);
                    break;
                case DevbookParagraphBlock paragraph:
                    items.Add(paragraph.Content);
                    break;
                case DevbookTableBlock table:
                    passages.Add(new DevbookTablePassage(table));
                    tableRows += table.Table.Rows.Count;
                    break;
            }

            if (items.Count == first) continue;

            var group = new DevbookItemGroup(block.BlockIndex, first, items.Count - first);
            groups.Add(group);
            passages.Add(group);
        }

        Heading = heading;
        Blocks = blocks;
        Items = items;
        ItemGroups = groups;
        Passages = passages;
        EntryCount = items.Count + tableRows;
    }

    public string Heading { get; }

    public IReadOnlyList<DevbookBlock> Blocks { get; }

    /// <summary>
    /// The section as items, in order: one per bullet and one per paragraph, so a
    /// bulleted Why reads one item per bullet and a prose one per paragraph. A table,
    /// a fence or a subheading is no item; <see cref="Blocks"/> still holds it.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MdInline>> Items { get; }

    /// <summary><see cref="Items"/> grouped by the block each came from, in the same order
    /// and covering every item once.</summary>
    public IReadOnlyList<DevbookItemGroup> ItemGroups { get; }

    /// <summary>The <see cref="ItemGroups"/> and the section's tables, in file order. A
    /// quote, a fence or a subheading is no passage.</summary>
    public IReadOnlyList<DevbookDecisionPassage> Passages { get; }

    /// <summary>How many things the section lists: one per item, and one per table row under
    /// its header.</summary>
    public int EntryCount { get; }
}

/// <summary>One block of a section as its part draws it: a <see cref="DevbookItemGroup"/> or
/// a <see cref="DevbookTablePassage"/>.</summary>
public abstract record DevbookDecisionPassage;

/// <summary>A table of the section; its rows are no items.</summary>
public sealed record DevbookTablePassage(DevbookTableBlock Table) : DevbookDecisionPassage;

/// <summary>The run of a section's items one block gave: a list its bullets, a paragraph
/// itself.</summary>
/// <param name="BlockIndex">The block's <see cref="DevbookBlock.BlockIndex"/>.</param>
/// <param name="FirstItem">The first item's index in <see cref="DevbookDecisionSection.Items"/>.</param>
/// <param name="ItemCount">How many items the block gave; never zero.</param>
public sealed record DevbookItemGroup(int? BlockIndex, int FirstItem, int ItemCount) : DevbookDecisionPassage;

/// <summary>One Consequence item and the debt records it links, as repository paths
/// in the record's own layout.</summary>
public sealed record DevbookConsequence(IReadOnlyList<MdInline> Content, IReadOnlyList<string> DebtLinks);
