---
name: final-check
description: Close a finished Backlog plan once, at the end, in the session it was written in — bring the checkout up to the plan's landed tip, review what each entry actually implemented against the plan and the specification this session holds (its artifacts, design or plan text), read from CI whether the whole builds and its tests pass, list every spec the plan added or touched with its proof, then fix the gaps the person accepts in this same session through the repository's gate. Run after execute-plan has landed every entry.
disable-model-invocation: true
---

# Final check of a finished plan

Open and shape the reply per `../../resources/skill-reply.md`.

Read `../import-plan/assets/backlog-import-grammar.md` (`## Entry kinds`, `## Read-first line`)
and `../../resources/repository-conventions.md`; for a plan `execute-plan` ran, also the installed
`backlog-desktop` plugin's `skills/execute-plan/assets/landing-modes.md`. It edits, commits, pushes
and merges only inside step 7's gate run, and never transitions an entry or ticks a check.

## Workflow

1. **Plan.** The `+tag` from the request, else the plan this session wrote, else ask.
   - `get_plan_items` (`includeBody: true`) on the `backlog` MCP server, else the plan text in this session.
   - Per step: type, status, pull request (`gh pr list --head <entry-branch> --state all --json number,state,baseRefName,mergedAt,mergeCommit,url`,
     the name resolved per `repository-conventions.md`).
   - Per merged pull request: its merge commit (`gh pr view <n> --json mergeCommit`) and the files it changed,
     `git diff --name-only <mergeCommit>^1 <mergeCommit>`.
   - The specification: the artifacts this session published (each read back, latest version), a design canvas, the plan text.
2. **Update.** `git fetch origin`. The tip is `origin/<base>`, except: branch mode → `origin/<integration>`
   while its closing pull request is open (**The closing pull request** in `landing-modes.md`); stacked mode
   → the top of the unmerged stack. A clean checkout with no commits of its own → `git merge --ff-only <tip>`;
   else `git worktree add --detach` at the tip in the scratch directory, removed before step 7. Never stash,
   rebase or switch a branch with work on it.
3. **Review.** Per `prompt` entry, read its instructions, `- [ ]` checks and `Read first:` sections, then find
   each promised behaviour at the tip, `file:line` per verdict — never from a title or a green build:
   - verdicts: *implemented*, *partial* (what is missing), *missing*, *not landed* (pull request open or absent);
   - across entries: two that built the same thing, leftovers (`TODO`, skipped tests, dead flags) in the
     merged diffs, and what the specification asked that no entry covered;
   - more than five entries → one fresh-context reviewer sub-agent per entry, briefed with the entry and the tip, never the verdict.
4. **CI.** Read results; run no build, test or check command. The repository's workflow files say which workflows
   run its tests, when, and which changes narrow or skip them.
   - Each entry's pull request and the closing one: `gh pr checks <number>`. No checks reported → say why (a conflict, no trigger).
   - The base's latest test run, scheduled, pushed or manual: the newest `success` or `failure` in
     `gh run list --workflow <file> --branch <base> --limit 10 --json event,headSha,conclusion,url`.
   - The tip is *covered* by one run of the full suite, passed or failed, never one skipped or narrowed to its own diff:
     a closing pull request open → its checks; a stack not yet merged → its top's checks; else the base's run, when its
     `headSha` descends from every entry's merge commit, or from the last closing pull request's
     (`git merge-base --is-ancestor`). Entries green one by one do not cover it.
5. **Proof**, where the repository adopted `test-evidence` — `.agents/skills/test-evidence.md`, or `test-evidence`
   among `procedures.adopted` in `.devbook/config.json`; otherwise skip this step. Every spec the plan added or
   touched, with its proof, at the tip, in a checkout with nothing untracked outside `.evidence/` — the check marks
   untracked files too. It reads a run's results and starts none:
   - **Manifest**: the newest one CI published for the base, where the repository's `publish-evidence` procedure says
     (in Backlog, the `<short-sha>/` folder on `evidence/main`), copied to `.evidence/publish/<short-sha>/`. Use it
     only when its `commit` descends from every entry's merge commit, or from the last closing pull request's; with
     a closing pull request or a stack still open, none covers the tip. Never look for a feature's evidence branch: it
     is deleted when its pull request closes. None covers it → no proof yet: it waits for the local run step 6 offers.
   - **Base**: the first parent of the earliest merge commit among the plan's merged entries
     (`git rev-parse <mergeCommit>^1`), the commit just before the plan's first merged entry.
   - **Marks**: delete `trace.json` and `trace.md` beside the manifest, since CI wrote them without a base, then
     `node .devbook/_tools/devbook-meta/build.mjs --check --results <manifest> --base <base>`. No new `trace.json` →
     report the failure, never an empty table; a non-zero exit with one only means flags. Read from `trace.json`
     the rows with a `change` (`added`, `changed`, `test`) and the `removed` list; never work the marks out from the diff yourself.
   - **The plan's rows**: unrelated work that landed since the base is marked too. Keep a row when a plan
     pull request's changed files hold its chapter's file or, for a `test` row, the file that defines a test
     it links; that pull request's entry is the row's entry, the last merged when several touched it. Keep a
     `removed` chapter when a plan pull request changed its file. Drop the rest.
   - **Journeys**: the ones the kept rows' `#### Scenario:` cases name on their `Proved by:` lines. CI may carry an
     older journey run forward: one whose `run.json` is missing, or whose `ranAt` is before the plan's last merge,
     is not proved at the tip, whatever its row says.
   - **Moved**: compare each kept spec at the tip with what the plan's text and the specification say of it.
     One that differs is no gap, since specs may be adjusted during a change: note what moved.
6. **Report.** One table: `<n> - <Title>`, status, pull request, verdict, evidence. Then CI: each red or missing run with
   its link and failures verbatim, and the run that covers the tip, or that none does. Then cross-entry findings, the
   `task`/`test` entries still open, and whether the sign-off is ready to tick, and why.
   - Then the specs table: spec (its chapter address), entry, `added` or `changed` (`test changed` for a
     `test` row), result, flags. A spec whose result is not `passed` — no result included — or that carries
     a flag of severity `error`, is a gap. Under it, the journeys not proved at the tip, the `removed`
     chapters, no proof owed, and each spec that moved from the plan's text with one line on what moved.
   - With no manifest for the tip, one line instead: the specs are not traced yet, and the local run would do it.
     Without `test-evidence`: the repository has not adopted it, so no spec is traced.
   - Number each gap; close with one question: fix all, some, or none.
   - With the tip uncovered, by a test run or by a manifest, or a journey not proved at it, it also offers a run of
     the repository's test suite here, at the tip: only on a yes, and read what the run reported, not its exit code. Where `test-evidence` is adopted, that
     run goes through its procedure, so it leaves `.evidence/publish/<short-sha>/manifest.json`. Do step 5 on it, run
     the journeys it names through `devbook:scenario-run`, map the manifest again with them (in Backlog, the Map command
     with `--journeys`), and run step 5's check again. A journey that cannot run stays as it ran. Then report the
     specs table.
7. **Fix**, only on the person's yes, in this session: one run of the repository's code gate (its `flow-*`
   skill) for the accepted gaps, its request naming each gap with its entry and `file:line`.
   - Its base is the tip's branch (base, integration branch, or the stack's top entry branch); it works in
     this checkout when step 2 fast-forwarded it, else in its own worktree cut from that branch.
   - A gap where the specification itself is wrong goes to the gate's spec flow. A *not landed* entry is no
     gap: say which pull request it waits on.
