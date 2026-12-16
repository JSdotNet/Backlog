using Backlog.SharedKernel.Markdown;

namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// A decision record read as the parts <c>devbook-arc42.md</c> gives it, in its order:
/// the standing choice under the title, <c>## Why</c>, <c>## Rejected</c>,
/// <c>## Consequences</c> and an open <c>## Proposed</c> candidate. The History rows stay
/// on <see cref="DevbookDocument.History"/>, read as they always were.
/// <para>
/// Every local record was written before that shape, as <c>## Status</c>,
/// <c>## Context</c> and <c>## Decision</c>, so the legacy sections fill the same parts:
/// <c>## Decision</c> is the choice whenever the record has one, and the text under the
/// title is then its <see cref="Lead"/> — a summary, or a guideline's import note — not
/// the choice; only a record with no <c>## Decision</c> takes that text as its choice.
/// <c>## Context</c> is Why when there is no <c>## Why</c>, and an alternatives section is Rejected when
/// there is no <c>## Rejected</c>. <c>## Status</c> feeds nothing — a record's state is
/// the store's (local ADR 0044). A section no part claims, the losers of those
/// fallbacks among them, stays in <see cref="OtherSections"/>, never dropped.
/// </para>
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

    /// <summary>
    /// The parts of the record at <paramref name="path"/> from its parsed blocks. Pure:
    /// a caller holding a document in another spelling — a configured arc42 folder —
    /// reads its parts from the same blocks under the conventional path.
    /// </summary>
    public static DevbookDecisionParts Read(string path, IReadOnlyList<DevbookBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(blocks);

        var (underTitle, sections) = Split(blocks);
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
            : new DevbookDecisionChoice(headline.Content, [.. blocks.Where(block => !ReferenceEquals(block, headline))]);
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
public sealed record DevbookDecisionChoice(IReadOnlyList<MdInline> Headline, IReadOnlyList<DevbookBlock> Detail);

/// <summary>One <c>##</c> section of a record, its heading as written and its blocks.</summary>
public sealed record DevbookDecisionSection(string Heading, IReadOnlyList<DevbookBlock> Blocks)
{
    /// <summary>
    /// The section as items, in order: one per bullet and one per paragraph, so a
    /// bulleted Why reads one item per bullet and a prose one per paragraph. A table,
    /// a fence or a subheading is no item; <see cref="Blocks"/> still holds it.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MdInline>> Items { get; } =
        [.. Blocks.SelectMany(block => block switch
        {
            DevbookListBlock list => list.Items,
            DevbookParagraphBlock paragraph => [paragraph.Content],
            _ => Enumerable.Empty<IReadOnlyList<MdInline>>(),
        })];
}

/// <summary>One Consequence item and the debt records it links, as repository paths
/// in the record's own layout.</summary>
public sealed record DevbookConsequence(IReadOnlyList<MdInline> Content, IReadOnlyList<string> DebtLinks);
