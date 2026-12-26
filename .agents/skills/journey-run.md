---
name: journey-run
description: "Walk this repository's journeys through its e2e suite and record, per journey, each part's outcome and each screenshot label's PNG in run.json beside its scenarios file — and return them as evidence manifest items. Use when: devbook:scenario-run runs journeys, proving a journey, refreshing a stale run or missing screenshots, 'run the journeys'."
goal: "Walk each journey and record its parts, outcomes and shots: for every journey the run covered whole, write run.json version 3 — exactly as .devbook/_tools/scenarios/README.md under The run fixes it — and one PNG per shot: label into the journey's run folder beside its scenarios file, writing nothing for a filtered run or one that executed none of its parts; and return one evidence manifest item of kind journey per run.json written and one of kind screenshot per PNG it took, each claiming the journey's address, in the version 1 shape devbook's evidence-manifest.schema.json fixes."
---

# Journey Run

Walk the journeys and write what each part did. **Edit this file** — the suite, its runner, and
how a spec is found are yours; what `run.json` holds and what comes back are fixed by the
wrapper's goal, `.devbook/_tools/scenarios/README.md`, and
`.devbook/_tools/devbook-meta/evidence-manifest.schema.json`.

## Run

A journey's spec is an xUnit class on Microsoft.Playwright,
`tests/Backlog.EndToEndTests/Journeys/<Name>Journey.cs`, marked
`[Journey("<scenarios file>#<journey>", "<signature>")]` with a `Shot("<label>")` at each label.
The `Journey` suffix names the spec kind, as `Tests` does — an exception to `naming.md`'s
no-redundant-suffix rule. The specs are the classes whose attribute names a journey asked for —
every such class when all were asked for. Each needs Docker and runs the AppHost through Aspire,
as `tests/Backlog.EndToEndTests/README.md` says:

```powershell
dotnet build tests\Backlog.EndToEndTests
$env:BACKLOG_E2E='1'; dotnet test --project tests\Backlog.EndToEndTests --no-build -- --filter-class Backlog.EndToEndTests.Journeys.<Class>
```

One `[Fact]` per journey walks every part in order; a part it never reached is `not-run`, and
`journey-run.mjs` writes nothing when no part ran. That is devbook's contract: the `[Fact]`
schedules every part, so no method filter can split a journey. The class writes
`.qa-workspace/e2e/journeys/<journey>/result.json` and runs `node tools/devbook/journey-run.mjs`
on it, which writes `run.json` and the PNGs beside the scenarios file through devbook's
`writeRun`. It refuses a class whose signature is not the journey's current one; bring the class
to the journey. Each journey runs under its own `profile`; leave `SCENARIO_PROFILE` unset unless
the caller asked for one profile across every journey.

## Return

Read each `<scenarios file without .md>/<journey>/run.json` the run wrote. One manifest item per
journey and per PNG, paths relative to the worktree root; `evidence-run.mjs --journeys` rewrites
them relative to the manifest, `journeys/<path>`:

| Item | `claim` | `kind` | `path` | `outcome` |
| --- | --- | --- | --- | --- |
| The run | the journey's address, `<scenarios file>#<journey>` | `journey` | its `run.json` | `failed` when a part failed, `skipped` when none failed and one is `not-run`, else `passed` |
| A label this run took | the same | `screenshot` | the label's PNG | `captured` |
| A failed part's `failureShot` | the same | `screenshot` | `fail.<part>.png` | `failed` |

A label whose shot carries an earlier `ranAt` than the run's was not taken this time: leave it
out. Name every journey asked for that has no `run.json` from this run, one line each. Never
edit a journey, a spec, a `run.json`, or a PNG by hand.
