---
name: import-plan
description: Turn an agreed specification (a .devbook/domain feature, an ADR, a project note in the person's Brain, or other planning material) into a Backlog import plan — an ordered, dependency-linked sequence of entries in Backlog's entry-text grammar, ready to paste or upload — together with a review view of it, always published as an artifact.
disable-model-invocation: true
---

# Build a Backlog import plan

Open the reply with `backlog-tools@<version>`, `version` read from `../../.claude-plugin/plugin.json`, not recalled: read by its absolute path with the file-read tool, not a shell command.

A one-shot handoff: the spec is settled and it is time to generate the next batch of AI
prompts for the Backlog app to import. This skill reads the agreed material, writes one
Backlog import plan document, publishes a review view of it as an artifact, and stops — it never writes to the
Backlog app, executes a generated prompt, or touches GitHub. Its one call to the app is a
read: a [Brain note source](#a-brain-note-as-the-source), through the `backlog` MCP server's
knowledge read tool.

Read `assets/backlog-import-grammar.md` before writing anything. It carries the exact
entry/sub-item shape, every metadata token and its values, and the plan-identity/re-import
mechanics; use only the syntax it defines.

## Inputs

- **Source material.** Path(s) to the agreed `.devbook/domain` feature chapter, an
  ADR, a design — an artifact, prototype or mockup, by URL or path — a project note in the
  person's Brain, by its address `#brain:projects/<note>.md` (see
  [A Brain note as the source](#a-brain-note-as-the-source)), or, if nothing is written down
  yet, the planning notes given inline.
- **Plan subject.** What the batch delivers; derives the shared `+tag`.
- **Target repositories.** One or more repository names the prompts target, taken as
  given: Import auto-registers one Backlog does not know yet.
- **Output.** Never asked: the plan is delivered as the review artifact (step 6) plus the
  full text inline (step 7). A `.md` file is written only when the user names a path.
- **Level.** Step-level (the default) or, when asked, [roadmap-level](#roadmap-level-mode).
- **The user's answers.** Gathered by the [interview](#interview) while the plan is written,
  never assumed.

## Prompts first

The user prefers work an AI session runs over work they do themselves, and wants every
question a step would raise answered while the plan is written, not when a step runs.
`prompt` is the default kind. A step is a `task` or `test` only when it is the closing
sign-off, or when the interview offered to hand it to an AI session and the user kept it.
A prompt runs to the end without asking anything the plan could have settled; the only
stops left in it are the gates the target repository's own process sets. A prompt never
tells the session to create, open or push a pull request: when one opens is that process's
decision, not the plan's.

## Workflow

The run ends only on step 8's report, which carries the review view's link (or its
fallback path); the interview's question rounds are the only places it waits for the user.
Nothing else — an interview answer, a sizing table, the plan text — ends a turn.

1. Read the source material in full, following any `depends-on`/prerequisite references it
   names, so ordering is grounded in what is agreed rather than guessed. Note each open
   question as you read: an unresolved decision, an alternative left open, a `TBD`, an
   `annotation` fence, a value the work needs but the source does not give. Note each
   source's address too — the repository-relative path and `#anchor` of every section, the
   URL of every artifact or design, the `#brain:` address of a Brain note — since the steps'
   `Read first:` lines are built from them. Then run the [interview](#interview)'s first round, before drafting any entry.
2. Derive the plan's `+tag`: one slug from the plan subject, written with the `+` sigil
   Backlog stores plan tags under (a `#slug` is a general tag and a different plan from
   the `+slug` the app's picker offers). Reuse the exact same slug if
   this plan is later regenerated, so Backlog's re-import recognizes it as a new version
   of this plan — clearing the entries nobody has started yet — instead of a second plan.
3. Open the document with one **`plan` entry** — the Roadmap Item the steps fill, shaped
   by the grammar's `## Two levels`: titled with the plan subject; the `+tag`; `repo:` once
   per target repository; the `*priority` the source implies; `due:` only when the source
   states a date; a `devbook:#brain:<path>` token when the source is a Brain note, which
   Import turns into the item's Knowledge Ref; no `effort:`, `!status`, `id:` or body
   boilerplate.
   Then break the work into ordered step entries, one per unit of work. Every step is
   exactly one of three kinds, decided by who does it — see the grammar's `## Entry kinds`:
   - **`prompt`** — work an AI session runs. Draft every step as one unless it cannot be.
   - **`task`** — work only the user can do even with access they could grant: an action
     in an account or on a machine no AI session can reach, or the sign-off. A decision is
     never a task — the interview asks it now.
   - **`test`** — a check the user runs by hand against work already landed, where the
     source asks for manual acceptance or exploratory testing. Draft it first as a QA
     prompt: an AI session starts the application the way the target repository says,
     drives the scenarios in a browser or harness, and captures evidence of each pass.

   Never combine a prompt with either of the others. A manual step is never a sub-item, checklist line or body
   instruction inside a prompt, and a task never carries instructions for an AI. When one
   unit of work needs both, split it: the manual step becomes its own `task` entry, and
   every prompt that needs it done waits on it with `after:`.

   For each **`prompt`** entry, in this order:
   - **Marker first.** One opening body line in the exact shape of the grammar's
     `## Plan item marker`, restating the entry's `id`, the plan tag, every `repo:` and every
     `after:` — Backlog's copy button drops the metadata line, so this is how an entry pasted
     back out of the app is still recognized and run by `run-plan-item`. Every prompt
     carries it; write the metadata line first and derive the marker from it, so the two
     never disagree.
   - **Session name second.** One body line telling whoever runs the prompt what to title
     their session, so every session spawned from this plan says which plan and which step
     it is: ``Title this session `<tag>:<n> - <Title>` before you start.`` — the bare tag,
     a colon, then the entry's numbered title exactly as written (grammar's
     `## Step numbers`). Every prompt carries it, worded the same way.
   - **Sources third.** One `Read first:` line in the shape of the grammar's
     `## Read-first line`, naming what the session must read before working: the exact
     sections of the source this step implements, shows or depends on, by
     repository-relative path and `#anchor` — never the whole source when a section answers
     — and every design, prototype or artifact the plan was made from that the step's work
     must match, by its URL. A session runs a pasted prompt with nothing but its text, so
     this line is how it reaches the context the plan was written from. Leave it out only
     when the source has no address — notes given inline — and then write what the step
     needs from them into the instructions. Write `devbook:` tokens for the same chapters
     too: Import moves those into the task's Devbook references and out of its text, so
     the line is what survives a copy. A Brain note source is named the same two ways, by
     its address: `` `#brain:projects/<note>.md` `` on this line and
     `` `devbook:#brain:projects/<note>.md` `` on the metadata line.
   - **Instructions next.** The rest of the body — concise, no padding — is the entry's
     primary content. Write every interview answer the step depends on into it as a
     settled fact — the chosen option, the exact name, value or wording — never as
     "confirm with the user", "decide whether", "TBD" or a choice left between options.
     A figure stated about the source material — rows, bullets, files, chapters — comes
     from a command run while writing the plan, never from counting by hand, and the entry
     names that command so whoever runs the step can re-derive it. Where no command can
     produce a figure, state none.
   - **Setup sub-items.** A `##` sub-item per repository prerequisite the instructions
     assume (installing a plugin, updating one, wiring a related change), ordered ahead of
     everything else in the entry, titled `Setup: ...`.
   - **Devbook reminder.** One more `##` sub-item reminding whoever runs the
     prompt to update the target repository's own devbook once it is
     done. Every prompt carries this.

   For each **`task`** entry: a title naming what the user does, then a body addressed to
   the user — what to do and what "done" looks like, concise. No marker, no session-name
   line, no `Setup:` or devbook sub-item: those direct an AI session, and a task has
   none. `- [ ]` checklist lines are fine for the user's own steps. A task or test that
   checks or acts on something the source describes — a test against the design above all —
   carries the same `Read first:` line, as the body's first line. Every task or test but
   the sign-off closes its body with one line, `Kept manual: <reason>`, in the user's
   words from the interview.

   A **`test`** entry is shaped like a task: a title naming what is checked, a body saying
   what to exercise and what a pass looks like, `- [ ]` lines for the individual checks,
   and `after:` on every prompt whose work it checks.

   The **metadata line** of every step, any kind: the type — `prompt`, `task` or `test`,
   never `idea`; always `!ready`, on every entry whatever its place in the chain — order
   is carried by `after:`, never by holding a later entry at `!draft`; always an
   `effort:<points>` estimate off the 1/2/3/5/8/13/21 scale, sized per
   [Sizing the steps](#sizing-the-steps); `repo:<name>` on every step, whatever its kind — a
   prompt once per repository it changes, a task or test once per repository its work is
   done in, on or for, and every repository the plan targets when it concerns none of them
   in particular, so no step is left unassigned in Backlog; `id:<slug>` on every entry — a
   stable slug from its title, reused verbatim when the plan is regenerated, since it is
   how Backlog recognizes an entry already under way or already finished; `after:<id>`
   once per prerequisite, including across repositories and across kinds; the shared
   `+tag`; and only the `*priority`, `@area` or `due:` the source material actually
   implies.

   Once the steps are drafted, and before sizing them, run the interview's second round.
4. Close every step-level plan with two entries, in this order and last in the document.
   Never omit either, however small the plan.
   - The **review prompt**, titled `Review the <plan subject> plan for anything missed`. It
     carries `id:review-plan`, `after:` each step nothing else depends on — the plan's
     leaves, which is every step transitively, tasks and tests included, never the `plan`
     entry — and `repo:` once per repository the plan targeted. Its body asks whoever runs it to read the source material
     against what actually landed: every entry done, and nothing dropped, deferred or left
     half-finished along the way; anything still outstanding is written up as a new entry
     rather than noted and forgotten — filed with the `backlog` server's `create_item`, its
     metadata line written like a step's, every token in its own backticks, carrying the
     plan's `` `+tag` `` and a new `` `id:<slug>` ``, since bare tokens are refused. It opens with the marker and session-name line like
     every other prompt, then — when the source has an address — a `Read first:` line
     naming all of it, and
     carries no devbook reminder — it changes no
     repository of its own.
   - The **sign-off task**, titled `Sign off the <plan subject> plan`. It carries
     `id:sign-off-plan`, `after:review-plan`, `effort:1` and, like the review, `repo:` once
     per repository the plan targeted. Its body asks the
     user to read the review's outcome and confirm the plan is complete, or pick up the
     follow-up entries it wrote — and, where the plan landed on a plan branch, to merge the
     closing pull request linked on it, which is the confirmation.
5. Number the steps: prefix every step title — review and sign-off included, never the
   `plan` entry — with `<n> - `, counting from 1 in document order, and write each prompt's
   session-name line from the numbered title. Numbers are display, not identity: a
   regenerated plan renumbers freely while `id:` stays put. Then assemble the entries into
   one Markdown document per `assets/backlog-import-grammar.md`.
6. Publish the review view — every run, before the plan text is shown. Copy
   `assets/plan-review.html` into a scratch or temporary directory outside the working tree,
   replace `{{PLAN_TITLE}}` with the plan subject as a short name (e.g. `VS Code desktop
   rollout plan`) and `{{PLAN}}` with the plan text, adding one backslash right after the
   `<` of every `</script` and `<!--` in it, case-insensitively and after any backslashes
   already there (`</script` → `<\/script`, `<\/script` → `<\\/script`) — the page removes
   exactly that one — and change nothing else. Publish that file with the
   host's artifact-publishing tool, loading it first when the host lists it as deferred, as
   a private page. The template already meets the artifact page contract: publish it as-is,
   with no design pass over it. Only when the session has no such tool at all, write it as
   `<plan-slug>-import-plan.html` in the current working directory and say to open it in a
   browser; a failed publish is reported with its error, never silently replaced by a file.
   The page parses the embedded plan itself, so the view can never disagree with the raw
   text; it shows the checks of `## Output expectations`, the dependency order as a
   diagram, and every entry with its boilerplate folded away, with the raw plan on a
   second tab. Its **Checks** mirror `## Output expectations`, so the reviewer sees at a
   glance what the plan gets wrong; when the user reports a failed check, fix the plan and
   republish the view to the same link rather than patching the view.
7. Show the full plan text inline, ready to paste. Write it to a file too only when the user
   named a path.
8. Open the report with the `show-me` skill's orientation card when it has one. Report the review view's link (or the fallback path), the file path when one was written, the entry
   count, the repositories targeted, the dependency chain, the interview's answers and the
   prompts each went into, which drafted tasks or tests became prompts, every step kept
   manual with its reason, and which sizing answered — the
   `estimate` skill, or this skill's fallback and the step it anchored on. When the source
   was a Brain note, remind the person that Import never writes into the note: the plan's
   Roadmap Tag reaches the note's `roadmap` list only through the app's **Plan this project**
   on it (local ADR 0052). Keep the report's prose to `../../resources/chat-reports.md`. Stop — do
   not open the Backlog app, run a prompt, or create a pull request.

## A Brain note as the source

A project note in the person's Brain (local ADR 0026) may be the agreed material, given as
`#brain:projects/<note>.md` — its path from the Brain's root behind `#brain:`, the address of
`.devbook/domain/brain/features.md#mcp-brain-scope` and local ADR 0053.

- **Read it through the app, never off the disk.** Call the `backlog` MCP server's
  `read_knowledge_chapter` with `repository` `#brain` and `chapterPath` the path without its
  prefix (`projects/<note>.md`). The Brain is no repository: never look the address up in a
  repository's devbook. Without the server, or when it answers that no Brain is set, say so
  and ask for the note's text inline instead; it is then notes given inline, with no address.
- **The `plan` entry carries its Knowledge Ref**: `` `devbook:#brain:projects/<note>.md` `` on
  its metadata line, which Import makes the new Roadmap Item's Knowledge Ref.
- **Every step that builds on it names it**: the address in its `Read first:` line and the
  same `devbook:#brain:...` token on its metadata line, so the task's Devbook references hold
  it and `run-plan-item` reads it before working. The review prompt names it too.
- **Never copy the note's words** into a step beyond what the step needs to run: it is the
  person's own, and a plan's text travels to every device and every reader of the backlog.
- **`repo:` is unchanged.** It names the repositories the work lands in; the Brain is never
  one.
- **Import never writes into the note.** The plan's Roadmap Tag lands in the note's `roadmap`
  list only when the person runs the app's **Plan this project** on it (local ADR 0052); the
  report says so (step 8).

## Interview

Ask with the host's question tool where it has one — several questions per round, each
with the options the source supports and a recommended one first — otherwise as one
numbered list in chat, and wait for the answers. Ask only what the source and the target
repository do not already answer; read the repository before asking about it.

- **Round one, before drafting** — everything a prompt would otherwise stop to ask:
  - *Decisions:* each open question noted while reading, and each choice the work forces
    that the source leaves open — an approach, a name, a scope edge, wording a user sees.
  - *Values:* inputs the work needs that are not in the source or the repository — a
    version, an endpoint, an identifier, a date. Never ask for a secret's value; ask where
    the session will find it (a signed-in CLI, a user-secret, an environment variable).
  - *Access:* for work in an account, a service or on a machine, whether an AI session can
    be given a way in — a signed-in CLI, an MCP server, a test account, the running
    harness. Access the user grants becomes a `Setup:` sub-item of the prompt that uses it.
  - *Acceptance:* for each check the source leaves to a person, what a pass looks like, so
    a QA prompt can run it.
- **Round two, after drafting** — one question per step still drafted as a `task` or
  `test`, the sign-off aside: hand it to an AI session (as a prompt, with the access it
  needs), or keep it manual, and why. A handed-over step becomes a `prompt`; a kept one
  records the reason as its `Kept manual:` line. Skip the round when nothing is left.
- **Further rounds** whenever writing a prompt turns up a question the answers do not
  settle. Never guess an answer and never leave one for the step to ask.

## Sizing the steps

Size every step in one pass once all of them are drafted, never one at a time as each is
written — a point only means something beside the others.

- **An `estimate` skill, when the session has one.** It is the repository's own sizing
  procedure (devbook seeds it), held to reference work that already landed, so
  a point means the same in every plan. Invoke it with each step's title, kind and
  instructions and write the points it returns unchanged. Its table is this run's input,
  never its reply: run it in a sub-agent when the host has one, so the table comes back to
  this run; loaded inline, write the points into the entries and go straight on to step 4
  in the same turn.
- **Otherwise, this fallback**, which is relative within this plan only. Anchor on the most
  typical step and give it `3`; size every other step against it on the 1/2/3/5/8/13/21
  scale — a fraction of its work is `1` or `2`, about twice is `5`, about three times is
  `8`. Size a `task` or `test` by the user's work the same way. Then compare the steps
  pairwise and fix any pair whose points disagree with how their work compares. A step at
  `13` or `21` is usually two steps: split it unless the source names it one unit.

Either way the sign-off task stays `effort:1`.

## Roadmap-level mode

When asked for the roadmap level, the source is a set of agreed feature chapters and the
document is `plan` entries only: one per chapter, shaped as in step 3, its `+tag` from the
chapter's slug and `after:<tag>` once per chapter its `depends-on` list names. No steps, no
review prompt, no sign-off task — each feature's steps come later from a step-level run
under the same tag. Steps 5–8 apply unchanged.

## Output expectations

- One Markdown document; every entry's body precedes its `##`/`- [ ]` sub-items.
- It opens with its one `plan` entry (roadmap level: holds only `plan` entries), carrying
  exactly one `+tag` and no `effort:`.
- Every step is `prompt`, `task` or `test`, is titled `<n> - <Title>` with steps numbered
  1, 2, 3… in document order, and states `!ready`, an `effort:`, an `id:`, at least one
  `repo:`, and the plan's shared `+tag`; every prompt also opens with the marker line, then the
  session-name line naming `<tag>:<its title>`.
- Every prompt whose source has an address carries a `Read first:` line third — the review
  naming all of it, every other prompt the sections and designs its own work needs — and so
  does every task or test that checks or acts on what the source describes.
- No prompt contains a manual step in any form — no `Manual:` sub-item, no "ask the user
  to…" instruction — or an open decision: no "confirm with", "decide whether", `TBD`, or
  choice left between options. No task or test contains instructions for an AI.
- No prompt tells the session to create, open or push a pull request.
- Every task or test other than the sign-off is one the user was asked about and kept
  manual, and says why on its `Kept manual:` line; the rest became prompts.
- `after:` correctly expresses the plan's dependency order, including cross-repository
  dependencies and prompts that wait on a task, and never names the other level.
- The last two entries are the plan review, waiting on every leaf of that order, and the
  sign-off task waiting on the review.
- The run ends on step 8's report and nowhere earlier but the interview's waits; a turn
  that ends without the review view published is an unfinished run.
- A review view built from `assets/plan-review.html` is published as an artifact every run,
  before the plan text is shown, its link is in the report (its fallback path only when the
  host has no artifact tool), and none of its checks fail.
- No file changes in the working tree beyond a plan file the user named or the review
  view's no-artifact fallback; no call to the Backlog app or GitHub but the read of a Brain
  note source.
- A plan made from a Brain note carries its `devbook:#brain:` token on the `plan` entry and
  on every step that builds on it, and names the address in those steps' `Read first:` lines.

## Reference

- `assets/backlog-import-grammar.md`
- `assets/plan-review.html` — the review view template; its checks mirror the grammar.
