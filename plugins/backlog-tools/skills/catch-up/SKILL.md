---
name: catch-up
description: Bring a long-running session's work level with its base branch — update the branch, find what landed on the base since the session last worked from it, and re-check every output the session produced against it, editing only what is now stale. Use when asked to "update the branch and see if the artifacts need further updates", catch up, or re-check this session's artifacts, import plan, pull request or branch after main moved on. Repository changes it makes go through the repository's gate.
---

# Catch up with the base branch

Open and shape the reply per `../../resources/skill-reply.md`.

The outputs are what this session made: its published artifacts, branch, pull requests, plans.
Edit only an output the base made stale; republish to its same URL.

## Workflow

1. **Place.** `git rev-parse --show-toplevel` and the branch. A folder that resolves to the main
   checkout (the worktree was removed) is read-only: no merge, no switch; compare at
   `origin/<base>`. A source file missing from the scratch directory is read back from its artifact.
2. **Update.** `git fetch origin`; the base is the pull request's base, else the default branch
   (`origin/HEAD`). Note `git merge-base HEAD origin/<base>` first: where the session last worked from.
   - In a worktree session, use the host's sync-with-base tool when it offers one; else
     `git rev-list --count origin/<base>..HEAD` of 0 → `git merge --ff-only`, otherwise `git merge`.
   - Never rebase, stash, reset or force-push. A conflict belongs to this update: resolve it, rebuild and
     test what it touched, commit; push only when the branch already had an upstream.
3. **What moved.** `git log --oneline <old-base>..origin/<base>` and `git diff --stat` over it.
   Read the changed decision records (`.devbook/architecture/adr/`), domain chapters (`.devbook/domain/`)
   and the code areas the outputs name; `gh pr list --state all --search "<area>"` for pull
   requests, open or merged, covering the same ground.
4. **Re-check each output** against the updated base:
   - **Artifact:** read it back by URL, edit only the stale parts, republish.
   - **Plan** (written with the `devbook` plugin's `plan-write`, or an older one): update the plan text, keeping every `id:` and the
     `+tag`, against the plan format as it is now (`../../resources/plan-extension.md`,
     `## The plan format`); check it and republish its review page to the same
     link per steps 5 and 6 of `skills/plan-write/SKILL.md` in that plugin's folder.
     When `get_plan_items` shows Backlog already holds the plan, offer to update it there with
     `import_plan`, and call it only on the person's yes, with the whole document: a step left out is
     archived (`../../resources/plan-extension.md`, `## What Import does with a plan`).
   - **Branch diff:** a semantic duplicate of, or contradiction with, what landed → fix it here.
   - **Pull request:** conflicts, checks (`gh pr checks`), and a description that no longer matches → rewrite it.
   Any other repository edit these need runs through the repository's code gate (its `flow-*`).
5. **Report.** One table: what moved on the base (commit or pull request), the output it touches, what
   changed or why nothing did. Then the base before and after, and anything left for the person.
