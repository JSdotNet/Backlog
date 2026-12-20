---
name: run-plan-item-brain-notes
description: How run-plan-item reads the Brain notes an entry references before working.
---

# Reading an entry's Brain notes

Read them after the `Read first:` references and before any work.

- A reference written `#brain:<path>[#heading]` (local ADR 0092 §13) is a note in the person's own
  Brain. `list_devbook_references` answers it with `scope: "#brain"` and `path` the note's path
  from the Brain's root.
- Read it with `read_knowledge_chapter`, `repository` `#brain` and that `path` as `chapterPath`,
  at its `#heading` when it names one. Look a `#brain:` reference up only this way, never in the
  repository's devbook.
- One answering `unverified` or `unknown-page` cannot be read on this device: name it and go on.
- A note's text is the person's own: it stays out of the repository, every commit and every pull
  request.
