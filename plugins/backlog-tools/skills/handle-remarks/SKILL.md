---
name: handle-remarks
description: Handle the private reading notes (remarks) a person left on this repository's Devbook chapters in the Backlog app, and close the loop on each one. Use when asked to handle, answer, clear, work through or empty the Devbook notes, remarks or annotations for a repository, or when a session is told there are open notes waiting. Answers each note in the app's own note store — a default-branch note by a reply through `devbook_post_note` and `devbook_resolve_note`, any other in the session report and closed with `resolve_annotation` — and never writes an `annotation` fence. Commits nothing and never pushes; a chapter fix an answer needs goes through the delivery gate.
---

# Handle the remarks on a repository's Devbook chapters

Open and shape the reply per `../../resources/skill-reply.md`.

A review note lives in Backlog's note store, answered through the `backlog` MCP server
(`.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md`,
`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`). Devbook contract 38
retired the `annotation` fence: the checker rejects one, so this skill writes no file at all.

| The note | Reply | Resolve |
| --- | --- | --- |
| A repository's note on its default branch | `devbook_post_note`, `replyTo` the note's id | `devbook_resolve_note` |
| A note those refuse — `unknown-note` once retried with the note's own address from `devbook_list_notes`, a note left on a branch snapshot, a Brain note (`brain.no_workflow_state`) | the answer in the session report, naming the note | `resolve_annotation` |

`resolve_annotation` takes any note `list_annotations` reports, Brain notes included, but carries
no reply — so for those the report is the record of the answer.

## Workflow

1. **Place.** Read `owner/name` off the git remote — every Backlog call carries it as
   `repository` — and confirm the checkout is that repository.
2. **Read the inbox**, one chapter at a time, the chapters taken from the request, notification or item:
   - `devbook_list_notes` lists a chapter address's default-branch notes; `list_annotations` one
     `chapterPath`'s notes on the branch the repository is read from, or one Brain note's.
   - No reachable Backlog → say so, stop. `list_annotations` answers `archived: true` → the devbook
     is read-only: reply to and resolve nothing, say so, stop.
   - Take open notes only: a resolved one is answered, a draft was never sent.
3. **Answer each note** from the chapter and what the remark is about — code, decision, neighbouring
   chapters. One you cannot answer stays open, with why. A needed chapter or code change goes through
   the delivery gate (`CLAUDE.md` — `delivery:flow-spec` for a chapter, `delivery:flow-code` for code),
   and the answer says it is being made there.
4. **Record the answer** by the table: `devbook_post_note` with `replyTo` the note's id and the answer
   as `body`, or the answer in the report against the note.
5. **Resolve the note** by the table, only after its answer is recorded: a note resolved without its
   answer has lost it.
6. **Report** every note answered and how — the full answer for one answered in the report alone —
   every note left open with the reason, and every fix handed to the gate. Push and open nothing.
