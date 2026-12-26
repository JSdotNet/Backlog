---
name: import-plan
description: Turn an agreed specification — a .devbook/domain feature, an ADR, a design, a Brain project note or inline planning notes — into a Backlog import plan of ordered, dependency-linked entries in Backlog's entry-text grammar, plus a review view always published as an artifact.
disable-model-invocation: true
---

# Build a Backlog import plan

Open and shape the reply per `../../resources/skill-reply.md`.

A one-shot handoff: read the agreed material, write one import plan, publish its review view, and stop.
Its only call to the Backlog app is the knowledge read of a Brain note source; it runs no generated prompt, touches no GitHub, and changes no file but a plan file the user names or the view's fallback.

Read `assets/backlog-import-grammar.md` before writing, and `../../resources/plan-extension.md` for the shapes of the lines it names there: use only the syntax the two define. Write the entries per `resources/entries.md`.

## Inputs

- **Source material**: a `.devbook/domain` feature chapter, an ADR, a design (artifact, prototype or mockup, by URL or path), a Brain project note `#brain:projects/<note>.md` (handled per `resources/brain-note-source.md`), or inline notes when nothing is written down.
- **Plan subject**: what the batch delivers; the `+tag` comes from it.
- **Target repositories**: names taken as given; Import auto-registers one Backlog does not know.
- **Level**: step-level by default; roadmap-level when asked: one `plan` entry per agreed feature chapter, its `+tag` from the chapter's slug, `after:<tag>` per chapter its `depends-on` names, and no steps, review or sign-off; steps 5–8 still apply.
- Output is never asked: the review view (step 6) plus the text inline (step 7).

## Workflow

The run waits for the user only at the interview's rounds (`resources/interview.md`) and ends only on step 8's report; a turn that ends before the view is published is an unfinished run.

1. Read the source in full, following its `depends-on`/prerequisite references.
   - Note each open question: an unresolved decision, an open alternative, a `TBD`, an `annotation` fence, a value the work needs that the source omits.
   - Note each source's address — path and `#anchor` of every section, every artifact or design URL, a `#brain:` address — for the `Read first:` lines.
   - Then run interview round one, before drafting any entry.
2. Derive the `+tag`: one slug from the plan subject, with the `+` sigil, reused verbatim whenever this plan is regenerated (grammar `## Plan identity and re-import`).
3. Write the `plan` entry, then one step entry per unit of work, per `resources/entries.md`. Then run interview round two.
4. Size every step in one pass per `resources/sizing.md`, then close the plan with the review prompt and sign-off task (`resources/entries.md#closing-entries`).
5. Number the steps per grammar `## Step numbers`, write each prompt's session-name line from its numbered title, and assemble one document.
6. Publish the review view, every run, before the plan text is shown:
   - Copy `assets/plan-review.html` to a scratch directory outside the working tree and replace `{{PLAN_TITLE}}` with a short name (e.g. `VS Code desktop rollout plan`).
   - Replace `{{PLAN}}` with the plan text, adding one backslash right after the `<` of every `</script` and `<!--`, case-insensitively and after any backslashes already there (`</script` → `<\/script`, `<\/script` → `<\\/script`). Change nothing else.
   - Publish it as-is, as a private page, with the host's artifact tool (load it first when deferred); the template already meets the page contract. Report a failed publish with its error, never silently replaced by a file.
   - With no such tool, write `<plan-slug>-import-plan.html` in the working directory and say to open it in a browser.
   - When the user reports a failed check, fix the plan and republish to the same link.
7. Show the full plan text inline, ready to paste; write it to a file only at a path the user named.
8. Report the view's link (or fallback path), any file path, the entry count, the repositories and the dependency chain.
   - Each interview answer and the prompts it went into, the tasks or tests that became prompts, every step kept manual with its reason, and which sizing answered (`estimate`, or the fallback and its anchor step).
   - For a Brain note source, say Import never writes into the note: the Roadmap Tag reaches its `roadmap` list only when the person writes it there (local ADR 0092 §11).
   - Then stop: do not open the Backlog app, run a prompt, or create a pull request.
