# TDR 0028: The C4 container level has no CI drift check

```meta
date: 2026-12-24
related: [".devbook/architecture/adr/guidelines/0019-generated-c4-model.md", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

```meta
```

**Identified** — 2026-12-24. The person accepted the debt the same day, so Option A stands.

## Background

```meta
```

Backlog's architecture model has four C4 levels. A person writes the system context, and
`JSdotNet.Generators.C4` generates the other three from the code. The generated files are committed,
so a change to the code can leave them behind. That gap is drift.

The container level shows what runs or stores data on its own: the desktop app, the mobile app,
the sync service, its database. The generator takes these from the resources the Aspire AppHost
starts. `aspire-map.json` says which container each resource belongs to.

With `--check`, the generator writes nothing. It generates the level again, compares the result
with the committed file, and fails when they differ. How it gets its input decides whether that
is cheap enough for every pull request:

| Level | Input | What the check needs |
| --- | --- | --- |
| Containers | The AppHost's resources and references | An AppHost that starts, and the Aspire CLI |
| Components | The `.csproj` files | Nothing is built |
| Code | The domain types | A restored solution |

## The debt

```meta
```

No pull request check compares `.devbook/architecture/c4/generated/containers.dsl` with the AppHost it
is generated from:

| C4 level | Kept current by |
| --- | --- |
| 2 Containers | `devbook:c4-update`, in the Sunday devbook review |
| 3 Components | The `c4` job of `.github/workflows/devbook-metadata.yml`, with `--check` |
| 4 Code | The same job, with `--check` |

This is a cost of following [ADR 0019](../adr/guidelines/0019-generated-c4-model.md#decision),
not a deviation from it: that decision keeps level 2 out of CI because it starts the AppHost.

Version 1.0.22 of the generator reads containers only from a running AppHost, or
from a file that `aspire describe --format mermaid` wrote. On 2026-12-24, at `790fb663d`, this
check took 34 seconds on a development machine and reported the file current:

```powershell
dotnet dnx JSdotNet.Generators.C4@1.0.22 --yes -- containers --apphost src/Aspire/Backlog.Aspire.AppHost/Backlog.Aspire.AppHost.csproj --root . --check
```

It has not been tried on a GitHub runner.

## Impact

```meta
```

- A pull request can change the AppHost's resources and merge with a stale `containers.dsl`. The
  container view on `main` is then wrong until the weekly run lands its pull request. For example,
  a pull request that adds a message broker to the AppHost and to `aspire-map.json` passes CI,
  although the diagram does not show the broker.
- A person or an agent that reads the model in that time plans from a wrong picture. Backlog's
  own Devbook view draws the model from the same file, so it shows the same mistake.
- The check would not catch every gap. The measured run named three resources without a mapping
  and still called the file current. [ADR 0019](../adr/guidelines/0019-generated-c4-model.md#deviations-and-gaps)
  lists them.

## Why it is accepted

```meta
```

The severity is **low**. The drift misleads a reader but stops no build or release, and the weekly run
repairs it without anyone having to notice it. Starting the AppHost on every triggering pull request costs
more than that is worth today.

Look at it again when a stale container view misleads someone, or when CI starts the AppHost on
pull requests for another reason. Option B then costs little extra.

## Remediation options

```meta
```

### Option A — Keep the weekly refresh

```meta
```

This is the current state.

- *Pro:* no CI cost.
- *Con:* drift stands for up to about a week, and longer if the review does not run.

### Option B — Check the container level in the `c4` job

```meta
```

The job runs the command above, with `--apphost`.

- *Pro:* a stale file fails the pull request that caused it.
- *Con:* the runner needs the Aspire CLI, and every triggering pull request starts the AppHost.
  Neither is proven on `windows-latest`.
- *Con:* ADR 0019 has to change first.

### Option C — Check against a saved `aspire describe` output

```meta
```

The job passes the saved file with `--describe`.

- *Pro:* the check itself starts no AppHost.
- *Con:* it only moves the problem, unless something produces that file fresh.

## Measurable outcome

```meta
```

Resolved when a pull request that changes the AppHost's resources and leaves `containers.dsl`
stale fails, or shows the drift, before it merges.
