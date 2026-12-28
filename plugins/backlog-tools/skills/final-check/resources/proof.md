# Proof of the specs the work touched

Read by `final-check` between plan-check's CI and report steps, in a repository that adopted
`test-evidence`. It reads a run's results and starts none. Work at the landed tip, in a checkout with
nothing untracked outside `.evidence/`, since the check marks untracked files too: plan-check's
scratch worktree when this checkout has any. No pull request belongs to the work → no spec can be tied
to it: say so in one line and skip this file.

1. **Manifest.** The newest one CI published for the base, where the repository's `publish-evidence`
   procedure says (in Backlog, the `<short-sha>/` folder on `evidence/main`), copied to
   `.evidence/publish/<short-sha>/`. Use it only when its `commit` contains every merge commit
   plan-check's CI step asks of a covering run. While a closing pull request or a stack is open, none
   does. Never look for a feature's evidence branch: it is deleted when its pull request closes. None
   fits → no proof yet: skip the steps below.
2. **Base.** The commit just before the work: `git rev-parse <mergeCommit>^1` of its earliest merged
   pull request. Nothing merged, as in an open stack → `git merge-base <tip> origin/<base branch>`, with the
   branch the bottom pull request targets.
3. **Marks.** Delete `trace.json` and `trace.md` beside the manifest, since CI wrote them without a base,
   then `node .devbook/_tools/devbook-meta/build.mjs --check --results <manifest> --base <base>`. No new
   `trace.json` → report the failure, never an empty table; a non-zero exit with one only means flags.
   Read from it the rows with a `change` (`added`, `changed`, `test`) and the `removed` list; never work
   the marks out from the diff.
4. **The work's rows.** Unrelated work that landed since the base is marked too. Keep a row when one of
   the work's pull requests changed its chapter's file or, for a `test` row, the file that defines a
   test it links; the last of those to land, or the highest in an open stack, is its
   carrier. Keep a `removed` chapter when one of them changed its file. Drop the rest.
5. **Journeys.** The ones the kept rows' `#### Scenario:` cases name on their `Proved by:` lines. CI may
   carry an older run forward: one whose `run.json` is missing, or whose `ranAt` is before the work's
   last merge (nothing merged → the tip's commit), is not proved at the tip, whatever its row says.
6. **Moved.** Compare each kept spec with what the artifacts and the plan say of it. A difference is no
   gap, since specs may be adjusted during a change: note what moved.

## In the report

One table: spec (its chapter address), carrier, `added` or `changed` (`test changed` for a `test` row),
result, flags. A spec is a gap when its result is not `passed`, no result included, or it carries a flag
of severity `error`. Under it: the journeys not proved, the `removed` chapters, which owe no
proof and are never a gap, and one line per spec that moved. With no manifest, one line instead: the
specs are not traced yet, and a local run would do it.

## The local run

Plan-check's offer to run the suite also stands when no manifest fits or a journey is not proved. Only
on a yes: run it at the tip through the `test-evidence` procedure, so it leaves a manifest. Walk the
journeys through `devbook:scenario-run`, then map the manifest again with them (in Backlog, the Map
command with `--journeys`). A journey that cannot run stays as it was. Repeat steps 2 to 6 on that
manifest and report the specs again. Keep the scratch worktree until then.
