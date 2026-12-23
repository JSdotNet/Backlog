---
name: close-merged
description: Move the Backlog entries whose pull request has merged — into the default branch or a plan integration branch — to Done. Use when asked to close, finish, tidy or sync the merged items, when entries still read In progress after their pull request merged, or right after merging a pull request linked to a Backlog entry. Resolves each merged pull request to its entry through the backlog MCP server and transitions it; changes nothing in the repository.
---

# Close the entries whose pull request merged

Open and shape the reply per `../../resources/skill-reply.md`.

An entry is done when its pull request merges into the default branch or its plan's integration
branch: one starting `plan/`, or matching `integrationBranch` in `.devbook/backlog-tools.json` with
each `{…}` a wildcard (`../../resources/repository-conventions.md`). This skill catches the merges
`run-plan-item` and `execute-plan` did not see. It only transitions: no sub-item, entry text,
`link_change`, push, merge or GitHub close.

## Workflow

1. **Place.** `owner/name` off the git remote and the default branch (`gh repo view --json defaultBranchRef`).
   No `backlog` MCP server in the live tool list → say so, stop.
2. **Open entries.** `list_entries` for the repository, `status: ["in_progress", "ready"]`; keep the `prompt`
   entries in either status. A `task` or `test` is the person's to tick (the plan's sign-off is moved by `execute-plan`'s
   Resume). None → say so, stop. The search bound is the oldest `in_progress` `startedOn`, else 30 days back.
3. **Merged pull requests.** `gh pr list --state merged --search "merged:>=<bound>" --limit 500 --json number,title,mergedAt,url,baseRefName`.
   - Keep those whose `baseRefName` is the default branch, an integration branch, or a base the user named.
   - One merged into a stacked parent's branch finishes nothing until restacked and merged into the default branch.
   - 500 back → say the oldest may be cut off. The user named pull requests → take only those.
4. **Resolve.** `find_item` with `externalId` the bare number and `repoId` the `owner/name`. Not found → skip.
   Two matches → *needs a person*, pick neither.
5. **Move.** An entry step 2 kept → `transition` to `done`. A refused move comes back with the legal ones:
   report it, take none of them.
6. **Report.** A table: entry title, pull request, branch merged into, from → to. Then every refused move and
   every *needs a person* row.
