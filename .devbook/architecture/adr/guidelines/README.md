# Adopted Organization Guidelines

```meta
index: root
related: [".devbook/architecture/09-architecture-decisions.md", ".devbook/architecture/02-constraints.md#technical-constraints"]
```

The organization's architecture decisions that govern Backlog's .NET code, imported
from [`JSdotNet/app-defaults`](https://github.com/JSdotNet/app-defaults/tree/main/defaults/arc42/adr)
on **2026-12-23** and **authoritative here from that date**.

An agent working in Backlog reads this folder. Nothing has to be fetched to know
what governs the code.

## What these documents are

```meta
```

Each file states one decision, **trimmed to its rules and grounded in what this
repository does**. Three sections:

| Section | What it holds |
|---|---|
| **Decision** | The rule, without its examples. |
| **How Backlog applies it** | Where the rule is implemented, named by file or project. |
| **Deviations and gaps** | Where Backlog differs on purpose, and what it does not follow yet. |

A **deviation** is kept on purpose, and a local ADR usually says why. A **gap** is a
gap until a change closes it.

## Relationship to the local ADRs

```meta
```

What separates these records from their siblings is **authorship, not kind**:

- **`.devbook/architecture/adr/guidelines/`** (here) holds decisions Backlog **inherited**. They
  apply to more repositories than this one, and keep app-defaults' numbers.
- **`.devbook/architecture/adr/*.md`** holds decisions Backlog **took for itself**, in its own
  sequence. A local ADR may override an inherited one, and says so when it does. For
  example, `../0096-entry-text-import-and-the-roadmap.md` keeps a parser in a
  project that inherited ADR 0004 reserves for contracts.
- **`.devbook/architecture/09-architecture-decisions.md`** links to both and says which
  decision governs which part of the system.

The two sequences are independent. **Inherited ADR 0004** (the solution structure) and
**local ADR 0085** (Backlog's own) are different decisions, so always
say which set you mean. "Org ADR" and "app-defaults ADR" name the inherited set.

## Index

```meta
```

| # | Decision | Governs |
|---|---|---|
| [0001](0001-platform-and-build.md) | Platform and build | every .NET project, the root build files |
| [0002](0002-package-management.md) | Package management | `Directory.Packages.props`, `nuget.config`, the lock files |
| [0003](0003-aspire-configuration-and-infrastructure.md) | Aspire, configuration and infrastructure | `src/Aspire/`, every host, `infra/` |
| [0004](0004-solution-structure.md) | Solution structure | the `src/` and `tests/` layout, every module |
| [0005](0005-persistence.md) | Persistence | the SQLite and Cosmos stores |
| [0005a](0005a-shared-transaction-across-modules.md) | Shared transaction across modules, proposed upstream | nothing yet |
| [0006](0006-domain-layer.md) | Domain layer | every module's `Domain/` folder |
| [0006a](0006a-immutable-domain-layer.md) | Immutable domain layer, proposed upstream | one aggregate, `Goal` |
| [0007](0007-application-layer.md) | Application layer | handlers, `JSdotNet.Results`, validation, time |
| [0008](0008-messaging.md) | Messaging | domain events, the outbox, change notices |
| [0009](0009-http-api.md) | HTTP API | the sync service |
| [0010](0010-frontend.md) | Frontend | the MAUI heads, `Backlog.UI.Components` |
| [0011](0011-security.md) | Security | the sync service, the MCP surface |
| [0012](0012-observability.md) | Observability | ServiceDefaults, every log line |
| [0013](0013-resilience.md) | Resilience, a draft upstream | every outbound call |
| [0014](0014-testing.md) | Testing | `tests/` |
| [0015](0015-scripts.md) | Scripts | `build/`, `tools/` |
| [0016](0016-setting-up-mcp.md) | Setting up MCP | the `backlog` server, the remote `/mcp` |
| [0017](0017-agents-in-applications.md) | Agents in applications, proposed upstream | nothing yet: Backlog runs no agent |
| [0018](0018-agent-ready-repository.md) | Agent-ready repository, withdrawn upstream and retired here | nothing |
| [0019](0019-generated-c4-model.md) | Generated C4 model | `.devbook/architecture/c4/` |

A letter behind a number, as in 0006a, marks a proposed alternative or addition to the record with that
number. It keeps upstream's name.

## The earlier numberings

```meta
```

app-defaults has renumbered its records twice. An old pull request or commit that cites an inherited
number means the numbering of its day.

**From 2026-12-20 to 2026-12-23:**

| Old number | Now |
|---|---|
| 0001 platform and build | 0001, with its package rules in 0002 and its scripts rule in 0015 |
| 0002 Aspire, configuration and infrastructure | 0003 |
| 0003 solution structure | 0004 |
| 0004 observability and resilience | 0012 and 0013 |
| 0005 persistence and messaging | 0005 and 0008 |
| 0006 application layer | 0007 |
| 0007 HTTP API | 0009 |
| 0008 security | 0011 |
| 0009 frontend | 0010 |
| 0010 testing | 0014 |
| 0011 setting up MCP | 0016 |
| 0012 agents in applications | 0017 |
| 0013 agent-ready repository | 0018 |
| 0014 generated C4 model | 0019 |
| 0015 immutable domain layer | 0006a |

**Before 2026-12-20**, when this folder held 16 records:

| Old number | Now |
|---|---|
| 0001 .NET 10 | 0001 |
| 0002 Central Package Management | 0002 |
| 0003 Aspire, 0018 configuration | 0003 |
| 0004 Result objects, 0006 CQRS | 0007 |
| 0005 modular monolith, 0009 feature slices | 0004 |
| 0007 Minimal APIs, 0017 Problem Details | 0009 |
| 0010 OpenTelemetry | 0012 |
| 0011 styling variables | 0010 |
| 0012 authentication, 0013 authorization | 0011 |
| 0014 persistence | 0005 |
| 0015 resilience | 0013 |

## What was deliberately not imported

```meta
```

| Not imported | Why |
|---|---|
| The rest of `defaults/arc42/`, such as the building blocks | Detail behind a decision. Read it through the `jsdotnet-app-defaults` server when building to it. |
| `defaults/design/`, `defaults/tech/` and `defaults/ai/` | `.devbook/design/`, `.devbook/tech/` and `.devbook/ai/` hold Backlog's own. |
| **Recommendations** of the earlier guidelines server, such as C# coding style, test conventions and validation strategy | Conventions rather than architecture decisions. They belong in `.agents/rules/`; technical debt record 0002 tracks what has no home yet. |

## Changing an inherited decision

```meta
```

These files are a **fork, not a mirror**: no job syncs them.

- To record that Backlog does something different, edit the *Deviations and gaps*
  section, or write a local ADR when the difference is a decision in its own right.
- To take over an upstream change, re-read the record in `JSdotNet/app-defaults` and
  update its copy here, with the import date. That is a deliberate act, through
  `flow-spec`.
