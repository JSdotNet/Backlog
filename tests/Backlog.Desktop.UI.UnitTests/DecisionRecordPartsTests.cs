namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A decision record read as its parts, the way <c>devbook-architecture.md</c> orders them —
/// the standing choice under the title, Why, Rejected, Consequences, History and an open
/// Proposed candidate — and the legacy shape (Status, Context, Decision) read onto the
/// same parts. The real records are copies under <c>tests/Fixtures/decision-records</c>.
/// </summary>
public sealed class DecisionRecordPartsTests
{
    private const string NewShape = """
        # ADR 0099: Storage

        ```meta
        date: 2026-12-16
        ```

        One SQLite file holds the backlog.

        ## Why

        ```meta
        ```

        - The app is the only writer.
        - A backup is one file to copy.

        ## Rejected

        - **Markdown files.** Three files disagreed about one task.

        ## Consequences

        - Hand-editing is gone.
        - The lookup rests on undocumented behaviour; [TDR 0027](../tdr/0027-sha.md) records it.

        ## History

        | Date | Change | Why |
        | --- | --- | --- |
        | 2026-12-16 | One SQLite file. | The app owns editing. |
        | 2026-08-03 | Markdown files. | A task was a document. |
        """;

    private const string Path0003 = ".devbook/architecture/adr/0003-sqlite-is-the-canonical-local-task-store.md";
    private const string Path0010 = ".devbook/architecture/adr/0010-backup-is-the-database-committed-to-a-repository.md";
    private const string Path0082 = ".devbook/architecture/adr/0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md";
    private const string PathGuideline0003 = ".devbook/architecture/adr/guidelines/0003-aspire-for-web-services.md";
    private const string Path0083 = ".devbook/architecture/adr/0083-backlog-calls-no-hosted-model-and-foundry-leaves.md";

    [Fact]
    public void A_record_in_the_new_shape_reads_as_its_parts()
    {
        var document = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0099-storage.md", NewShape);
        var parts = document.Decision!;

        Assert.Equal("One SQLite file holds the backlog.", Text(parts.Choice.Headline));
        Assert.Empty(parts.Choice.Detail);
        Assert.Equal(["The app is the only writer.", "A backup is one file to copy."], parts.Why!.Items.Select(Text));
        Assert.Equal(["Markdown files. Three files disagreed about one task."], parts.Rejected!.Items.Select(Text));
        Assert.Equal(2, parts.ConsequenceItems.Count);
        Assert.Equal("Hand-editing is gone.", Text(parts.ConsequenceItems[0].Content));
        Assert.Null(parts.Proposed);
        Assert.Empty(parts.OtherSections);
        Assert.Equal(["2026-12-16", "2026-08-03"], document.History.Select(row => row.Date));
    }

    [Fact]
    public void Why_without_bullets_is_one_item_per_paragraph()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0098-x.md",
            "# X\n\nChoice.\n\n## Why\n\nFirst reason.\n\nSecond reason.\n");

        Assert.Equal(["First reason.", "Second reason."], document.Decision!.Why!.Items.Select(Text));
    }

    [Fact]
    public void A_legacy_record_reads_its_decision_as_the_choice_and_its_context_as_why()
    {
        var parts = Parse(Path0003).Decision!;

        // The headline is the decision's first paragraph; its subsections follow it.
        Assert.StartsWith("One local SQLite database is the canonical store for tasks.", Text(parts.Choice.Headline), StringComparison.Ordinal);
        Assert.Contains(parts.Choice.Detail, block => block is DevbookHeadingBlock { Level: 3, Text: "What the schema is" });
        Assert.Equal("Context", parts.Why!.Heading);
        Assert.StartsWith("Every task was a markdown document", Text(parts.Why.Items[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void Status_feeds_no_part()
    {
        var parts = Parse(Path0003).Decision!;

        Assert.DoesNotContain(parts.OtherSections, section => section.Heading == "Status");
        Assert.DoesNotContain("Accepted. Supersedes", Text(parts.Choice.Headline), StringComparison.Ordinal);
    }

    [Fact]
    public void Why_wins_over_context_and_the_context_stays_reachable()
    {
        var parts = Parse(Path0083).Decision!;

        Assert.Equal("Why", parts.Why!.Heading);
        Assert.StartsWith("One deployment, not two.", Text(parts.Why.Items[0]), StringComparison.Ordinal);
        Assert.Contains(parts.OtherSections, section => section.Heading == "Context");
    }

    [Fact]
    public void A_decision_section_is_the_choice_and_the_text_under_the_title_its_lead()
    {
        var parts = Parse(Path0083).Decision!;

        // Its Decision opens on a subsection, so no paragraph heads it: the whole
        // section is the choice, in order, rather than a paragraph lifted out of § 1.
        Assert.Empty(parts.Choice.Headline);
        Assert.Equal("1. The model-backed features are removed", Assert.IsType<DevbookHeadingBlock>(parts.Choice.Detail[0]).Text);
        Assert.StartsWith("Backlog calls no hosted model", Text(Assert.IsType<DevbookParagraphBlock>(Assert.Single(parts.Lead)).Content), StringComparison.Ordinal);
        Assert.DoesNotContain(parts.OtherSections, section => section.Heading == "Decision");
    }

    [Fact]
    public void A_record_in_both_shapes_reads_its_decision_section_as_the_choice()
    {
        var parts = Parse(Path0082).Decision!;

        Assert.StartsWith("One wiring.", Text(parts.Choice.Headline), StringComparison.Ordinal);
        Assert.StartsWith("Telemetry follows inherited ADR 0010", Text(Assert.IsType<DevbookParagraphBlock>(Assert.Single(parts.Lead)).Content), StringComparison.Ordinal);
        Assert.Equal("Why", parts.Why!.Heading);
        Assert.Empty(parts.OtherSections);
    }

    [Fact]
    public void A_guideline_reads_its_decision_as_the_choice_and_its_import_note_as_the_lead()
    {
        var parts = Parse(PathGuideline0003).Decision!;

        Assert.Equal("Web-facing and service-boundary projects are orchestrated with .NET Aspire. The minimum adoption set:", Text(parts.Choice.Headline));
        Assert.Contains(parts.Choice.Detail, block => block is DevbookListBlock);
        Assert.StartsWith("Inherited from the organization's ADR 0003", Text(Assert.IsType<DevbookParagraphBlock>(Assert.Single(parts.Lead)).Content), StringComparison.Ordinal);
        Assert.Equal(["How Backlog applies it", "Deviations and gaps"], parts.OtherSections.Select(section => section.Heading));
    }

    [Fact]
    public void A_record_with_no_decision_section_takes_the_text_under_the_title_as_its_choice()
    {
        var parts = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0099-storage.md", NewShape).Decision!;

        Assert.Equal("One SQLite file holds the backlog.", Text(parts.Choice.Headline));
        Assert.Empty(parts.Lead);
    }

    [Theory]
    [InlineData("Alternatives considered")]
    [InlineData("Considered options")]
    [InlineData("Options considered")]
    public void An_alternatives_section_fills_rejected_when_there_is_none(string heading)
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0097-x.md",
            $"# X\n\n## Decision\n\nChoice.\n\n## {heading}\n\n- **Other.** It lost.\n");

        Assert.Equal(heading, document.Decision!.Rejected!.Heading);
        Assert.Equal(["Other. It lost."], document.Decision.Rejected.Items.Select(Text));
    }

    [Fact]
    public void Rejected_wins_over_an_alternatives_section()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0096-x.md",
            "# X\n\nChoice.\n\n## Rejected\n\n- A.\n\n## Alternatives considered\n\n- B.\n");

        Assert.Equal("Rejected", document.Decision!.Rejected!.Heading);
        Assert.Contains(document.Decision.OtherSections, section => section.Heading == "Alternatives considered");
    }

    [Fact]
    public void Every_other_section_stays_reachable_in_order()
    {
        var parts = Parse(Path0010).Decision!;

        // Status feeds nothing; Context is Why, Decision the choice, Alternatives considered
        // Rejected — so Open questions is the one section no part claims.
        Assert.Equal(["Open questions"], parts.OtherSections.Select(section => section.Heading));
    }

    [Fact]
    public void An_open_proposal_is_read_with_its_candidate()
    {
        var parts = Parse(Path0010).Decision!;

        Assert.NotNull(parts.Proposed);
        Assert.StartsWith("The candidate choice: the copy also leaves out", Text(parts.Proposed.Items[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void A_heading_inside_a_fence_is_no_section()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0095-x.md",
            "# X\n\nChoice.\n\n```markdown\n## Why\n\n- Quoted.\n```\n");

        Assert.Null(document.Decision!.Why);
    }

    [Theory]
    [InlineData(".devbook/architecture/05-building-block-view.md")]
    [InlineData(".devbook/arc42/tdr/0027-x.md")]
    [InlineData(".devbook/architecture/adr/README.md")]
    [InlineData(".devbook/domain/work/domain.md")]
    public void A_file_that_is_no_decision_record_has_no_parts(string path) =>
        Assert.Null(DevbookMarkdownParser.Parse(path, NewShape).Decision);

    [Theory]
    [InlineData(".devbook/arc42/adr/guidelines/0010-otel.md")]
    [InlineData(".arc42/adr/0001-x.md")]
    public void A_guideline_and_a_legacy_layout_record_read_as_parts(string path) =>
        Assert.NotNull(DevbookMarkdownParser.Parse(path, NewShape).Decision);

    [Fact]
    public void A_consequence_resolves_its_debt_link_to_a_repository_path()
    {
        var parts = Parse(Path0010).Decision!;

        var linked = Assert.Single(parts.ConsequenceItems, item => item.DebtLinks.Count > 0);
        Assert.Equal([".devbook/architecture/tdr/0027-the-backups-sha-lookup-sends-the-default-media-type.md"], linked.DebtLinks);
    }

    [Fact]
    public void A_debt_link_resolves_in_the_legacy_layout_too()
    {
        var parts = DevbookMarkdownParser.Parse(".arc42/adr/0099-storage.md", NewShape).Decision!;

        Assert.Equal([".arc42/tdr/0027-sha.md"], parts.ConsequenceItems[1].DebtLinks);
    }

    [Theory]
    [InlineData("[ADR 0003](0003-sqlite.md)")]
    [InlineData("[the chapter](../08-crosscutting-concepts.md#storage)")]
    [InlineData("[GitHub](https://docs.github.com/en/rest)")]
    [InlineData("[TDR index](../tdr/README.md)")]
    public void A_link_to_anything_but_a_debt_record_is_no_debt_link(string link)
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0094-x.md",
            $"# X\n\nChoice.\n\n## Consequences\n\n- See {link}.\n");

        Assert.Empty(Assert.Single(document.Decision!.ConsequenceItems).DebtLinks);
    }

    [Fact]
    public void A_debt_link_with_an_anchor_resolves_to_the_file()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0093-x.md",
            "# X\n\nChoice.\n\n## Consequences\n\n- See [TDR 0001](../tdr/0001-x.md#remedy).\n");

        Assert.Equal([".devbook/arc42/tdr/0001-x.md"], Assert.Single(document.Decision!.ConsequenceItems).DebtLinks);
    }

    // --- Where each part sits in the file ---------------------------------------

    /// <summary>Every index a part carries names the block of the file the part was read
    /// from: over records in both shapes, with <c>meta</c> fences between.</summary>
    [Theory]
    [InlineData(Path0003)]
    [InlineData(Path0010)]
    [InlineData(Path0082)]
    [InlineData(Path0083)]
    [InlineData(PathGuideline0003)]
    public void Every_part_names_the_file_block_it_was_read_from(string path)
    {
        var markdown = File.ReadAllText(Fixture(path));
        var file = MarkdownPreview.ParseDocument(markdown);
        var document = DevbookMarkdownParser.Parse(path, markdown);
        var parts = document.Decision!;

        Assert.All(document.Blocks, block => Assert.Equal(FileText(file[block.BlockIndex!.Value]), PartText(block)));

        var drawn = Drawn(document).ToList();
        Assert.DoesNotContain(null, drawn);
        Assert.Equal(drawn.Count, drawn.Distinct().Count());

        if (parts.Choice.Headline.Count > 0)
        {
            Assert.Equal(Squeeze(Text(parts.Choice.Headline)), FileText(file[parts.Choice.HeadlineBlockIndex!.Value]));
        }

        // The guideline is the one fixture with no History.
        Assert.Equal(path == PathGuideline0003, document.HistoryBlockIndex is null);
    }

    [Fact]
    public void A_heading_names_itself_and_not_the_meta_fence_under_it()
    {
        var document = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0099-storage.md", NewShape);

        // 0 title, 1 its meta, 2 the choice, 3 Why, 4 its meta, 5 the list.
        Assert.Equal([0, 2, 3, 5], document.Blocks.Take(4).Select(block => block.BlockIndex));
        Assert.Equal(2, document.Decision!.Choice.HeadlineBlockIndex);
        Assert.Equal([new DevbookItemGroup(5, 0, 2)], document.Decision.Why!.ItemGroups);
        Assert.Equal(11, document.HistoryBlockIndex);
    }

    [Fact]
    public void Two_passages_with_the_same_text_keep_their_own_place()
    {
        var document = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0092-x.md", "# X\n\nSame.\n\nSame.\n\n## Why\n\nSame.\n");

        Assert.Equal(1, document.Decision!.Choice.HeadlineBlockIndex);
        Assert.Equal(2, Assert.Single(document.Decision.Choice.Detail).BlockIndex);
        Assert.Equal([new DevbookItemGroup(4, 0, 1)], document.Decision.Why!.ItemGroups);
    }

    [Fact]
    public void A_sections_items_are_grouped_by_the_block_they_came_from()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0091-x.md",
            "# X\n\nChoice.\n\n## Why\n\nLead in.\n\n- One.\n  - Nested.\n- Two.\n\n```text\nNo item.\n```\n\nClosing.\n");

        Assert.Equal(
            [new DevbookItemGroup(3, 0, 1), new DevbookItemGroup(4, 1, 3), new DevbookItemGroup(6, 4, 1)],
            document.Decision!.Why!.ItemGroups);
        Assert.Equal(["Lead in.", "One.", "Nested.", "Two.", "Closing."], document.Decision.Why.Items.Select(Text));
    }

    /// <summary>One entry per flattened bullet, per paragraph and per body row; a table's
    /// header is none.</summary>
    [Theory]
    [InlineData("| Option | Reason |\n| --- | --- |\n| A | 1 |\n| B | 2 |\n| C | 3 |", 3)]
    [InlineData("- One.\n  - Nested.\n- Two.", 3)]
    [InlineData("One.\n\nTwo.", 2)]
    [InlineData("Lead in.\n\n| Option |\n| --- |\n| A |\n| B |\n\n- One.\n\n| Option |\n| --- |\n| C |", 5)]
    [InlineData("| Option |\n| --- |", 0)]
    public void A_section_counts_its_items_and_its_table_rows(string body, int entries)
    {
        var document = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0088-x.md", $"# X\n\nChoice.\n\n## Rejected\n\n{body}\n");

        Assert.Equal(entries, document.Decision!.Rejected!.EntryCount);
    }

    /// <summary>The second choice holds lone carriage returns, so no block has a place and
    /// only the order is left to tell the two tables apart.</summary>
    [Theory]
    [InlineData("Choice.")]
    [InlineData("One.\r\rTwo.")]
    public void A_table_keeps_its_place_among_a_sections_passages(string choice)
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0087-x.md",
            $"# X\n\n{choice}\n\n## Why\n\nLead in.\n\n| First |\n| --- |\n| A |\n\n- One.\n- Two.\n\n| Second |\n| --- |\n| B |\n");
        var why = document.Decision!.Why!;

        Assert.Collection(
            why.Passages,
            passage => Assert.Equal((0, 1), ItemsOf(passage)),
            passage => Assert.Equal("First", HeaderOf(passage)),
            passage => Assert.Equal((1, 2), ItemsOf(passage)),
            passage => Assert.Equal("Second", HeaderOf(passage)));
        Assert.Equal(["Lead in.", "One.", "Two."], why.Items.Select(Text));
        Assert.Equal(2, why.ItemGroups.Count);

        static (int, int) ItemsOf(DevbookDecisionPassage passage)
        {
            var group = Assert.IsType<DevbookItemGroup>(passage);
            return (group.FirstItem, group.ItemCount);
        }

        static string HeaderOf(DevbookDecisionPassage passage) =>
            Text(Assert.Single(Assert.IsType<DevbookTablePassage>(passage).Table.Table.Header.Cells).Content);
    }

    [Fact]
    public void A_table_keeps_its_cells_and_their_alignment()
    {
        var document = DevbookMarkdownParser.Parse("x.md", "| Option | Cost |\n| :-- | --: |\n| `A` | 1 |\n");

        var table = Assert.IsType<DevbookTableBlock>(Assert.Single(document.Blocks)).Table;

        Assert.Equal(["Option", "Cost"], table.Header.Cells.Select(cell => Text(cell.Content)));
        Assert.Equal(["A", "1"], Assert.Single(table.Rows).Cells.Select(cell => Text(cell.Content)));
        Assert.Equal([MdAlign.Left, MdAlign.Right], table.Alignment);
    }

    /// <summary>The file view reads a lone carriage return as text and this parser as a line
    /// break, so the two can count differently and no place is claimed.</summary>
    [Fact]
    public void A_file_holding_a_lone_carriage_return_names_no_place()
    {
        var document = DevbookMarkdownParser.Parse(
            ".devbook/arc42/adr/0090-x.md",
            "# X\n\nOne.\r\rTwo.\n\n## Why\n\n- A.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-12-16 | A. | B. |\n");

        Assert.All(document.Blocks, block => Assert.Null(block.BlockIndex));
        Assert.All(Drawn(document), Assert.Null);
        Assert.Single(document.History);
    }

    [Fact]
    public void Windows_line_endings_keep_every_place()
    {
        var document = DevbookMarkdownParser.Parse(".devbook/arc42/adr/0089-x.md", NewShape.ReplaceLineEndings("\r\n"));

        Assert.Equal(2, document.Decision!.Choice.HeadlineBlockIndex);
        Assert.Equal(11, document.HistoryBlockIndex);
    }

    /// <summary>The index of every passage the parts view draws.</summary>
    private static IEnumerable<int?> Drawn(DevbookDocument document)
    {
        var parts = document.Decision!;
        if (parts.Choice.Headline.Count > 0) yield return parts.Choice.HeadlineBlockIndex;
        foreach (var block in parts.Lead.Concat(parts.Choice.Detail)) yield return block.BlockIndex;
        foreach (var passage in (parts.Why?.Passages ?? []).Concat(parts.Consequences?.Passages ?? []))
        {
            yield return passage switch
            {
                DevbookItemGroup group => group.BlockIndex,
                DevbookTablePassage table => table.Table.BlockIndex,
                _ => throw new InvalidOperationException($"Unknown passage {passage}."),
            };
        }

        foreach (var block in new[] { parts.Rejected, parts.Proposed }.OfType<DevbookDecisionSection>().Concat(parts.OtherSections).SelectMany(section => section.Blocks)) yield return block.BlockIndex;
        if (document.History.Count > 0) yield return document.HistoryBlockIndex;
    }

    /// <summary>A block's words without spaces, so a list this parser flattens reads as the
    /// nested one it came from. A table compares by its first row.</summary>
    private static string PartText(DevbookBlock block) => Squeeze(block switch
    {
        DevbookHeadingBlock heading => Text(MarkdownPreview.ParseInlines(heading.Text)),
        DevbookParagraphBlock paragraph => Text(paragraph.Content),
        DevbookQuoteBlock quote => Text(quote.Content),
        DevbookListBlock list => string.Concat(list.Items.Select(Text)),
        DevbookCodeBlock code => code.Text,
        DevbookDiagramBlock diagram => diagram.Text,
        DevbookTableBlock table => string.Concat(table.Table.Header.Cells.Select(cell => Text(cell.Content))),
        _ => string.Empty,
    });

    private static string FileText(MdBlock block)
    {
        return Squeeze(block switch
        {
            MdHeading heading => Text(heading.Content),
            MdParagraph paragraph => Text(paragraph.Content),
            MdQuote quote => Text(quote.Content),
            MdList list => ListText(list),
            MdCode code => code.Text,
            MdTable table => string.Concat(table.Header.Cells.Select(cell => Text(cell.Content))),
            _ => string.Empty,
        });

        static string ListText(MdList list) =>
            string.Concat(list.Items.Select(item => Text(item.Content) + string.Concat(item.Nested.Select(ListText))));
    }

    private static string Squeeze(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    private static DevbookDocument Parse(string path) =>
        DevbookMarkdownParser.Parse(path, File.ReadAllText(Fixture(path)));

    private static string Fixture(string path) =>
        System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "decision-records", System.IO.Path.GetFileName(path));

    private static string Text(IReadOnlyList<MdInline> content) =>
        string.Concat(content.Select(inline => inline switch
        {
            MdText text => text.Text,
            MdStrong strong => strong.Text,
            MdEm em => em.Text,
            MdCodeSpan code => code.Text,
            MdLink link => link.Text,
            _ => string.Empty,
        })).Trim();
}
