using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// The areas of a Brain (local ADR 0026 §2): the ones its <c>CONVENTIONS.md</c>
/// declares, or the PARA set when it declares none, then every other top folder
/// holding a note, minus the folders its <c>Ignore</c> section lists —
/// <c>requirements.md#the-areas-are-the-declared-ones-then-the-discovered-ones</c>
/// and <c>requirements.md#an-ignored-folder-has-no-tab</c> in the devbook context,
/// from the parsing side.
/// </summary>
public class BrainConventionsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-conventions");

    [Fact]
    public void A_table_declares_the_areas_in_its_order()
    {
        var areas = BrainConventions.Parse("""
            # Conventions

            ## Areas

            | Area | Folder |
            |------|--------|
            | Work | work |
            | Home life | `home` |
            """);

        Assert.Equal([new BrainArea("Work", "work", 1), new BrainArea("Home life", "home", 2)], areas);
    }

    [Fact]
    public void A_table_s_order_column_wins_over_the_row_order()
    {
        var areas = BrainConventions.Parse("""
            ## Areas

            | Name | Folder | Order |
            |---|---|---|
            | Later | later | 2 |
            | Unnumbered | unnumbered | |
            | First | first | 1 |
            """);

        Assert.Equal(["first", "later", "unnumbered"], areas.Select(area => area.Folder));
        Assert.Equal([1, 2, 3], areas.Select(area => area.Order));
    }

    [Fact]
    public void A_list_declares_the_areas_with_or_without_names()
    {
        var areas = BrainConventions.Parse("""
            # Conventions

            ### Areas

            - Inbox — `_inbox`
            - `projects`
            - people
            * Side work: `side-work`
            """);

        Assert.Equal(
            [
                new BrainArea("Inbox", "_inbox", 1),
                new BrainArea("Projects", "projects", 2),
                new BrainArea("People", "people", 3),
                new BrainArea("Side work", "side-work", 4)
            ],
            areas);
    }

    [Fact]
    public void Only_the_areas_section_is_read()
    {
        var areas = BrainConventions.Parse("""
            # Conventions

            - not an area

            ## Areas

            - `work`

            ```markdown
            - `fenced`
            ```

            ## Naming

            - `naming`
            """);

        Assert.Equal(["work"], areas.Select(area => area.Folder));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("C:")]
    public void A_folder_that_is_not_one_plain_segment_is_skipped(string folder)
    {
        var areas = BrainConventions.Declared($"## Areas\n\n- `{folder}`\n- `kept`\n");

        Assert.Equal(["kept"], areas.Select(area => area.Folder));
    }

    [Fact]
    public void A_byte_order_mark_does_not_hide_the_first_heading()
    {
        var areas = BrainConventions.Declared("﻿## Areas\n\n- `work`\n");

        Assert.Equal(["work"], areas.Select(area => area.Folder));
    }

    [Fact]
    public void A_holds_column_is_read()
    {
        var areas = BrainConventions.Declared("## Areas\n\n| Area | Folder | Holds |\n|:---|:---:|---|\n| Clients | `clients` | One folder per client. |\n");

        Assert.Equal([new BrainArea("Clients", "clients", 1, "One folder per client.")], areas);
    }

    [Fact]
    public void A_folder_declared_twice_counts_once()
    {
        var areas = BrainConventions.Declared("## Areas\n\n- `work`\n- Work again — `Work`\n- `home`\n");

        Assert.Equal([new BrainArea("Work", "work", 1), new BrainArea("Home", "home", 2)], areas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("# Conventions\n\nNo areas here.\n")]
    [InlineData("## Areas\n\nNone declared yet.\n")]
    public void Nothing_declared_is_the_para_set(string? markdown)
    {
        Assert.Empty(BrainConventions.Declared(markdown));
        Assert.Equal(
            ["_inbox", "projects", "areas", "resources", "someday", "archive"],
            BrainConventions.Parse(markdown).Select(area => area.Folder));
    }

    [Fact]
    public void A_brain_without_conventions_reads_as_para()
    {

        Assert.Same(BrainConventions.Para, BrainConventions.Read(_temp.Path));
        Assert.Same(BrainConventions.Para, BrainConventions.Read(null));
    }

    [Fact]
    public void A_brain_s_conventions_file_is_read_from_its_root()
    {
        File.WriteAllText(_temp.Combine(BrainConventions.FileName), "## Areas\n\n- Work — `work`\n- Home — `home`\n");

        Assert.Equal(["work", "home"], BrainConventions.Read(_temp.Path).Select(area => area.Folder));
    }

    [Fact]
    public void An_ignore_list_names_its_folders_in_backticks_or_bare()
    {
        var ignored = BrainConventions.Ignored("""
            # Conventions

            - `not-ignored`

            ## Areas

            - `work`

            ## Ignore

            - `_templates`
            - Attachments — `attachments`
            - scratch
            - `Scratch`
            - `../escape`

            ```markdown
            - `fenced`
            ```

            ## Notes

            - `notes`
            """);

        Assert.Equal(["_templates", "attachments", "scratch"], ignored);
    }

    [Fact]
    public void An_ignore_table_reads_its_folder_column()
    {
        var ignored = BrainConventions.Ignored("""
            ### ignore

            | Folder | Why |
            |---|---|
            | `_templates` | Note templates. |
            | Product | An agent's scratch. |
            """);

        Assert.Equal(["_templates", "Product"], ignored);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("## Areas\n\n- `work`\n")]
    public void No_ignore_section_ignores_nothing(string? markdown)
    {
        Assert.Empty(BrainConventions.Ignored(markdown));
    }

    [Fact]
    public void Discovered_areas_follow_the_declared_ones_by_folder_name()
    {
        var declared = BrainConventions.Declared("## Areas\n\n- Work — `work`\n- `missing`\n");

        var areas = BrainConventions.Resolve(
            declared,
            [],
            ["zeta", "work", "Meetings", "alpha", "empty", "_drafts"],
            folder => folder != "empty");

        Assert.Equal(
            [
                new BrainArea("Work", "work", 1),
                new BrainArea("Missing", "missing", 2),
                // Ordinal and case-insensitive, as .NET compares: upper case, so
                // an underscore sorts after the letters.
                new BrainArea("Alpha", "alpha", 3),
                new BrainArea("Meetings", "Meetings", 4),
                new BrainArea("Zeta", "zeta", 5),
                new BrainArea("Drafts", "_drafts", 6)
            ],
            areas);
    }

    /// <summary>The twin of brain.test.mjs's dotless-ı case: <c>ı</c> (U+0131) is
    /// no <c>I</c> to an ordinal ignore-case comparison.</summary>
    [Fact]
    public void Dotless_i_keeps_its_case()
    {
        var areas = BrainConventions.Resolve(BrainConventions.Declared("## Areas\n\n- `work`\n"), ["ILIK"], ["ılık", "kitap"], _ => true);

        Assert.Equal(["work", "kitap", "ılık"], areas.Select(area => area.Folder));
    }

    [Fact]
    public void A_declared_area_matches_its_folder_whatever_the_case()
    {
        var declared = BrainConventions.Declared("## Areas\n\n- `projects`\n");

        var areas = BrainConventions.Resolve(declared, [], ["Projects"], _ => true);

        Assert.Equal(["projects"], areas.Select(area => area.Folder));
    }

    [Fact]
    public void With_nothing_declared_the_para_set_leads_the_discovered_areas()
    {
        var areas = BrainConventions.Resolve([], [], ["projects", "meetings"], _ => true);

        Assert.Equal(
            ["_inbox", "projects", "areas", "resources", "someday", "archive", "meetings"],
            areas.Select(area => area.Folder));
        Assert.Equal(Enumerable.Range(1, 7), areas.Select(area => area.Order));
    }

    [Fact]
    public void Nothing_declared_and_nothing_discovered_is_the_para_set_itself()
    {
        Assert.Same(BrainConventions.Para, BrainConventions.Resolve([], [], ["projects", "empty"], folder => folder == "projects"));
    }

    [Fact]
    public void An_ignored_folder_is_never_an_area_even_when_declared()
    {
        var declared = BrainConventions.Declared("## Areas\n\n- `_inbox`\n- Templates — `_templates`\n");

        var areas = BrainConventions.Resolve(declared, ["_TEMPLATES", "product"], ["_templates", "Product", "meetings"], _ => true);

        Assert.Equal([new BrainArea("Inbox", "_inbox", 1), new BrainArea("Meetings", "meetings", 2)], areas);
    }

    [Fact]
    public void Ignoring_every_declared_area_does_not_bring_para_back()
    {
        var declared = BrainConventions.Declared("## Areas\n\n- `work`\n");

        Assert.Empty(BrainConventions.Resolve(declared, ["work"], ["work"], _ => true));
    }

    [Fact]
    public void Only_a_plain_undeclared_unignored_folder_is_probed()
    {
        var declared = BrainConventions.Declared("## Areas\n\n- `work`\n");
        var probed = new List<string>();

        BrainConventions.Resolve(declared, ["_templates"], ["work", "_templates", ".obsidian", "meetings"], folder =>
        {
            probed.Add(folder);
            return true;
        });

        Assert.Equal(["meetings"], probed);
    }

    [Fact]
    public void A_top_folder_is_an_area_once_a_note_sits_anywhere_below_it()
    {
        File.WriteAllText(Write(BrainConventions.FileName), "## Areas\n\n- `_inbox`\n\n## Ignore\n\n- `_templates`\n");
        File.WriteAllText(Write("Meetings/2026/10/standup.md"), "# Standup\n");
        File.WriteAllText(Write("Demo/readme.txt"), "not a note");
        File.WriteAllText(Write("trash-only/.trash/old.md"), "# Old\n");
        File.WriteAllText(Write("upper/NOTE.MD"), "# Upper\n");
        File.WriteAllText(Write("_templates/meeting.md"), "# Meeting\n");
        File.WriteAllText(Write(".obsidian/workspace.md"), "# Workspace\n");
        Directory.CreateDirectory(_temp.Combine("empty"));
        File.WriteAllText(Write("README.md"), "# Brain\n");

        Assert.Equal(
            [new BrainArea("Inbox", "_inbox", 1), new BrainArea("Meetings", "Meetings", 2)],
            BrainConventions.Read(_temp.Path));
    }

    /// <summary>The probe asks the folder's listing, never a note: a note nobody
    /// can open — a cloud placeholder would be downloaded by opening it — still
    /// counts.</summary>
    [Fact]
    public void A_note_counts_by_its_name_without_being_opened()
    {
        var note = Write("locked/note.md");
        File.WriteAllText(note, "# Locked\n");

        using (new FileStream(note, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(["locked"], BrainConventions.Read(_temp.Path).Select(area => area.Folder).Except(BrainConventions.Para.Select(area => area.Folder)));
        }
    }

    [Fact]
    public void The_hidden_folders_are_the_ignored_and_the_dot_folders_by_name()
    {
        var hidden = BrainConventions.Hidden(["_templates", "missing"], ["work", ".trash", "_Templates", ".obsidian", "meetings"]);

        Assert.Equal(
            [new BrainArea("Obsidian", ".obsidian", 1), new BrainArea("Trash", ".trash", 2), new BrainArea("Templates", "_Templates", 3)],
            hidden);
    }

    [Fact]
    public void A_brain_s_hidden_folders_are_read_from_disk()
    {
        File.WriteAllText(Write(BrainConventions.FileName), "## Areas\n\n- `_inbox`\n\n## Ignore\n\n- `_templates`\n- `gone`\n");
        File.WriteAllText(Write("_templates/meeting.md"), "# Meeting\n");
        Directory.CreateDirectory(_temp.Combine(".obsidian"));
        Directory.CreateDirectory(_temp.Combine("work"));

        Assert.Equal([".obsidian", "_templates"], BrainConventions.Hidden(_temp.Path).Select(area => area.Folder));
        Assert.Empty(BrainConventions.Hidden(null));
        Assert.Empty(BrainConventions.Hidden(_temp.Combine("absent")));
    }

    /// <summary>The person's Brain again: no <c>CONVENTIONS.md</c>, and its note
    /// templates in <c>_templates</c>. Templates are the Brain's setup, so they
    /// are no tab but a hidden folder, as the shipped convention's Ignore makes
    /// them.</summary>
    [Fact]
    public void Without_an_ignore_section_the_templates_folder_is_hidden_not_an_area()
    {
        File.WriteAllText(Write("_templates/meeting-note.md"), "# Meeting\n");
        File.WriteAllText(Write("people/sanne.md"), "# Sanne\n");

        Assert.DoesNotContain("_templates", BrainConventions.Read(_temp.Path).Select(area => area.Folder));
        Assert.Contains("people", BrainConventions.Read(_temp.Path).Select(area => area.Folder));
        Assert.Equal(["_templates"], BrainConventions.Hidden(_temp.Path).Select(area => area.Folder));
        Assert.Equal(["_templates", "archive/processed"], BrainConventions.ReadIgnored(_temp.Path));
        Assert.DoesNotContain("_templates", BrainConventions.ReadLayout(_temp.Path).Areas.Select(tab => tab.Area.Folder));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("## Areas\n\n- `work`\n")]
    public void No_ignore_section_ignores_the_templates_folder(string? markdown)
    {
        Assert.Equal(["_templates", "archive/processed"], BrainConventions.IgnoredOrDefault(markdown));
    }

    /// <summary>An Ignore section the person wrote is theirs, even an empty one:
    /// it says nothing is ignored, so the templates folder is an area again.</summary>
    [Fact]
    public void A_written_ignore_section_replaces_the_default()
    {
        Assert.Empty(BrainConventions.IgnoredOrDefault("## Ignore\n"));
        Assert.Equal(["scratch"], BrainConventions.IgnoredOrDefault("## Ignore\n\n- `scratch`\n"));

        File.WriteAllText(Write(BrainConventions.FileName), "## Areas\n\n- `_inbox`\n\n## Ignore\n");
        File.WriteAllText(Write("_templates/meeting-note.md"), "# Meeting\n");

        Assert.Equal(["_inbox", "_templates"], BrainConventions.Read(_temp.Path).Select(area => area.Folder));
    }

    private string Write(string relativePath)
    {
        var path = _temp.Combine(relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    /// <summary>The person's Brain: no <c>CONVENTIONS.md</c>, so the PARA set
    /// declares <c>archive</c>, and an <c>_archive</c> folder on disk. It used to
    /// be a second tab reading Archive; one area is one tab.</summary>
    [Fact]
    public void An_underscored_folder_is_the_declared_area_it_reads_as()
    {
        var areas = BrainConventions.Resolve([], [], ["_archive", "_inbox", "people", "resources"], _ => true);

        Assert.Single(areas, area => area.Name == "Archive");
        Assert.Equal("_archive", areas.Single(area => area.Name == "Archive").Folder);
        Assert.Equal(["Inbox", "Projects", "Areas", "Resources", "Someday", "Archive", "People"], areas.Select(area => area.Name));
    }

    [Fact]
    public void A_folder_on_disk_in_another_case_is_one_tab()
    {
        var areas = BrainConventions.Resolve([], [], ["Archive", "ARCHIVE"], _ => true);

        Assert.Single(areas, area => BrainConventions.SameArea(area.Folder, "archive"));
    }

    [Fact]
    public void Two_folders_that_read_the_same_keep_distinct_tab_names()
    {
        var areas = BrainConventions.Resolve([], [], ["archive", "_archive"], _ => true);

        Assert.Equal(["Archive", "_archive"], areas.Where(area => BrainConventions.SameArea(area.Folder, "archive")).Select(area => area.Name));
    }

    [Fact]
    public void A_lens_table_reads_each_folder_and_its_life()
    {
        var lens = BrainConventions.Lens("""
            ## Lens

            | Folder | Life |
            |---|---|
            | `Work` | work |
            | Personal | Personal |
            | Hobby | leisure |
            | `a/b` | work |
            """);

        Assert.Equal([new BrainLensFolder("Work", "work"), new BrainLensFolder("Personal", "personal")], lens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("## Lens\n\n| Folder | Life |\n|---|---|\n\n<!-- e.g. the row `| Work | work |` -->\n")]
    public void No_lens_rows_is_no_lens_folder(string? markdown) => Assert.Empty(BrainConventions.Lens(markdown));

    [Fact]
    public void A_collections_table_reads_name_type_and_dated()
    {
        var collections = BrainConventions.Collections("""
            ## Collections

            | Collection | Type | Dated |
            |---|---|---|
            | Meetings | `meeting-note` | yes |
            | Books | book | no |
            | | recipe | |
            | Again | book | |
            """);

        Assert.Equal(
            [new BrainCollection("Meetings", "meeting-note", true), new BrainCollection("Books", "book", false), new BrainCollection("Recipe", "recipe", false)],
            collections);
    }

    [Fact]
    public void No_collections_declared_is_the_default_five()
    {
        Assert.Same(BrainConventions.DefaultCollections, BrainConventions.Collections("## Areas\n\n- `work`\n"));
        Assert.Equal(["Journal", "People", "Meetings", "Books", "Events"], BrainConventions.DefaultCollections.Select(collection => collection.Name));
        Assert.Equal(["journal", "person", "meeting-note", "book", "conference-session"], BrainConventions.DefaultCollections.Select(collection => collection.Type));
    }

    [Theory]
    [InlineData("## Collections\n")]
    [InlineData("## Collections\n\n| Collection | Type | Dated |\n|---|---|---|\n")]
    public void An_empty_collections_section_turns_the_defaults_off(string markdown) =>
        Assert.Empty(BrainConventions.Collections(markdown));

    [Fact]
    public void An_empty_collections_table_leaves_the_para_brain_no_collection_tab()
    {
        File.WriteAllText(Path.Combine(_temp.Path, BrainConventions.FileName), "## Collections\n\n| Collection | Type | Dated |\n|---|---|---|\n");

        Assert.Empty(BrainConventions.ReadLayout(_temp.Path).Collections);
    }

    [Theory]
    [InlineData("book", new[] { "book" })]
    [InlineData("book,x", new[] { "book", "x" })]
    [InlineData("[book, x]", new[] { "book", "x" })]
    [InlineData(" 'book' , \"x\" ", new[] { "book", "x" })]
    [InlineData("", new string[0])]
    [InlineData(null, new string[0])]
    public void A_type_reads_one_value_or_a_list(string? kind, string[] expected) =>
        Assert.Equal(expected, BrainConventions.TypesOf(kind));

    [Fact]
    public void A_list_valued_type_matches_each_collection_it_names()
    {
        Assert.True(BrainConventions.HasType("book,x", "book"));
        Assert.True(BrainConventions.HasType("book,X", "x"));
        Assert.False(BrainConventions.HasType("bookshelf", "book"));
    }

    [Fact]
    public void A_deeper_ignored_folder_is_a_path_not_an_area_folder()
    {
        const string markdown = "## Ignore\n\n- `_templates`\n- `archive/processed`\n- `../x/y`\n";

        Assert.Equal(["_templates"], BrainConventions.Ignored(markdown));
        Assert.Equal(["archive/processed"], BrainConventions.IgnoredPaths(markdown));
    }

    /// <summary>ADR 0076 Verification 3: a lens folder is no tab, and its
    /// sub-folder named like an area merges into that area's tab.</summary>
    [Fact]
    public void A_lens_folder_is_no_tab_and_merges_into_the_areas_it_names()
    {
        var areas = BrainConventions.Resolve([], [], ["Work", "projects"], _ => true);
        var layout = BrainConventions.Arrange(
            areas,
            [new BrainLensFolder("Work", "work")],
            [],
            folder => folder == "Work" ? ["projects", "customers"] : []);

        Assert.Equal(["Inbox", "Projects", "Areas", "Resources", "Someday", "Archive"], layout.Areas.Select(tab => tab.Area.Name));
        Assert.Equal(["Work/projects"], layout.Areas.Single(tab => tab.Area.Folder == "projects").MergedFolders);

        var group = Assert.Single(layout.Areas.Single(tab => tab.Area.Folder == "areas").LensGroups);
        Assert.Equal(("Work", "Work"), (group.Name, group.Folder));
        Assert.Equal(["Work/projects"], group.Excluded);
    }

    [Fact]
    public void Without_an_areas_tab_a_lens_folder_keeps_a_tab_of_its_own()
    {
        var areas = BrainConventions.Resolve([new BrainArea("Notes", "notes", 1)], [], ["Work"], _ => true);
        var layout = BrainConventions.Arrange(areas, [new BrainLensFolder("Work", "work")], [], _ => ["notes"]);

        Assert.Equal(["notes", "Work"], layout.Areas.Select(tab => tab.Area.Folder));
        Assert.All(layout.Areas, tab => Assert.Empty(tab.MergedFolders));
    }

    /// <summary>A top folder named after a collection is that collection's, so
    /// People is one tab, not an area and a collection.</summary>
    [Fact]
    public void A_folder_named_after_a_collection_is_the_collection_s_not_an_area()
    {
        var areas = BrainConventions.Resolve([], [], ["people", "journal", "recipes"], _ => true);
        var layout = BrainConventions.Arrange(areas, [], BrainConventions.DefaultCollections, _ => []);

        Assert.Equal(["Inbox", "Projects", "Areas", "Resources", "Someday", "Archive", "Recipes"], layout.Areas.Select(tab => tab.Area.Name));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], layout.Areas.Select(tab => tab.Area.Order));
        Assert.Equal(["Journal", "People", "Meetings", "Books", "Events"], layout.Collections.Select(tab => tab.Collection.Name));
        Assert.Equal(["journal", "people", null, null, null], layout.Collections.Select(tab => tab.Folder));
    }

    [Fact]
    public void A_brain_s_layout_is_read_from_its_conventions_and_lens_folders()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "Work", "projects"));
        File.WriteAllText(Path.Combine(_temp.Path, "Work", "projects", "plan.md"), "# Plan\n");
        File.WriteAllText(Path.Combine(_temp.Path, BrainConventions.FileName), """
            ## Lens

            | Folder | Life |
            |---|---|
            | Work | work |

            ## Ignore

            - `archive/processed`
            """);

        var layout = BrainConventions.ReadLayout(_temp.Path);

        Assert.DoesNotContain(layout.Areas, tab => tab.Area.Folder == "Work");
        Assert.Equal(["Work/projects"], layout.Areas.Single(tab => tab.Area.Folder == "projects").MergedFolders);
        Assert.Equal(["archive/processed"], layout.IgnoredPaths);
        Assert.Equal(5, layout.Collections.Count);
    }

    /// <summary>A collection named in two words takes the folder its name reads
    /// as with a hyphen, so the folder is never a second tab under its key.</summary>
    [Fact]
    public void A_two_word_collection_takes_its_hyphenated_folder()
    {
        var areas = BrainConventions.Resolve([new BrainArea("Notes", "notes", 1)], [], ["meeting-notes"], _ => true);
        var layout = BrainConventions.Arrange(areas, [], [new BrainCollection("Meeting notes", "meeting-note", true)], _ => []);

        Assert.Equal(["notes"], layout.Areas.Select(tab => tab.Area.Folder));
        Assert.Equal("meeting-notes", Assert.Single(layout.Collections).Folder);
    }

    /// <summary>The shipped <c>archive/processed</c> follows Archive onto an
    /// <c>_archive</c> folder.</summary>
    [Fact]
    public void A_deeper_ignored_path_follows_its_area_onto_the_folder_on_disk()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "_archive", "processed"));
        File.WriteAllText(Path.Combine(_temp.Path, "_archive", "old.md"), "# Old\n");
        File.WriteAllText(Path.Combine(_temp.Path, BrainConventions.FileName), "## Ignore\n\n- `archive/processed`\n");

        Assert.Equal(["_archive/processed"], BrainConventions.ReadLayout(_temp.Path).IgnoredPaths);
    }

    public void Dispose() => _temp.Dispose();
}
