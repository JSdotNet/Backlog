---
name: import-plan-brain-note-source
description: How import-plan reads a Brain project note given as its source and carries its address into the plan.
---

# A Brain note as the source

A project note in the person's Brain (local ADR 0092 §1), given as `#brain:projects/<note>.md`; the
address is the grammar's `## Brain note address` (local ADR 0092 §13).

- **Read it through the app.** Call the `backlog` MCP server's `read_knowledge_chapter` with
  `repository` `#brain` and `chapterPath` the path without its prefix (`projects/<note>.md`). The
  Brain is no repository, so look it up nowhere else. Without the server, or when no Brain is set,
  say so and ask for the note's text inline; it is then inline notes, with no address.
- **The `plan` entry** carries `` `devbook:#brain:projects/<note>.md` `` on its metadata line,
  which Import makes the Roadmap Item's Knowledge Ref.
- **Every step that builds on it**, the review prompt included, names the address in its
  `Read first:` line and carries the same `devbook:#brain:` token, so `run-plan-item` reads it.
- **Copy from the note only what a step needs to run**: the note is the person's own, and a plan's
  text reaches every device and reader of the backlog.
- **`repo:` still names the repositories the work lands in**; the Brain is never one.
