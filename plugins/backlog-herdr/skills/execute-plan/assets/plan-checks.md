# Sources and resume

What `execute-plan` checks before it dispatches: whether each entry can reach what it is told to
read, and what an earlier run left.

## Sources

After `git fetch origin`, check every entry not done: each `Read first:` reference (the plan
format's `## Read first`), each `devbook:` token and each Devbook reference `read_item` lists.

| Reference | Check |
| --- | --- |
| `#brain:<path>[#anchor]`, a note in the person's Brain | `devbook_read_chapter`, `repository` `#brain`, per `backlog-tools/skills/run-plan-item/resources/brain-notes.md`; never in a repository |
| A path in this checkout's repository | `git show <start>:<path>`, `<start>` the `origin/` ref the entry starts from per `landing-modes.md`; its `#anchor` the slug of a `#` heading in that file |
| A path in another repository | `gh api repos/<owner/name>/contents/<path>`, `owner/name` from the reference or the entry's single `repo:` |
| A claude.ai artifact | The host's artifact tool |
| Any other URL | A fetch |

- A path missing while the entry still has a not-done `after:` ancestor is *pending*: that work
  may write it.
- The graph shows, per entry, every reference that failed and why.
- A Brain note that cannot be read never holds its entry, whatever the cause: the graph shows it
  with the reason and the entry starts. `run-plan-item` then names the note too and goes on, stopping
  only when the step needs it.
- Hold every entry that names any other failed reference, without asking: `set_blocked` plus a
  `comment` `source not reachable: <reference>`. Without the server, skip those entries this run and
  say so.
- Every later run re-checks the entries held this way and unblocks those whose sources now
  resolve, or that only a Brain note held.

## Resume

Before dispatching, act on what an earlier run left:

- First check whether `<integration>` is retired, per **Retired** in `landing-modes.md`, and move the
  unmerged entries cut from it.
- An entry merged into `<integration>` or `<base>` since, or a closing pull request merged into
  `<base>` → `transition` its entries to Done; the sign-off too, once every closing
  pull request has merged and each of its `after:` entries is on `<base>`; Done is
  enough for an entry with no merged pull request in this repository.
- Then restack, merge what is settled, do the integration branch's **Upkeep**, re-check blocked
  entries, resume an entry's earlier session rather than start a second, and tear down a manual entry's app once it is Done — all
  per `landing-modes.md`.
