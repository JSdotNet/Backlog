# Invariants

```meta
type: invariants
```

What each aggregate and domain service on [`domain.md`](domain.md) enforces, one chapter each: each rule, where it is enforced, and the unit test that proves it.

## Knowledge Note

```meta
type: invariants
related: [.devbook/domain/brain/domain.md#knowledge-note]
```

> The rules a Knowledge Note holds its area and its links to, and the areas its
> Brain declares. The planning fields it carries as any devbook chapter are
> [Devbook's](../devbook/domain.invariants.md#shared-value-objects).

Not yet built, so not an invariant: a note's `updated_at` moving forward on every change. No code keeps the time, and the note's file carries none.

### Invariant: A note sits in one area

```meta
type: invariant
rule: brain.knowledge-note.note-sits-in-one-area
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.A_note_sits_in_the_area_its_block_names_instead_of_its_folder, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.A_note_s_folder_is_its_area_and_no_devbook_convention_applies, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.Para_repos_and_tasks_are_node_attributes]
```

A note sits in exactly one area, its [PARA Category](domain.md#para-category): the top folder it sits in, or the area its `para` field names instead.
A chapter inside a note is a node of its own, and may name an area of its own.

Enforced at: `BrainCorpusProfile.NoteSitsInOneArea` (`brain.knowledge-note.note-sits-in-one-area`), in `BrainCorpusProfile.ApplyNodeFields()`, which stores one `para` per node

### Invariant: Links change through the note

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.CrossLinkingTests.A_link_is_written_into_the_note_and_kept_nowhere_else
```

A note's links to tasks and to other notes change only through the note.
Even [Cross-Linking](#cross-linking) changes them by writing into the note, never by keeping a link anywhere else.

Enforced at: structure — `BrainNoteLinks.Append()`, the app's one link write, which takes the note's text, answers its next text and keeps nothing of its own

### Invariant: An area is one plain folder, declared once

```meta
type: invariant
rule: brain.knowledge-note.area-is-one-plain-folder-declared-once
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.A_path_a_dot_folder_and_a_second_spelling_are_skipped, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_folder_that_is_not_one_plain_segment_is_skipped, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_folder_declared_twice_counts_once]
```

Every area `CONVENTIONS.md` declares is a distinct folder of one plain segment: a path, `..`, a dot-folder, or a second spelling of a folder already declared is skipped.
An area is one top folder of the Brain, so a declaration that leaves the Brain or names a folder twice cannot be one.

Enforced at: `BrainConventions.AreaIsOnePlainFolderDeclaredOnce` (`brain.knowledge-note.area-is-one-plain-folder-declared-once`), in `BrainConventions.Declared()`, through `IsAreaFolder()` and a case-insensitive set of the folders already kept

### Invariant: Declared areas keep the order written

```meta
type: invariant
rule: brain.knowledge-note.declared-areas-keep-their-order
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.A_tables_order_column_puts_the_numbered_rows_first_by_number, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_table_declares_the_areas_in_its_order, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_table_s_order_column_wins_over_the_row_order]
```

The declared areas keep the order `CONVENTIONS.md` writes them in, unless a table's `Order` column numbers them, in which case the numbered rows come first by number and the rest follow in the order written.

Enforced at: `BrainConventions.DeclaredAreasKeepTheirOrder` (`brain.knowledge-note.declared-areas-keep-their-order`), in `BrainConventions.Declared()`

### Invariant: Discovered areas follow the declared ones

```meta
type: invariant
rule: brain.knowledge-note.discovered-areas-follow-the-declared-ones
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.An_undeclared_folder_holding_a_note_is_an_area_after_the_declared_ones, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Discovered_areas_follow_the_declared_ones_by_folder_name, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_top_folder_is_an_area_once_a_note_sits_anywhere_below_it, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Only_a_plain_undeclared_unignored_folder_is_probed, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.With_nothing_declared_the_para_set_leads_the_discovered_areas, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_declared_area_matches_its_folder_whatever_the_case]
```

Every undeclared, unignored top folder of one plain segment with a `.md` note below it outside a dot-folder is an area, listed after the declared areas by folder name, ordinal and case-insensitive.
A note filed into a new top folder is never hidden for want of a line in `CONVENTIONS.md` (local ADR 0026).

Enforced at: `BrainConventions.DiscoveredAreasFollowTheDeclaredOnes` (`brain.knowledge-note.discovered-areas-follow-the-declared-ones`), in `BrainConventions.Resolve()`, in `Backlog.Modules.Brain.Abstractions`

### Invariant: An ignored folder is never an area

```meta
type: invariant
rule: brain.knowledge-note.ignored-folder-is-never-an-area
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.An_ignored_folder_is_no_area_even_when_declared, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_ignored_folder_is_never_an_area_even_when_declared, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Ignoring_every_declared_area_does_not_bring_para_back, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_ignore_list_names_its_folders_in_backticks_or_bare, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_ignore_table_reads_its_folder_column]
```

A folder `CONVENTIONS.md` lists under `## Ignore`, matched case-insensitively, is never an area, even when `## Areas` declares it.
Ignore wins over a declaration, so one line keeps a folder of templates or attachments off the tabs.

Enforced at: `BrainConventions.IgnoredFolderIsNeverAnArea` (`brain.knowledge-note.ignored-folder-is-never-an-area`), in `BrainConventions.Resolve()`, of every declared area and every top folder, in `Backlog.Modules.Brain.Abstractions`

### Invariant: A note's life is its field, else its folder

```meta
type: invariant
related: [.devbook/domain/brain/domain.md#life, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
rule: brain.knowledge-note.life-is-its-field-else-its-folder
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.The_life_field_wins_over_the_folder, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.The_field_wins_else_the_first_life_folder_decides, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCorpusProfileTests.A_files_life_is_its_field_else_its_folder_and_comes_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.The_database_carries_each_notes_life_and_the_reader_answers_it_by_path, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookBuilderParityTests.The_app_matches_the_node_writer_on_a_brain]
```

A note's [life](domain.md#life) is its top block's `life` field when that reads `work` or `personal` in any case, else the first folder in its path named `work` or `personal` in any case, else none.
The file's own name is no folder, and a heading's block names no life of its own.

Enforced at: `BrainLife.LifeIsItsFieldElseItsFolder` (`brain.knowledge-note.life-is-its-field-else-its-folder`), in `BrainLife.Of()`, stored on the file's node by `BrainCorpusProfile.ApplyNodeFields()` and by `noteLife` in `tools/devbook/brain.mjs`

### Invariant: A lens folder gives its notes its life

```meta
type: invariant
rule: brain.knowledge-note.lens-folder-gives-its-notes-its-life
related: [.devbook/domain/brain/domain.md#lens-folder]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainLensRuleProofs.A_lens_folder_by_any_name_gives_its_notes_its_life, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.A_lens_folder_gives_its_notes_its_life_whatever_its_name, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.A_lens_folder_by_another_name_is_built_and_read_back_with_its_life, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookBuilderParityTests.The_app_matches_the_node_writer_on_a_brain]
```

A note under a folder `CONVENTIONS.md` lists under `## Lens` has that folder's life, whatever the folder is called and in any case, unless its own `life` field names one.
A folder named `Werk` is as much a work folder as one named `work`.

Enforced at: `BrainLife.LensFolderGivesItsNotesItsLife` (`brain.knowledge-note.lens-folder-gives-its-notes-its-life`), in `BrainLife.Of(field, notePath, lens)`, through `FromPath(notePath, lens)`, stored on the file's node by `BrainCorpusProfile.ApplyNodeFields()` and by `tools/devbook/brain.mjs`

### Invariant: A lens folder's note keeps its folder as its para

```meta
type: invariant
related: [.devbook/domain/brain/domain.md#para-category]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCorpusProfileTests.A_lens_folders_merged_note_keeps_its_top_folder_as_its_para]
```

A note under a lens folder has that lens folder as its `para`, even where the pane merges it into an area's tab, unless its own `para` field names another area.

Enforced at: structure — `BrainCorpusProfile.ApplyNodeFields()` stores the top folder the builder hands it, and the pane's merge into an area's tab (`BrainConventions.Arrange()`) never reaches the stored `para`; a block's own `para` is `brain.knowledge-note.note-sits-in-one-area`'s; its ordinary test is `BrainCorpusProfileTests.A_lens_folders_merged_note_keeps_its_top_folder_as_its_para`

### Invariant: One area folder is one tab

```meta
type: invariant
rule: brain.knowledge-note.one-area-folder-is-one-tab
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainLensRuleProofs.A_declared_area_takes_its_underscored_folder_rather_than_becoming_a_second_tab, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_underscored_folder_is_the_declared_area_it_reads_as, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_folder_on_disk_in_another_case_is_one_tab, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Two_folders_that_read_the_same_keep_distinct_tab_names]
```

A declared area whose folder is on disk in another case, or with a `_` or `-` at either end, takes that folder, so it is one area and not two.

Enforced at: `BrainConventions.OneAreaFolderIsOneTab` (`brain.knowledge-note.one-area-folder-is-one-tab`), in `BrainConventions.Resolve()`, through `SameArea()`, which matches a declared area to the present folder that reads the same

## Cross-Linking

```meta
type: invariants
related: [.devbook/domain/brain/domain.md#cross-linking, .devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md]
```

> The rules [Cross-Linking](domain.md#cross-linking) keeps when it writes a link
> into an existing note. They narrow [Links change through the note](#invariant-links-change-through-the-note):
> the link still changes through the note, and only by an append.

### Invariant: Only the tasks list changes

```meta
type: invariant
rule: brain.cross-linking.only-the-tasks-list-changes
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.An_append_keeps_every_other_line_ending_as_it_was, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_task_id_appended_to_a_flow_list_changes_only_that_line, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_block_list_stays_a_block_list_with_its_own_indentation, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_missing_field_lands_as_the_last_line_of_the_top_block, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.Every_byte_outside_the_list_is_kept, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_block_list_append_keeps_every_other_byte_and_the_byte_order_mark, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_bare_field_with_no_items_becomes_a_flow_list, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_trailing_comma_in_a_flow_list_gets_no_second_comma, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_field_only_a_lower_block_carries_is_added_to_the_top_block, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_file_with_mixed_line_endings_keeps_each_one, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.Links_written_at_once_into_one_note_all_land, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteLinksParityTests.An_appended_task_id_is_in_the_file_s_block_as_the_parse_reads_it]
```

A link write changes only the `tasks` list in the note's top `meta` block, and leaves every other byte of the file as it was.
The body, the other fields, their key order, comments, blank lines and the list's flow or block style are the person's.

Enforced at: `BrainNoteLinks.OnlyTheTasksListChanges` (`brain.cross-linking.only-the-tasks-list-changes`), in `BrainNoteLinks.Append()`, which changes only the list's line or adds one line, and `BrainNoteLinkWriter`, which writes the edit back byte for byte as strict UTF-8 with its byte order mark kept, one write at a time

### Invariant: A present value is not added again

```meta
type: invariant
rule: brain.cross-linking.present-value-is-not-added-again
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.A_present_value_leaves_the_text_unchanged, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_present_task_id_leaves_the_file_unchanged, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_repeated_link_writes_once]
```

A task id the list already holds is not appended again, so a repeated link leaves the file unchanged.

Enforced at: `BrainNoteLinks.PresentValueIsNotAddedAgain` (`brain.cross-linking.present-value-is-not-added-again`), in `BrainNoteLinks.Append()`, which answers `AlreadyPresent` for a value the list holds, and `BrainNoteLinkWriter`, which then writes nothing

### Invariant: A written link is read back in either list style

```meta
type: invariant
rule: brain.cross-linking.link-is-read-back-in-either-list-style
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainLinkReadBackRuleProofs.A_block_list_names_its_tasks_in_the_database_as_a_flow_list_does, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBlockListLinkTests, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookBuilderParityTests.The_app_matches_the_node_writer_on_a_brain]
```

A `tasks`, `roadmap` or `repos` list the Brain's database indexes holds the same values whether the note writes it as a flow list (`[a, b]`) or as a block list (`- a` lines under the field). So a link the app appends in the note's own style is a link the app reads.

Enforced at: `BrainCorpusProfile.LinkIsReadBackInEitherListStyle` (`brain.cross-linking.link-is-read-back-in-either-list-style`), in `BrainCorpusProfile.BlockListFields`, which `DevbookGraphBuilder` hands `DevbookMarkdown.Parse()` to read block items for, and `readBlockLists` in `tools/devbook/brain.mjs`, the reference `DevbookBuilderParityTests` holds the builder to

### Invariant: An unparsable block is not written

```meta
type: invariant
rule: brain.cross-linking.unparsable-block-is-not-written
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Rules.BrainRuleProofs.A_block_with_a_line_it_cannot_read_is_refused_with_the_reason, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_missing_or_unparsable_top_block_is_refused_with_its_reason, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_file_that_is_not_utf8_is_refused]
```

A note whose top `meta` block is missing or does not parse is not written.

Enforced at: `BrainNoteLinks.UnparsableBlockIsNotWritten` (`brain.cross-linking.unparsable-block-is-not-written`), in `BrainNoteLinks.Append()`, which refuses with the reason, and `BrainNoteLinkWriter`, which writes nothing on a refusal

