# ADR 0077: Review folders are read-only areas beside the devbook sections

```meta
date: 2026-12-07
related: [".devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md", ".devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md", ".devbook/arc42/adr/0015-devbook-database-lives-in-app-storage-and-the-app-builds-it.md", ".devbook/arc42/adr/0016-knowledge-folders-adopt-the-devbook-convention.md", ".devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md", ".devbook/arc42/adr/0029-an-archived-repository-stays-in-the-registry.md", ".devbook/arc42/adr/0040-the-brain-is-its-own-bounded-context.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md", ".devbook/arc42/adr/0074-infrastructure-is-organised-by-technology-never-by-context.md", ".devbook/arc42/08-crosscutting-concepts.md#devbook-database", ".devbook/arc42/09-architecture-decisions.md", ".devbook/domain/devbook/features.md#repository-devbook-areas", ".devbook/domain/devbook/features.md#remarks-on-a-chapter", ".devbook/domain/devbook/features.md#review-folders", ".devbook/domain/devbook/requirements.md#requirement-a-review-folder-is-a-path-inside-the-repository", ".devbook/domain/devbook/domain.md#subject-kind", ".devbook/domain/devbook/domain.md#review-folder", ".devbook/domain/devbook/requirements.md#repository-devbook-areas", ".devbook/domain/repositories/features.md#repository-devbook-folder-settings", ".devbook/domain/repositories/requirements.md#requirement-remarks-are-not-written-into-an-archived-devbook", ".devbook/domain/repositories/requirements.md#requirement-subject-state-is-not-set-on-an-archived-devbook"]
c4: [backlog.desktop.devbook]
c4-touches: [backlog.desktop.repositories, backlog.desktop.shell, backlog.desktop.mcp, backlog.desktop.sync]
```

A repository may list **review folders**: repository-relative folders outside its devbook,
such as `defaults/` in `JSdotNet/app-defaults`, that Backlog shows in the Devbook area for
reading and review. The list is a shared field on the repository's registry row. Each
folder is a read-only tab with remarks. A file directly in an `adr/` or `tdr/` folder
inside it also carries the decision or debt state ADR 0044 keeps. The devbook database
does not index review folders, and `read_knowledge_chapter` reads them.

## Status

```meta
```

Accepted, 2026-12-07, by the repository owner, once pull request #2317 built it.
Proposed 2026-12-01 by the flow-spec run `run-mx4o0pvx-stjor0`. Where the build's spec
check found it ahead of this record, the person kept the code and the record follows
it (§2 Resolve, §3 State).

A **local** decision. Every bare ADR number below means the local one. It builds on
ADRs 0008, 0011, 0015, 0021 and 0029, and amends ADR 0044 §1 (§3 below): `Classify`
recognises records inside a review folder.

## Context

```meta
```

Facts are from `main` at `b9136d697`.

**A repository's devbook is its own specification.** Some repositories also publish
Markdown for others, such as the defaults in `app-defaults`. The person wants to read and
remark on that Markdown in Backlog. Today the only way is to point a devbook section at
it, for example `.arc42` at `defaults/arc42`. That mixes how the repository is built with
what it publishes.

**The sections list cannot carry another folder.** `DevbookFolderSetting.Normalize`
rebuilds the list from `Defaults()` and drops any unknown key. The list is also
machine-local, because a section may name an absolute path (`GitHubSettings`, the
comment above `SetDevbookFolder`).

**Every reader is keyed by a section.** `DevbookFolderSource.Resolve` takes a section
key, and `DevbookMenu.LoadAsync` lists only `DevbookFolderSetting.Defaults()`. A branch
snapshot's `index.json` lists every path in the branch, so a snapshot can serve a
folder outside the devbook without a fetch change (ADR 0008).

**The Instructions area already reads repository files outside any section.** Its panel
reads `.github/` and `.agents/` files with remarks and subject state.
`DevbookChapterKey.Canonical` returns such a path unchanged.

**Review state is narrower than remarks.** `DevbookSubjects.Classify` recognises only
`.arc42/adr/*.md` and `.arc42/tdr/*.md`. A file under `defaults/arc42/adr/` has no
subject kind, so no state can be set on it.

**The MCP read refuses the path.** `read_knowledge_chapter` hands a path no section
claims to the Instructions check, which refuses `defaults/x.md`. The note tools and
`list_annotations` already accept any repository path.

## Decision

```meta
```

### 1. The list is a shared field on the repository

```meta
```

`ReviewFolders` is a list of repository-relative paths on the repository, beside
`DevbookFolders` and outside it. It belongs to the Repositories context (ADR 0073), not to
`DevbookFolderSetting`, so `Normalize` is unchanged.

- **Storage.** It rides the shared registry row (ADR 0021 §1) as the optional JSON key
  `reviewFolders`, written only when the list has an entry. An older build drops the
  key on its next write, the narrowing ADR 0029 §6 already accepts for `archived`.
- **Why shared.** A repository-relative path means the same on every device, and a
  device without a clone needs the list too. The sections list stays machine-local
  because it may hold absolute paths.
A path is saved only inside the repository and outside its devbook and backlog
folder; the checks are
[a requirement](../../domain/devbook/requirements.md#requirement-a-review-folder-is-a-path-inside-the-repository),
and where the list is edited is
[the settings feature's](../../domain/repositories/features.md#repository-devbook-folder-settings).

A review folder may equal or contain a section's configured folder. §3 says which key
such a file gets.

### 2. Each review folder is a plain, read-only tab

```meta
```

`DevbookMenu` adds one tab per review folder after the section tabs. Its tab key is
`review/<path>`, a prefix of its own in `DevbookTabKeys` beside `brain/`. The menu lists
the folder with no conventions: no outline, and no arc42, domain unit or instructions
special case.

- **Resolve.** A review folder resolves through the existing `Resolve`, keyed by its
  tab key `review/<path>`, as a section resolves by its own key. `IDevbookFolderSource`
  gains one default member, `ReviewFolders(alias)`, which lists the repository's review
  folders and answers none for a source that predates them. `Resolve` makes the
  clone-or-snapshot choice a section makes (ADR 0008), on the repository's devbook
  branch, reads the archived flag (ADR 0029 §4), and marks the location read-only.
- **Panel.** A thin `ReviewFolderDevbookPanel` in `Backlog.Modules.Devbook.UI` draws a
  file through the shared file view, `DevbookMarkdownView` and the remark gutter: the
  shape `InstructionsDevbookPanel` uses, without its Loading and Proposals tabs.
- **Read-only.** No file in a review folder is editable, in a clone or on a snapshot.
  Remarks and the state of §3 are Backlog's own data and change no file.
- **Untouched.** `Arc42DevbookPanel`, `DocumentDevbookView` and `BrainDevbookPanel` do
  not change.

### 3. One key per file, and state only for records

```meta
```

```mermaid
flowchart TD
    P[Repository-relative path] --> C["DevbookChapterKey.Canonical(path, sections, reviewFolders)"]
    C -->|a section claims it| S[Key under the section's conventional prefix]
    C -->|a review folder holds it| R[Key is the path as spelled]
    S --> M[Remarks under the key]
    R --> M
    S --> K{"DevbookSubjects.Classify(key, reviewFolders)"}
    R --> K
    K -->|directly in adr/ or tdr/| D["State keyed by the repository path (ADR 0044 §1)"]
    K -->|any other file| N[No state]
```

**The key.** A review-folder file is keyed by
`DevbookChapterKey.Canonical(path, sections, reviewFolders)`, an overload that takes the
review folders beside the section folders. A file a section's configured folder also
holds keys under that section's prefix, so `defaults/arc42/adr/0001.md` with `.arc42`
overridden to `defaults/arc42` keys as `.arc42/adr/0001.md` from either tab. A file only
a review folder holds keys as its repository-relative path, even when the folder's name
is also a section's undotted alias. There is no new key form and no migration.

**Remarks** follow ADR 0011 unchanged: alias, key and the branch `RemarkBranchOf`
gives. An archived repository's remarks are read-only (ADR 0029 §4).

**State.** This amends ADR 0044 §1. `DevbookSubjects.Classify` takes the repository's
review folders. A Markdown file directly in a folder named `adr` inside a review folder
is a decision record, and one directly in `tdr` is a debt record. The index files are
excluded and `adr/guidelines/` is not a record, as they are today. The subject's key is
its repository path, the key ADR 0044 §1 gives every record and the one the
Architecture panel keys a section's record by, so the state is the same from either
tab. `Classify` reads the file's key from above, so a file a section also holds
classifies as that section's record. The panel shows the state and offers a pick by
ADR 0044 §5: a debt record's state is picked in the panel, and a decision record's is
read-only there. ADR 0029 §4 refuses both on an archived repository. Every other file gets
remarks only, and no new subject kind is added.

### 4. The database skips review folders, and MCP reads them

```meta
```

**The devbook database does not index a review folder.** `DevbookBuildLayout.Discover`
keeps the devbook layout, and the C# builder stays level with `build-database.mjs` under
`DevbookBuilderParityTests` (ADR 0015).

The MCP tools change in three places:

- **`read_knowledge_chapter`** admits a `.md` path under a configured review folder.
  `ChapterPaths.Split` and `IsReadableChapter` take the review folders, with the same
  segment checks.
- **`list_knowledge_contexts`** lists each review folder, marked as one.
- **The state tools** (`devbook_get_state`, `devbook_set_state`) validate a record path
  through the widened `Classify`, so they reach a review folder's records within ADR
  0044 §6 and ADR 0058's limits.

`list_annotations`, `resolve_annotation` and the three note tools already accept a
review-folder path and canonicalise with the folders, so they do not change. With this,
`handle-remarks` answers a remark on a review-folder file.

## Consequences

```meta
```

- **A repository's published Markdown is reviewed without becoming its devbook.**
  Sections keep their conventions, and review folders carry none.
- **One file has one key.** A folder both a section and a review folder show collects
  its remarks under one key and its state under one repository path, from either tab.
- **Search, the Domain view and the C4 view do not reach review folders.** They read
  the database, and §4 leaves review folders out of it.
- **A new stored value.** `reviewFolders` on the registry row and the `review/` tab key
  prefix are literal strings, and a later rename has to migrate them.
- **An older build narrows the list.** Its next registry write drops `reviewFolders`,
  as ADR 0029 §6 accepts for `archived`.
- **ADR 0044 carries a dated note on §1**, added when this record was accepted.
- **Edit-in-clone is a later decision.** Making a review folder editable in a clone
  would amend §2 and ADR 0008, and needs its own record.

## Rejected

```meta
```

- **A new key in the sections list.** `Normalize` drops unknown keys, a section carries
  area conventions, and the list is machine-local.
- **A key in the repository's own `.devbook/config.json`.** That file is the
  repository's. Which folders a person reviews is the person's setting, not the
  repository's.
- **A machine-local list.** It would be entered again on every device and be missing on
  a device without a clone.
- **Reuse `BrainDevbookPanel`.** Devbook.UI would reach into Brain.UI, reversing ADR
  0040 §2. The panel keys remarks under the Brain's alias, never by branch, and is
  always editable.
- **Widen `DocumentDevbookView`.** It is built around a section's status vocabulary,
  status writes and sync-direction addresses. A review folder has none, so it would
  become the special view the person did not want.
- **Fold review folders into the Instructions area.** That area filters by
  `IsInstructionSource`, and two kinds of file would mix.
- **A separate key namespace such as `review:<path>`.** It would give a file two keys
  where a section overlaps, splitting its remarks.
- **A new per-file subject kind**, such as *to review* and *reviewed*. It would amend
  ADR 0044's kinds, wire names and replication. The person chose remarks for every file
  and record state for records only.
- **Index review folders through a `DevbookCorpusProfile`.** It breaks parity with
  `build-database.mjs` and reads a plain folder by a convention it does not have.
- **Leave `read_knowledge_chapter` refusing.** `handle-remarks` could then not read the
  file it answers on in a session without a clone.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-07 | Accepted. §2: a review folder resolves through `Resolve` keyed `review/<path>`, and `IDevbookFolderSource` gains the default member `ReviewFolders(alias)` rather than a resolve by path. §3: remarks key by `Canonical(path, sections, reviewFolders)`, and a record's state keys by its repository path per ADR 0044 §1. ADR 0044 §1 gained its dated note. | Pull request #2317 built it; its spec check found the build ahead of this record, and on 2026-12-06 the person kept the code and had the record corrected. |
| 2026-12-03 | §1: the path checks and where the list is edited moved to the devbook requirements and the repositories feature, which already stated them. | A record keeps the architecture only; the rules are the domain's. |
| 2026-12-01 | Proposed: review folders as a shared registry field, read-only tabs with remarks, decision and debt state for records inside them, keys through `Canonical` with the section winning, not indexed, read over MCP. | The person keeps a repository's devbook its own and needs to review the Markdown it publishes for others. |
