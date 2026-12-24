# ADR 0091: Chapter diagrams are Mermaid, drawn on demand

```meta
date: 2026-12-20
related: [".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/11-risks-and-technical-debt.md#technical-debt", ".devbook/arc42/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/arc42/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md", ".devbook/arc42/tdr/0001-archify-artifacts-are-invisible-on-a-branch-snapshot.md", ".devbook/design/component-libraries.md#diagram-and-graph-strategy", ".devbook/domain/devbook/context.md", ".devbook/domain/devbook/requirements.md", ".devbook/tech/shared.md#mermaid", ".devbook/tech/tooling.md#archify"]
c4: [backlog.desktop.devbook]
```

A chapter's diagram is its Mermaid fence, and the app draws it from that source when the chapter is
opened. No rendered picture and no second specification of a diagram is kept anywhere.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built. A **local** decision; every
bare ADR number below means the local one.

## Context

```meta
```

This record merges ADR 0034 (rendered artifacts drawn on demand) and 0057 (Archify retired), and
carries the choice that stands after both.

**A richer picture was tried and cost more than it gave.** Archify re-authored each fence as a
specification and rendered it into a 700 KB page. Committed, the pages were about 34 MB of a 55 MB
tree. Drawn on demand, they still needed a vendored generator of about 39,000 lines and Node on the
reader's machine. Every edited fence left its specification out of date. The flag that showed them
was off by default, so nobody saw them.

## Decision

```meta
```

### 1. The fence is the whole diagram

```meta
```

Mermaid draws a chapter's `mermaid` fence when the chapter is shown. The library is vendored with
the app, so drawing needs no network. When drawing fails, the source is shown.

- **No second renderer is offered for a chapter's fence,** so there is no renderer switch and no
  out-of-date notice.
- **Two views draw for themselves.** A C4 view is embedded as `![…](c4:<view key>)` and is not a
  fence. The Domain view lays out the lifecycles, flows and class models it reads from the fences,
  and hands a diagram it cannot read to Mermaid (ADR 0090).

### 2. Nothing rendered is committed or cached

```meta
```

The repository holds no rendered picture, no specification beside a fence and no generator for
either. The app starts no process to show a chapter.

### 3. Another repository's Archify files stay out of the way

```meta
```

Another repository may still carry `_archify/` folders and `ext.archify.*` metadata. An `_archify`
folder is never listed, never indexed and never fetched with an area. The metadata is another tool's
and is carried as written. The fences are drawn with Mermaid like any other.

## Why

```meta
```

- **A diagram edit is one edit,** with nothing beside it to go out of date.
- **A clone and a branch snapshot draw the same diagrams** the same way, which resolved
  [TDR 0001](../tdr/0001-archify-artifacts-are-invisible-on-a-branch-snapshot.md).
- **GitHub draws the same fence,** so a chapter reads the same in a pull request.

## Rejected

```meta
```

| Alternative | Why not |
| --- | --- |
| Commit the rendered pictures, in git or in Git LFS | Every redraw rewrites megabytes, and LFS would have to be set up in every clone, worktree and CI job. |
| Render artifacts on demand into app storage | It needs Node on the reader's machine, and it runs a generator script from the clone. |
| Keep the generator for authoring by hand | Nothing in the app would show its output, so it would drift unseen. |

## Consequences

```meta
```

- **A diagram is as rich as Mermaid allows.** One that needs more has to be a C4 view, or wait for a
  new decision.
- **The pane draws no `ext.*` row.** The shared metadata component shows another tool's fields, but
  the Devbook pane's views draw no secondary fields at all.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for chapter diagrams, merging ADRs 0034 and 0057. | Plan `backlog-solution-refactor`. |
| 2026-11-19 | Archify is retired, and Mermaid is the only renderer (was ADR 0057). | Its flag was off by default, and every fence edit cost upkeep. |
| 2026-10-15 | Archify's pictures are drawn on demand and no longer committed (was ADR 0034). | The renders were more than half of the tracked tree. |
