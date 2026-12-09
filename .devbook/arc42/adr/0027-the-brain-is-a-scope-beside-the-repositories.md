# ADR 0027: The Brain is a scope beside the repositories, the scope of everything filed against no repository

```meta
date: 2026-10-13
related: [".devbook/domain/brain/features.md#brain-scope", ".devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane", ".devbook/domain/brain/requirements.md#brain-scope", ".devbook/arc42/adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md", ".devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md", ".devbook/design/interaction-guidelines.md#shell-header", ".devbook/design/interaction-guidelines.md#focus-and-selection", ".devbook/design/color-scheme.md#band-identity-tokens", ".devbook/domain/work/features.task.md#search-filter-and-organize", ".devbook/domain/work/features.task.md#board-view", ".devbook/domain/devbook/features.md#area-selection-and-scope", ".devbook/domain/brain/features.md#bi-directional-linking", ".devbook/arc42/12-glossary.md#terms"]
c4: [backlog.desktop.shell]
c4-touches: [backlog.desktop.brain, backlog.desktop.devbook, backlog.desktop.work]
```

The header's repository scope gains a **Brain** chip. It comes first, it cannot
be removed, and it needs no repository. Brain is the scope of everything filed
against no repository. It replaces the Tasks filter bar's "No repo" chip and the
Board's "No repository" column. The Devbook pane shows the Brain when the
scope's anchor is Brain, and when nothing is pressed.

## Status

```meta
```

Accepted, 2026-10-14. Built by the plan `+brain` (pull requests #1168 and #1197
into `plan/brain`). Acceptance settled the two questions the proposal left open:
Pull requests and the Roadmap read Brain alone as nothing pressed, now in
[Brain scope](../../domain/brain/features.md#brain-scope).

> **Amended 2026-11-11 by
> [ADR 0053](0053-a-plan-or-a-task-may-reference-a-brain-note.md)
> (proposed).** [§6](#6-links-run-from-the-brain-into-a-repository-never-back):
> the owner's own plans and tasks may reference a Brain note as
> `#brain:<path>`. A repository devbook still never links into a Brain.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one.

This record **builds on** ADR 0026. The Brain is one personal devbook folder per
user, outside every repository. This record gives that folder a place in the
shell.

It **amends** ADR 0022. The header's Identity region leads with the Brain chip
and renders with no repository configured. The Devbook side pane shows the Brain
when nothing is scoped; since ADR 0022's amendment of 2026-10-15 the Devbook
takes the whole screen instead of a side pane, and shows the Brain the same way. `shell-navigation.json` may hold the reserved Brain value
in `repositoryScope`. ADR 0022's [Amendment](0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md#amendment)
of 2026-10-13 records the change there.

## Context

```meta
```

**"No repository" is a second scope beside the scope.** The Tasks filter bar
carries a "No repo" chip. It sets `TasksDesktopState.NoRepositoryOnly` through
`SetNoRepositoryFilter`, a boolean kept apart from `SelectedRepositoryAliases`.
The header's scope and the chip both narrow the same rows, in two places, under
two names. The Board has a "No repository" column (`TasksPane.Board.cs`,
`TaskBoardGrouping`). A task's repository picker, `RepositorySelector`, reads
"No repo" as its `EmptyLabel`.

**The chip is not remembered.** `NoRepositoryOnly` lives for the session only.
`shell-navigation.json` remembers the header scope
(`ShellNavigationStore.RepositoryScope`) and nothing else about it.

**The Devbook pane has nothing to show without a repository.** With no
repository scoped it reads "Select a repository to read its devbook."
(`DevbookFolderSource.NoRepositoryScoped`). The header's Identity region renders
only while a repository is configured
(`.devbook/design/interaction-guidelines.md#shell-header`).

**The Brain needs a way in.** ADR 0026 makes the Brain a devbook outside every
repository. Work filed against no repository and notes kept outside every
repository are the same person's own things.

**Aliases are never empty.** `GitHubRepositoryRef.NormalizeAlias` trims and
lower-cases an alias. `WorkspaceSettingsStore` falls back to the repository name
when the alias is blank. So no configured repository has the empty string as its
alias.

## Decision

```meta
```

```mermaid
flowchart LR
    subgraph Scope["Header repository scope"]
        Brain["Brain (band 2, always)"]
        Div["divider"]
        Repos["repo-a | repo-b | ..."]
    end
    Brain --> Tasks["Task views, Dashboard, Sessions: tasks filed against no repository"]
    Brain -. "alone, read as nothing pressed" .-> All["Pull requests, Roadmap: everything"]
    Repos --> Tasks2["Task views, Dashboard, Sessions, Pull requests: tasks in those repositories"]
    Brain -->|"anchor, or nothing pressed"| Pane["Devbook pane shows the Brain"]
    Repos -->|"anchor"| Pane2["Devbook pane shows that repository"]
    Brain -. "repo:alias/path#slug" .-> Repos
```

### 2. Brain is the scope of everything filed against no repository

```meta
```

Brain is one value of the header's repository scope, and it means the tasks
filed against no repository. It replaces the separate session-only
`NoRepositoryOnly` boolean, so "no repository" has one name and one stored place.
A Brain chip leads the scope and needs no repository, so the scope renders with
none configured.

How each view reads Brain, the chip, the Board column, the repository picker, Ctrl,
the Devbook pane's anchor and the Roadmap are features of the Brain context:
[Brain scope](../../domain/brain/features.md#brain-scope),
[Brain mode of the Devbook pane](../../domain/brain/features.md#brain-mode-of-the-devbook-pane)
and their [requirements](../../domain/brain/requirements.md#brain-scope).

### 5. The scope is remembered with a reserved Brain value

```meta
```

`shell-navigation.json` keeps the scope in `repositoryScope`, as today
(`ShellNavigationStore.RepositoryScope`). The aliases are stored in order. The
first is the anchor, and an empty list means everything.

Brain is stored as the empty string `""`. No configured alias is ever empty (see
*Context*), so the value cannot collide with a repository. Reading a file
migrates it:

| The file holds | It reopens as |
|---|---|
| No `repositoryScope` | Everything |
| `""` in `repositoryScope` | Brain in that position, the anchor if first |
| An unknown alias | Dropped, as today |
| The old "no repository" state | Brain |

Today's "No repo" chip is not persisted, so nothing writes the last row's value
now. The row stays as a guard. *(Amended 2026-11-19: the guard is removed. See the
[Amendment](#amendment).)*

### 6. Links run from the Brain into a repository, never back

```meta
```

A Brain note may link into a repository devbook with
`repo:<alias>/<devbook path>[#slug]`. A repository devbook never links into a
Brain.

A repository chapter shows **From your Brain** backlinks to its owner only. The
backlinks come from the owner's own Brain database in app storage (ADR 0026 §4).
Nothing is written into the repository.

Since ADR 0053, a Roadmap Item's Knowledge Ref and a task's Devbook references
may name a Brain note as `#brain:<path>`. Plans and tasks are the owner's own
records, not repository history, and the address resolves for the owner only.

## Consequences

```meta
```

Positive:

- **One place to say "no repository".** The header scope answers it, and every
  view that reads the scope follows. The filter bar loses a chip.
- **The Devbook pane always has something to show.** The empty "select a
  repository" state is gone.
- **The scope works with no repository configured.** A new user with only the
  Brain still has a working header.
- **"No repository" becomes remembered.** It rides the stored scope, so it comes
  back on a fresh shell.
- **A repository stays clean.** Backlinks live in the owner's app storage, so
  personal notes never reach shared history.

Negative:

- **Band 2 is shared.** Repository identity marks also cycle through the bands, so
  a repository whose mark is band 2 wears the Brain's teal. The divider and the
  chip's first place set the Brain apart, not the colour alone.
- **Brain does not narrow everything.** Pull requests and the Roadmap read Brain
  alone as nothing pressed, so on those two surfaces pressing Brain changes
  nothing.
- **The empty string is a magic value.** Code that reads `repositoryScope` must
  know that `""` means Brain.
- **A repository chapter cannot cite a Brain note.** Links run one way only.
  The owner's plans and tasks may, since ADR 0053.

Neutral:

- **The Board's column changes name, not content.** It still holds the tasks with
  no repository.
- **Backlinks differ per person.** Two people reading one repository chapter see
  their own Brain backlinks, or none.

## Rejected

```meta
```

- **Keeping "No repo" as a Tasks-only chip beside the scope.** Two controls would
  keep narrowing the same rows under two names, and only one would be
  remembered.
- **Brain as a separate header toggle outside the scope.** It would be a second
  scope beside the first, and Ctrl could not combine it with a repository.
- **Storing Brain as a readable word like `brain`.** It collides with a
  repository whose alias is `brain`.
- **Two-way links.** A repository devbook is shared history, and the Brain is
  personal. A link back would point everyone else at a note they cannot read.
- **Showing Brain backlinks to everyone.** They would expose one person's notes to
  every reader of the repository.

## Amendment

```meta
```

**2026-11-19: the "no repository" migration is removed.** Every install has run
v0.1.149 or later, so every `shell-navigation.json` has already been read into the
shape §5 describes and written back. Pull request #1910 deleted
`ShellNavigationStore.MigrateNoRepositoryOnly`, the `noRepositoryOnly` field it
read and its tests. The last row of §5's table no longer applies: a file that still
holds the old state reads only its `repositoryScope`. The other rows, and the
decision, stand.

**2026-12-03: the view rules moved out.** The chip's place and colour, the Board
column, the repository picker, Ctrl, the Devbook pane's anchor table and the
Roadmap's reading (former §1, §3, §4 and §7, and §2's list) now live in
[Brain scope](../../domain/brain/features.md#brain-scope) and
[Brain mode of the Devbook pane](../../domain/brain/features.md#brain-mode-of-the-devbook-pane).
Local ADRs record architecture only; this one keeps the scope value, its storage and
the one-way links.

## Verification

```meta
```

Look for tests that show these behaviours; the view behaviours are proved by the
[Brain scope requirements](../../domain/brain/requirements.md#brain-scope):

1. **The scope is remembered.** `""` in `repositoryScope` reopens as Brain in its
   position, the anchor if first. An unknown alias is dropped.
2. **Links run one way.** A `repo:<alias>/<path>#slug` link in a Brain note
   resolves. A repository chapter shows "From your Brain" backlinks to its owner,
   and no file in the repository changes.
