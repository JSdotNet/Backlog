using Backlog.Infrastructure.GitHub;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

public class Arc42DevbookTests
{
    private static string PlainText(IEnumerable<MdInline> inlines) =>
        string.Concat(inlines.Select(i => i switch
        {
            MdText t => t.Text,
            MdStrong s => s.Text,
            MdEm e => e.Text,
            MdCodeSpan c => c.Text,
            MdTag g => "#" + g.Tag,
            MdLink l => l.Text,
            _ => string.Empty
        }));

    [Fact]
    public void Keeps_level_two_headings_as_architecture_headings()
    {
        var document = DevbookMarkdownParser.Parse(".arc42/05-building-block-view.md", "# Building Block View\n\n## Level 1\n\nDetails");

        Assert.Equal("Building Block View", document.Title);
        Assert.Contains(document.Blocks, block => block is DevbookHeadingBlock { Level: 2, Text: "Level 1" });
        Assert.DoesNotContain(document.Blocks, block => block.GetType().Name.Contains("SubItem", StringComparison.Ordinal));
    }

    [Fact]
    public void Reads_heading_metadata_status_and_related_links()
    {
        var document = DevbookMarkdownParser.Parse(
            ".arc42/01-introduction-and-goals.md",
            "# Introduction\n```meta\nstatus: active\nrelated: [adr/0001-test.md, .tech/shared.md]\n```\n\nText");

        Assert.Equal("active", document.Metadata.Status);
        Assert.Equal(["adr/0001-test.md", ".tech/shared.md"], document.Metadata.Related);
    }

    [Fact]
    public void Content_blocks_skip_document_heading_metadata()
    {
        var document = DevbookMarkdownParser.Parse(
            ".arc42/adr/0001-test.md",
            """
            # ADR 0001: Test decision
            ```meta
            status: accepted
            related: [.arc42/04-solution-strategy.md]
            ```

            ## Status

            Accepted - this decision is final.
            """);

        Assert.Contains(document.Blocks, block => block is DevbookHeadingBlock { Level: 1, Text: "ADR 0001: Test decision" });
        Assert.DoesNotContain(document.ContentBlocks, block => block is DevbookHeadingBlock { Level: 1 });
        var statusHeading = Assert.IsType<DevbookHeadingBlock>(document.ContentBlocks.First());
        Assert.Equal("Status", statusHeading.Text);
    }

    [Fact]
    public void Turns_mermaid_fences_into_reusable_diagram_blocks()
    {
        var document = DevbookMarkdownParser.Parse(
            ".arc42/05-building-block-view.md",
            "# Building Block View\n\n```mermaid\nC4Context\ntitle System Context\n```\n\nAfter");

        var diagram = Assert.IsType<DevbookDiagramBlock>(document.Blocks.Single(block => block is DevbookDiagramBlock));
        Assert.Equal("mermaid", diagram.Language);
        Assert.Equal("System Context", diagram.Title);
        Assert.Equal(1, document.DiagramCount);
    }

    [Fact]
    public async Task Reads_arc42_index_order_when_available()
    {
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".arc42", "_meta"));
        File.WriteAllText(Path.Combine(root, ".arc42", "01-first.md"), "# First");
        File.WriteAllText(Path.Combine(root, ".arc42", "02-second.md"), "# Second");
        File.WriteAllText(Path.Combine(root, ".arc42", "_meta", "index.json"), """
            {
              "schemaVersion": 1,
              "entries": [
                { "type": "file", "path": ".arc42/02-second.md" },
                { "type": "file", "path": ".arc42/01-first.md" }
              ]
            }
            """);

        var catalog = await Arc42DevbookReader.LoadAsync(root);

        Assert.True(catalog.Exists);
        Assert.Equal(["Second", "First"], catalog.Documents.Select(document => document.Title));
    }

    [Fact]
    public async Task Reads_a_remapped_folders_index_against_the_repository_root()
    {
        // The generator spells every index entry from the repository root down,
        // whatever folder it writes the index into — so a folder pointed at
        // docs/arch carries entries reading docs/arch/... . Resolving those
        // against the folder's own parent went looking under docs/docs/arch,
        // matched nothing, and left the panel a folder that exists with no
        // documents in it and no chapter to open.
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var root = temp.Path;
        var folder = Path.Combine(root, "docs", "arch");
        Directory.CreateDirectory(Path.Combine(folder, "_meta"));
        Directory.CreateDirectory(Path.Combine(folder, "adr"));
        File.WriteAllText(Path.Combine(folder, "adr", "0001-test.md"), "# ADR 0001");
        File.WriteAllText(Path.Combine(folder, "_meta", "index.json"), """
            {
              "schemaVersion": 1,
              "entries": [
                { "type": "file", "path": "docs/arch/adr/0001-test.md" }
              ]
            }
            """);

        var catalog = await Arc42DevbookReader.LoadFolderAsync(folder, root);

        var document = Assert.Single(catalog.Documents);
        Assert.Equal("docs/arch/adr/0001-test.md", document.Path);
        Assert.Equal("ADR 0001", document.Title);
    }

    [Fact]
    public async Task Names_documents_from_the_folders_parent_when_it_sits_outside_the_repository()
    {
        // A configured folder may name somewhere off the clone entirely. Spelling
        // its documents relative to a repository that does not contain them would
        // produce a path climbing out of the root the writer checks against, so
        // the folder's own parent stands in and the last segment is what a
        // selection carries.
        using var repositoryTemp = new TemporaryDirectory("backlog-arc42-tests");
        var repository = repositoryTemp.Path;
        using var elsewhereTemp = new TemporaryDirectory("backlog-arc42-tests");
        var elsewhere = elsewhereTemp.Path;
        var folder = Path.Combine(elsewhere, "arch");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "08-concepts.md"), "# Concepts");

        var catalog = await Arc42DevbookReader.LoadFolderAsync(folder, repository);

        Assert.Equal("arch/08-concepts.md", Assert.Single(catalog.Documents).Path);
    }

    [Fact]
    public async Task Counts_only_adr_and_tdr_files_as_decision_records()
    {
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".arc42", "_meta"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42", "adr"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42", "tdr"));
        File.WriteAllText(Path.Combine(root, ".arc42", "01-introduction-and-goals.md"), """
            # Intro
            ```meta
            status: active
            ```
            """);
        File.WriteAllText(Path.Combine(root, ".arc42", "adr", "0001-test.md"), """
            # ADR 0001
            ```meta
            status: accepted
            ```
            """);
        File.WriteAllText(Path.Combine(root, ".arc42", "tdr", "0001-test.md"), """
            # TDR 0001
            ```meta
            status: draft
            ```
            """);
        File.WriteAllText(Path.Combine(root, ".arc42", "_meta", "index.json"), """
            {
              "schemaVersion": 1,
              "entries": [
                { "type": "file", "path": ".arc42/01-introduction-and-goals.md" },
                { "type": "directory", "path": ".arc42/adr", "children": [
                  { "type": "file", "path": ".arc42/adr/0001-test.md" }
                ] },
                { "type": "directory", "path": ".arc42/tdr", "children": [
                  { "type": "file", "path": ".arc42/tdr/0001-test.md" }
                ] }
              ]
            }
            """);

        var catalog = await Arc42DevbookReader.LoadAsync(root);

        Assert.Equal(2, catalog.DecisionRecordCount);
        Assert.False(Arc42DevbookCatalog.IsDecisionRecord(".arc42/01-introduction-and-goals.md"));
        Assert.True(Arc42DevbookCatalog.IsDecisionRecord(".arc42/adr/0001-test.md"));
        Assert.True(Arc42DevbookCatalog.IsDecisionRecord(".arc42/tdr/0001-test.md"));
    }


    [Fact]
    public void Parses_ordinary_architecture_prose_as_readable_blocks()
    {
        var document = DevbookMarkdownParser.Parse(".arc42/08-crosscutting-concepts.md", "# Concepts\n\nA **safe** [link](https://example.com).\n\n- one\n- two");

        var paragraph = Assert.IsType<DevbookParagraphBlock>(document.Blocks[1]);
        Assert.Equal("A safe link.", PlainText(paragraph.Content));
        var list = Assert.IsType<DevbookListBlock>(document.Blocks[2]);
        Assert.Equal(["one", "two"], list.Items.Select(PlainText));
    }

    // ---- a decision record's history file ----------------------------------------

    private static string HistoryFile(string change) =>
        $"# A record History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-12-20 | {change} | Moved out. |\n| 2026-09-01 | The first choice. | It came first. |\n";

    private static void WriteAll(string folder, params (string Relative, string Text)[] files)
    {
        foreach (var (relative, text) in files)
        {
            var path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    [Theory]
    [InlineData(".arc42", false)]
    [InlineData(".devbook/arc42", false)]
    [InlineData("docs/arch", false)]
    [InlineData("docs/arch", true)]
    public async Task A_history_file_gives_its_record_its_rows_and_is_no_document(string folder, bool indexed)
    {
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var arc42 = Path.Combine(temp.Path, folder.Replace('/', Path.DirectorySeparatorChar));
        WriteAll(arc42,
            ("adr/0001-local.md", "# ADR 0001: Local\n\nThe choice.\n"),
            ("adr/guidelines/0001-guide.md", "# ADR 0001: Guide\n\nThe rule.\n"),
            ("adr/history/0001-local.md", HistoryFile("The local change.")),
            ("adr/history/guidelines/0001-guide.md", HistoryFile("The guideline change.")));
        if (indexed)
        {
            WriteAll(arc42, ("_meta/index.json", $$"""
                {
                  "schemaVersion": 1,
                  "entries": [
                    { "type": "file", "path": "{{folder}}/adr/0001-local.md" },
                    { "type": "file", "path": "{{folder}}/adr/guidelines/0001-guide.md" },
                    { "type": "file", "path": "{{folder}}/adr/history/0001-local.md" },
                    { "type": "file", "path": "{{folder}}/adr/history/guidelines/0001-guide.md" }
                  ]
                }
                """));
        }

        var catalog = await Arc42DevbookReader.LoadFolderAsync(arc42, temp.Path);

        Assert.Equal([$"{folder}/adr/0001-local.md", $"{folder}/adr/guidelines/0001-guide.md"], catalog.Documents.Select(document => document.Path));
        Assert.Equal(2, catalog.InConventionalSpelling(Arc42At(folder)).DecisionRecordCount);
        Assert.Equal(["The local change.", "The guideline change."], catalog.Documents.Select(document => document.StandingChoice?.Change));
        Assert.Equal(["The first choice."], catalog.Documents[0].Superseded.Select(row => row.Change));
        Assert.Equal(
            [$"{folder}/adr/history/0001-local.md", $"{folder}/adr/history/guidelines/0001-guide.md"],
            catalog.Documents.Select(document => document.HistoryPath));
    }

    /// <summary>The whole area is asked for, so a snapshot fetches a history file with its
    /// record.</summary>
    [Theory]
    [InlineData(false, "The record's own row.")]
    [InlineData(true, "The file's row.")]
    public async Task A_record_read_from_a_branch_shows_its_history_files_rows_or_else_its_own(bool historyFile, string standing)
    {
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var arc42 = Path.Combine(temp.Path, ".arc42");
        WriteAll(arc42, ("adr/0001-x.md", "# ADR 0001: X\n\nThe choice.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-01-01 | The record's own row. | Why. |\n"));
        if (historyFile) WriteAll(arc42, ("adr/history/0001-x.md", HistoryFile("The file's row.")));
        var folders = new FakeDevbookFolderSource(temp.Path, new DevbookFolderSetting(".arc42", "Architecture", ".arc42")) { Source = DevbookSourceKind.Branch };

        var catalog = await new Arc42DevbookStore(folders).LoadAsync("backlog");

        Assert.Equal(standing, Assert.Single(catalog.Documents).StandingChoice?.Change);
        Assert.Equal([(".arc42", (string?)null)], folders.Prepared);
    }

    [Theory]
    [InlineData(null, "The record's own row.", null)]
    [InlineData("The file's row.", "The file's row.", ".arc42/adr/history/0001-x.md")]
    [InlineData("", null, ".arc42/adr/history/0001-x.md")]
    public async Task A_records_own_history_shows_only_without_a_history_file(string? fileRow, string? standing, string? historyPath)
    {
        using var temp = new TemporaryDirectory("backlog-arc42-tests");
        var arc42 = Path.Combine(temp.Path, ".arc42");
        WriteAll(arc42, ("adr/0001-x.md", "# ADR 0001: X\n\nThe choice.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-01-01 | The record's own row. | Why. |\n"));
        if (fileRow is not null) WriteAll(arc42, ("adr/history/0001-x.md", fileRow.Length == 0 ? "# X History\n" : HistoryFile(fileRow)));

        var document = Assert.Single((await Arc42DevbookReader.LoadAsync(temp.Path)).Documents);

        Assert.Equal(standing, document.StandingChoice?.Change);
        Assert.Equal(historyPath, document.HistoryPath);
        Assert.Equal(historyPath is null, document.HistoryBlockIndex is not null);
    }

    // ---- the surface's spelling of a folder pointed elsewhere -------------------

    private static IReadOnlyList<DevbookFolderSetting> Arc42At(string path) =>
    [
        .. DevbookFolderSetting.Defaults().Select(folder =>
            string.Equals(folder.Key, ".arc42", StringComparison.OrdinalIgnoreCase) ? folder with { Path = path }
            : string.Equals(folder.Key, ".design", StringComparison.OrdinalIgnoreCase) ? folder with { Path = "defaults/design" }
            : folder)
    ];

    [Theory]
    [InlineData("defaults/arc42", "defaults/arc42/adr/0001-x.md", ".arc42/adr/0001-x.md")]
    [InlineData("defaults/arc42", "defaults/arc42/building-blocks/api.md", ".arc42/building-blocks/api.md")]
    [InlineData("docs/arch", "docs/arch/tdr/0001-x.md", ".arc42/tdr/0001-x.md")]
    [InlineData("defaults/arc42", "defaults/arc42/adr/README.md", ".arc42/adr/README.md")]
    [InlineData("defaults/arc42", "defaults/arc42\\02-constraints.md", ".arc42/02-constraints.md")]
    public void A_path_under_an_overridden_folder_reads_in_the_conventional_spelling(string configured, string path, string expected) =>
        Assert.Equal(expected, Arc42DevbookCatalog.ConventionalPath(path, Arc42At(configured)));

    [Theory]
    [InlineData(".arc42/adr/0001-x.md")]
    [InlineData(".devbook/arc42/adr/0001-x.md")]
    [InlineData("defaults/design/x.md")]
    [InlineData("src/Program.cs")]
    public void A_conventional_path_or_another_sections_path_is_left_as_it_was(string path) =>
        Assert.Equal(path, Arc42DevbookCatalog.ConventionalPath(path, Arc42At("defaults/arc42")));

    [Fact]
    public void The_classifiers_read_an_overridden_folder_through_the_conventional_spelling()
    {
        var folders = Arc42At("defaults/arc42");
        string At(string path) => Arc42DevbookCatalog.ConventionalPath(path, folders);

        Assert.True(Arc42DevbookCatalog.IsArchitectureDecision(At("defaults/arc42/adr/0001-x.md")));
        Assert.True(Arc42DevbookCatalog.IsBuildingBlock(At("defaults/arc42/building-blocks/api.md")));
        Assert.True(Arc42DevbookCatalog.IsDebtRecord(Arc42DevbookCatalog.ConventionalPath("docs/arch/tdr/0001-x.md", Arc42At("docs/arch"))));
        Assert.False(Arc42DevbookCatalog.IsArchitectureDecision(At("defaults/arc42/adr/README.md")));
    }

    [Fact]
    public void A_catalog_in_the_conventional_spelling_keeps_its_documents_otherwise_and_is_itself_when_nothing_moves()
    {
        var overridden = new Arc42DevbookCatalog("root", true,
        [
            DevbookMarkdownParser.Parse("defaults/arc42/adr/0001-x.md", "# ADR 0001: X\n\nWhy.\n"),
            DevbookMarkdownParser.Parse("defaults/arc42/02-constraints.md", "# Constraints\n\nLimits.\n")
        ]);

        var surface = overridden.InConventionalSpelling(Arc42At("defaults/arc42"));

        Assert.Equal([".arc42/adr/0001-x.md", ".arc42/02-constraints.md"], surface.Documents.Select(document => document.Path));
        Assert.Equal(["ADR 0001: X", "Constraints"], surface.Documents.Select(document => document.Title));
        Assert.Equal(["defaults/arc42/adr/0001-x.md", "defaults/arc42/02-constraints.md"], overridden.Documents.Select(document => document.Path));

        var conventional = new Arc42DevbookCatalog("root", true, [DevbookMarkdownParser.Parse(".devbook/arc42/adr/0001-x.md", "# X\n")]);
        Assert.Same(conventional, conventional.InConventionalSpelling(Arc42At("defaults/arc42")));
    }

    private static GitHubSettingsStore ConfiguredSettings(string repo)
    {
        var path = Path.Combine(repo, "github.json");
        var settings = new GitHubSettingsStore(path);
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        settings.SetRepositories(repositories);
        settings.SetCloneDirectory("backlog", repo);
        return settings;
    }

}

