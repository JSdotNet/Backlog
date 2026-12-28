---
name: test-evidence
description: "Run this repository's tests and report, per test, the devbook chapter it proves, the level it proves it at, and whether it passed — as evidence manifest items. Use when: a flow's Build & Test phase runs the suites, recording a new test's failing run first, building the trace from chapters to test results, 'which chapters do the tests prove'."
goal: "Run the tests and say per test which chapter it proves, at which level, and whether it passed: return one evidence manifest item per test result — kind test, or red-run for a new test's deliberate failing run, the chapter address as claim, the result file's path under the git worktree root, outcome passed, failed, or skipped — in the version 1 shape devbook's evidence-manifest.schema.json fixes, and name every tests link no result answered."
---

# Test Evidence

Run the suites and tie each result to the chapter that links it. **Edit this file** — the
runner, its result format, and where results land are yours; what comes back is fixed by the
wrapper's goal and the manifest shape in `.devbook/_tools/devbook-meta/evidence-manifest.schema.json`.

## Run

```bash
dotnet build Backlog.WithoutAppHeads.slnf
dotnet test --solution Backlog.WithoutAppHeads.slnf --no-build --results-directory .evidence/tests --report-trx
```

Build after every edit, before any `--no-build` test: it runs whatever was built last. Name no
configuration, here or in a single-project run: Debug is what `run-backlog` starts, so one build
serves both. CI builds Release.

One TRX file per test project lands under `.evidence/tests/`; the MAUI heads are left out, as
in `.github/workflows/nightly-tests.yml`. A build error is no result: say so and return no
items. For a new test's failing run — red first, before the code that makes it pass — run only
that test project, built first and filtered to the test, into `.evidence/red/<test>/`: a project's TRX file always
has the same name, so a folder shared by two tests keeps only the last run.

## Map

```bash
node tools/devbook/evidence-run.mjs --trx .evidence/tests --out .evidence/publish/<short-sha>
```

It reads every chapter's `tests` links from `build.mjs --print`, matches each `dotnet` selector
against each TRX result — equal to its fully qualified name, or a namespace or class prefix of it
followed by a dot — copies the TRX files to `tests/` and writes the items into the run's
`manifest.json`, one item per chapter, TRX file and outcome — a failure is never folded into a
pass — and, once the vendored manifest takes an item's `link`, one per link too. A link to a `[Journey]` class — the `e2e` entry devbook derives from a
`Proved by:` case — is not matched: the trace answers it with the journey's `journey` item, from
`journey-run`; the class's TRX result is a skip where the AppHost cannot start and, from the
Linux e2e job, the same walk the journey's `run.json` reports part by part. The links no result answered are printed, one per line; the level each claim is proved at
is its link's, which the trace reads from the chapter.

## Return

One manifest item per chapter, TRX file and outcome its matched results give, paths relative to
the run folder:

| Field | Value |
| --- | --- |
| `claim` | the chapter address that links the test, `<path>#<slug>` |
| `link` | the `tests` entry it answers, once the vendored manifest takes one; not on a `red-run` |
| `kind` | `test`; `red-run` for the failing run above |
| `path` | the TRX file the result is in |
| `outcome` | TRX `Passed` → `passed`, `Failed` or `Error` → `failed`, `NotExecuted` → `skipped` |

Beside the items, say per claim the level its link names — the chapter's `tests` entry, which the
trace reads too. Then list every `tests` link no
result answered — a link to a test that did not run or does not exist — one line each. Never
write a chapter, and never drop a failed result.
