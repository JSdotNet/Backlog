# TDR 0028: The C4 container level has no CI drift check

```meta
date: 2026-12-24
related: [".devbook/arc42/adr/guidelines/0019-generated-c4-model.md", ".devbook/arc42/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

```meta
```

**Identified** — 2026-12-24. The person accepted the debt the same day, so Option A stands.

## The debt

```meta
```

No pull request check compares `.devbook/arc42/c4/generated/containers.dsl` with the AppHost it
is generated from:

| C4 level | Kept current by |
| --- | --- |
| 2 Containers | `devbook:c4-update`, in the Sunday devbook review |
| 3 Components | The `c4` job of `.github/workflows/devbook-metadata.yml`, with `--check` |
| 4 Code | The same job, with `--check` |

This is a cost of following [ADR 0019](../adr/guidelines/0019-generated-c4-model.md#decision),
not a deviation from it: that decision keeps level 2 out of CI because it starts the AppHost.

The generator, `JSdotNet.Generators.C4` 1.0.22, reads containers only from a running AppHost, or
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
  container view on `main` is then wrong until the weekly run lands its pull request.
- The check would not catch every gap. The measured run named three resources without a mapping
  and still called the file current. [ADR 0019](../adr/guidelines/0019-generated-c4-model.md#deviations-and-gaps)
  lists them.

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
