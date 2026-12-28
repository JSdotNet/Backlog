---
name: run-plan-item-outstanding
description: The evidence run-plan-item gathers, in order, to decide whether a pasted entry and its prerequisites already landed.
---

# Is it still outstanding?

Never assume it is. Gather evidence in this order and stop at the first conclusive answer:

1. This session already ran this `(tag, id)`: report that and stop.
2. With the connector: `read_item` for the entry's status. `done`/`archived` is done.
   `in-progress` means look for its pull request:
   - `gh pr list --state merged --search "<id>" --json number,baseRefName`, keeping one merged
     into the default branch or a plan integration branch (`../../close-merged/SKILL.md`) that
     `find_item` (`externalId` the number, `repoId` the repository) resolves to this very entry —
     a sibling's pull request names the same tag.
   - One found is the entry done: `transition` it to Done and stop. None: go on to the partial
     work below.
3. Without the connector: `git fetch`, then search commits, branches and pull requests (open and
   merged) for the id and the tag; a session named for the plan usually left one behind.
4. Derive done-criteria from the instructions and check the working tree for them: the files,
   behaviour or text the item asks for.

## Prerequisites

An `after:` read off a stored step is a backlog id: `read_item` answers its status. Look for the same
evidence for every `after:` id; one missing → warn and ask whether to proceed,
never silently build on a step that has not landed. Without the
connector, an `after:` id naming a `task` or `test` the user does leaves no trace in the
repository: ask whether it is done.
