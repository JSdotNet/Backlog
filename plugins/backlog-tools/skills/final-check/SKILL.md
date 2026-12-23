---
name: final-check
description: Close a finished Backlog plan once, at the end, in the session it was written in — bring the checkout up to the plan's landed tip, review what each entry actually implemented against the plan and the specification this session holds (its artifacts, design or plan text), confirm the whole builds and its tests pass, then fix the gaps the person accepts in this same session through the repository's gate. Run after execute-plan has landed every entry.
disable-model-invocation: true
---

# Final check of a finished plan

Open and shape the reply per `../../resources/skill-reply.md`.

Read `../import-plan/assets/backlog-import-grammar.md` (`## Entry kinds`, `## Read-first line`)
and `../../resources/repository-conventions.md`; for a plan `execute-plan` ran, also the installed
`backlog-desktop` plugin's `skills/execute-plan/assets/landing-modes.md`. It edits, commits, pushes
and merges only inside step 6's gate run, and never transitions an entry or ticks a check.

## Workflow

1. **Plan.** The `+tag` from the request, else the plan this session wrote, else ask.
   - `get_plan_items` (`includeBody: true`) on the `backlog` MCP server, else the plan text in this session.
   - Per step: type, status, pull request (`gh pr list --head <entry-branch> --state all --json number,state,baseRefName,mergedAt,url`,
     the name resolved per `repository-conventions.md`).
   - The specification: the artifacts this session published (each read back, latest version), a design canvas, the plan text.
2. **Update.** `git fetch origin`. The tip is `origin/<base>`, except: branch mode → `origin/<integration>`
   while its closing pull request is open (**The closing pull request** in `landing-modes.md`); stacked mode
   → the top of the unmerged stack. A clean checkout with no commits of its own → `git merge --ff-only <tip>`;
   else `git worktree add --detach` at the tip in the scratch directory, removed before step 6. Never stash,
   rebase or switch a branch with work on it.
3. **Review.** Per `prompt` entry, read its instructions, `- [ ]` checks and `Read first:` sections, then find
   each promised behaviour at the tip, `file:line` per verdict — never from a title or a green build:
   - verdicts: *implemented*, *partial* (what is missing), *missing*, *not landed* (pull request open or absent);
   - across entries: two that built the same thing, leftovers (`TODO`, skipped tests, dead flags) in the
     merged diffs, and what the specification asked that no entry covered;
   - more than five entries → one fresh-context reviewer sub-agent per entry, briefed with the entry and the tip, never the verdict.
4. **Build.** The build, test and check commands (the devbook check where there is one) the repository's
   instructions name, at the tip; read what the test run reported, not its exit code. Then
   `gh run list --branch <base> --limit 5` for red CI on the tip.
5. **Report.** One table: `<n> - <Title>`, status, pull request, verdict, evidence. Then build, tests and CI with
   failures verbatim, cross-entry findings, the `task`/`test` entries still open, and whether the sign-off is
   ready to tick, and why. Number each gap; close with one question: fix all, some, or none.
6. **Fix**, only on the person's yes, in this session: one run of the repository's code gate (its `flow-*`
   skill) for the accepted gaps, its request naming each gap with its entry and `file:line`.
   - Its base is the tip's branch (base, integration branch, or the stack's top entry branch); it works in
     this checkout when step 2 fast-forwarded it, else in its own worktree cut from that branch.
   - A gap where the specification itself is wrong goes to the gate's spec flow. A *not landed* entry is no
     gap: say which pull request it waits on.
