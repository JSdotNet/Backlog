---
name: import-inbox
description: Turn an export from another to-do tool (Microsoft To Do first) into a Backlog inbox import manifest — Markdown with front matter, one item per open task, completed tasks dropped — together with a review view of it, always, ready for the Sources panel's Import file.
disable-model-invocation: true
---

# Build an inbox import manifest

Open and shape the reply per `../../resources/skill-reply.md`.

A one-shot handoff: read the export, write one manifest and its review view, and stop. Import is the app's — **Import file…** in the Inbox's Sources panel (local ADR 0100); this skill calls neither the app, the source tool nor GitHub, and writes no file but the manifest and its view.

Read `assets/inbox-import-manifest.md` before writing: it is the manifest's one shape, every field's rule and a worked example. Teach a new tool as another row of [Formats](#formats) plus its sniff in step 1.

## Inputs

- **The export**: a file path, or pasted inline. With no Microsoft To Do export yet, give the person `resources/microsoft-todo-export.md`.
- **The tool**, when the export does not say; its slug is the manifest's `tool`, confirmed by step 1.
- **Label and list mappings**, asked after step 1, showing each label and list with its open-item count.
  - Which labels become Inbox tags: all, none, or named; the rest are dropped.
  - Which lists file into which Inbox List (the rest land unfiled; each named Inbox List must exist before the import, which never creates one).
- **Output**: a folder, or "paste it here"; ask when neither is stated.
- Completed items are dropped without asking.

## Formats

| Tool (`tool`) | Sniff | Stable id | Captured at | Link | Labels | Lists | Completed |
|---|---|---|---|---|---|---|---|
| Microsoft To Do (`microsoft-todo`) | JSON with `source: microsoft-graph-todo`, or any JSON whose tasks carry `@odata.etag`, `status` and `createdDateTime` — a bare Graph `value` array included (then ask which list it is) | task `id` | `createdDateTime` | first `linkedResources[].webUrl`, else the first `http(s)` URL in the title or body | `categories` | the enclosing list's `displayName` | `status: completed` |

## Workflow

1. **Sniff the format** against [Formats](#formats). An export matching no row stops the run: say what it looks like and that this tool is not known yet; never guess a mapping for an unknown shape.
2. **Pick the stable id** from the row's id field; a task without one gets the grammar's fallback id, counted in the report.
3. **Drop completed tasks**, keeping every other status; count the drops per list.
4. **Normalise timestamps** to UTC `YYYY-MM-DDTHH:MM:SSZ`, dropping fractional seconds (Graph often sends seven digits).
5. **Keep the original link** as `url` per the row's link rule; with none, leave `url` out; never make one up.
6. **Map labels and lists** from the person's choices; collect anything unmapped for the report.
7. **Write the notes** per the grammar: the body (HTML converted to Markdown), then checklist steps as `- [ ]`/`- [x]`, then one line for facts without a field, e.g. `Due 2026-10-03 · high importance in Microsoft To Do.`
8. **Write `<tool>-inbox-import.md`** into the output folder, in the tool's task order; show it inline when asked for a paste.
9. **Build the review view**, every run:
   - Copy `assets/inbox-import-review.html`; replace `{{MANIFEST_TITLE}}` with a short name (e.g. `Microsoft To Do inbox import`) and `{{MANIFEST}}` with the manifest verbatim, each `</script` written `<\/script`. Change nothing else.
   - Publish it as an artifact when the host offers one, else write `<tool>-inbox-import.html` beside the manifest and say to open it in a browser.
   - When a check fails, fix the manifest and rebuild the view; never patch the view.
10. **Report** the manifest's path, the view's link or path, and the counts: items written per Inbox List and unfiled, completed tasks dropped per source list, ids that fell back, every label and list left unmapped.
    - Name the Inbox Lists that must exist before the import.
    - When a re-import is being prepared, say a task moved between To Do lists since the last export gets a new Graph id and comes in again.
    - Then stop: opening the app, importing and deleting the export are the person's.
