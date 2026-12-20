# Adopted Organization Guidelines

```meta
index: root
related: [".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/02-constraints.md#technical-constraints"]
```

The organization's architecture decisions that govern Backlog's .NET code, imported
from [`JSdotNet/app-defaults`](https://github.com/JSdotNet/app-defaults/tree/main/defaults/arc42/adr)
on **2026-12-20** and **authoritative here from that date**.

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
gap until a change closes it. Where a plan step closes it, the file names the step.

## Relationship to the local ADRs

```meta
```

What separates these records from their siblings is **authorship, not kind**:

- **`.devbook/arc42/adr/guidelines/`** (here) holds decisions Backlog **inherited**. They
  apply to more repositories than this one, and keep app-defaults' numbers.
- **`.devbook/arc42/adr/*.md`** holds decisions Backlog **took for itself**, in its own
  sequence. A local ADR may override an inherited one, and says so when it does. For
  example, `../0002-backlog-module-owns-the-entry-text-language.md` keeps a parser in a
  project that inherited ADR 0003 reserves for contracts.
- **`.devbook/arc42/09-architecture-decisions.md`** links to both and says which
  decision governs which part of the system.

The two sequences are independent. **Inherited ADR 0002** (Aspire, configuration and infrastructure) and
**local ADR 0002** (the entry text language) are different decisions, so always
say which set you mean. "Org ADR" and "app-defaults ADR" name the inherited set.

## Index

```meta
```

| # | Decision | Governs |
|---|---|---|
| [0001](0001-platform-and-build.md) | Platform and build | every .NET project, `Directory.Packages.props` |
| [0002](0002-aspire-configuration-and-infrastructure.md) | Aspire, configuration and infrastructure | `src/Aspire/`, every host, `infra/` |
| [0003](0003-solution-structure.md) | Solution structure | the `src/` and `tests/` layout, every module |
| [0004](0004-observability-and-resilience.md) | Observability and resilience | ServiceDefaults, every outbound call |
| [0005](0005-persistence-and-messaging.md) | Persistence and messaging | the SQLite and Cosmos stores, events |
| [0006](0006-application-layer.md) | Application layer | handlers, `JSdotNet.Results`, validation, time |
| [0007](0007-http-api.md) | HTTP API | the sync service |
| [0008](0008-security.md) | Security | the sync service, the MCP surface |
| [0009](0009-frontend.md) | Frontend | the MAUI heads, `Backlog.UI.Components` |
| [0010](0010-testing.md) | Testing | `tests/` |
| [0011](0011-setting-up-mcp.md) | Setting up MCP | the `backlog` server, the remote `/mcp` |
| [0012](0012-agents-in-applications.md) | Agents in applications | nothing yet: Backlog runs no agent |
| [0013](0013-agent-ready-repository.md) | Agent-ready repository | `AGENTS.md`, `.agents/`, `.mcp.json` |
| [0014](0014-generated-c4-model.md) | Generated C4 model | `.devbook/arc42/c4/` |
| [0015](0015-immutable-domain-layer.md) | Immutable domain layer, proposed upstream | one pilot aggregate |

## The earlier numbering

```meta
```

Until 2026-12-20 this folder held 16 records under an older numbering of the
organization. An old pull request or commit that cites one means:

| Old number | Now |
|---|---|
| 0001 .NET 10, 0002 Central Package Management | 0001 |
| 0003 Aspire, 0018 configuration | 0002 |
| 0005 modular monolith, 0009 feature slices | 0003 |
| 0010 OpenTelemetry, 0015 resilience | 0004 |
| 0014 persistence | 0005 |
| 0004 Result objects, 0006 CQRS | 0006 |
| 0007 Minimal APIs, 0017 Problem Details | 0007 |
| 0012 authentication, 0013 authorization | 0008 |
| 0011 styling variables | 0009 |

## What was deliberately not imported

```meta
```

| Not imported | Why |
|---|---|
| The rest of `defaults/arc42/`, such as the handler-pipeline building block | Detail behind a decision. Read it through the `jsdotnet-app-defaults` server when building to it. |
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
