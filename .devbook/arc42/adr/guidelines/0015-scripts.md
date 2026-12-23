# ADR 0015: Scripts

```meta
related: [".devbook/arc42/adr/0062-repository-automation-stays-powershell-and-node.md", ".devbook/tech/tooling.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0015 (dated 2026-12-20,
`defaults/arc42/adr/0015-scripts.md`), imported 2026-12-23. Until then this was the **Scripts** rule of
[0001](0001-platform-and-build.md), which asked for C# alone.

## Decision

- Repository automation is a script in `scripts/`, one flat `verb-noun` file per task.
- **PowerShell 7** when it runs commands in order and passes their output on. It stops on the first
  error, also one from a native command.
- **A C# file-based app** when it parses data, calls an API, needs a package or has branches worth a test.
- A script takes parameters, returns a non-zero exit code on failure, and runs the same on a laptop and
  in CI. A longer workflow step calls a script.
- It holds no secret. A routine action on a running app is an AppHost command
  ([0003](0003-aspire-configuration-and-infrastructure.md)), not a script.

## How Backlog applies it

- The release, deploy and install steps are PowerShell scripts in `build/`, and the scripts that set up a
  developer machine are in `.tools/scripts/`. Each is named `verb-noun`.
- Resetting data and forgetting a phone pairing are AppHost commands.

## Deviations and gaps

- **Automation stays in `build/*.ps1` and `tools/**/*.mjs`**, with no `scripts/` folder at the root
  ([local ADR 0062](../0062-repository-automation-stays-powershell-and-node.md), still proposed). The
  devbook and MCP tooling is Node, a language the decision does not name.
