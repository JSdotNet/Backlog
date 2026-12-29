# Decide a gate Backlog holds

Read at step 3 for each gate `pm-call.mjs gates <repo>` lists (`list_held_gates`), by its `route`.
Backlog holds each for one tick only.

- **`person`** — no queue approval: a fixer's gate, or a run the person did not queue; or a gate
  other than Personal Validation, the only one you may decide; or Personal Validation the person kept on the Factory tab →
  `pm-call.mjs decide <repo> <run>` with no judge, which passes it to the person.
- **`judge`**:
  1. Find the run's worktree (the `watch` session's `get_run`, or the `watch` session of its
     entry) and write `{"worktree":"…","base":"origin/<the branch the run targets>","flow":"<the run's skillId>","stages":[the run's stages],"itemSpentTokens":<the entry's runs' tokens so far, from list_run_usage>,"protectedPaths":[the protected argument's globs]}`;
     leave `protectedPaths` out when it was not given, so the Factory tab's hold.
     Copy each stage as `get_run` answers it, its `output` uncut: `facts` reads the trace and the unchaptered criteria there.
     Only when the stages carry no `output` key, an older app's answer, add `"trace":"<the trace.json path its latest Spec Check
     stage reported, relative to the worktree>"` and `"unchaptered":[each unchaptered criterion its Scope recorded]`.
  2. `pm-call.mjs facts <repo> <run> @<file>`, with `--gate-provider <gateProvider>` and `--gate-model <gateModel>` when given, runs the scripted checks: no protected path, decision
     record or devbook chapter touched, but for a requirement or invariant; not a `flow-spec` run; checks green or still running, else Review, Build & Test and Verify done;
     the day's budget and the entry's cap not reached; and the proof (local ADR 0094 §17): the run's own `trace.json`, of
     its branch and written at the head commit the gate judges or the commit under it, with every marked spec `passed` and no flag of severity `error` — a missing one only when Build & Test
     and Spec Check were both skipped for a recorded reason — and no unchaptered criterion. A failed spec, another
     branch's or commit's trace, a missing trace or an unchaptered criterion is one reason each. No marked spec passes, its
     `proof.notes` saying the change touched none. `judge: false` → `pm-call.mjs decide <repo> <run>`, no judge.
  3. `judge: true` → have it judged in a **fresh context** by `gate-judge.md`, handed the `facts`
     answer: its `gateProvider` null, on this session's provider, a sub-agent (the Agent tool), `model`
     its `gateModel` when not null; on another `gateProvider`, that provider's command line, non-interactive, in a new
     process, the brief as its prompt — one not installed passes the gate to the person, saying so.
     Write its JSON answer to a file and run `pm-call.mjs decide <repo> <run> @<file>`. An approval's note gains one
     line per spec in `proof`: its address, added, changed, test or removed, its result, and its evidence link — the
     `evidence/<branch-slug>` commit's when its tip holds the run's folder, else the manifest's CI artifact — so the digest names every adjusted spec.
- `decide` passes `decide_gate` the provider and model that judged it — `facts`' settings, else the
  judge's own report — which the app records on the gate decision; an app that learns neither from
  you nor from this session refuses with `sequencer.judge_unknown`. The run reads the answer as
  `by: stand-in` with `delegated.to: project-manager`. It approves only with the person's queue approval, every scripted
  check passed and the judge's approval; the app records it in its digest, delegated under the
  queueing. Anything else — a head commit moved since `facts`, another gate, a refusal such as
  `sequencer.hold_ended` or `sequencer.judge_not_independent` (this session worked on the run) — it passes to the person and records: then `notify` them, `title`
  `<repository> · <entry title> · Gate`, `severity` `warning`, with its `reasons`.
- `decision: pending`: Backlog answered `sequencer.checks_pending` — the checks are still running or
  no pull request is open yet. Nothing is recorded, and the hold ends before your next tick. So decide
  every other gate first, then run the same `decide` with `--wait 540`, its shell call's timeout at ten
  minutes, again after each `pending` until a minute before the gate's `heldUntil`. With several
  pending, give each `--wait 60` in turn, the earliest `heldUntil` first. After the hold it is the
  person's: Backlog asks them itself, so neither decide nor notify.
- `decision: elsewhere`: the person or the session already decided it.
