# ADR 0103: Dev PCs is a second app in this repository

```meta
date: 2026-12-25
related: [".devbook/domain/dev-pc-management/context.md", ".devbook/domain/dev-pc-management/features.md", ".devbook/domain/dev-pc-management/requirements.md#requirement-backlogs-header-links-to-dev-pcs", ".devbook/arc42/07-deployment-view.md#release", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/arc42/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/arc42/adr/0062-repository-automation-stays-powershell-and-node.md"]
c4-touches: [backlog.devPcs.devPc, backlog.desktop.shell]
```

Dev PC Management leaves the Backlog desktop app and becomes **Dev PCs**, a second .NET MAUI
Blazor app in this repository with its own package, settings, MCP server and installer. It sets
up a whole PC from one tool list kept in this repository under `.tools/`, and keeps it up to
date. Backlog keeps the machine list and its own MCP registration, and each app opens the
other through a link and nothing else.

## Status

```meta
```

Accepted, 2026-12-23. The person agreed every point on 20 December 2026 in the Dev PCs app
specification. Built by the entries of the plan `+dev-pcs-app` on `plan/dev-pcs-app`; each later
entry implements one section below and cites it.

A **local** decision, numbered in the local sequence. Every bare ADR number below means the
local one.

## Context

```meta
```

**Two tools do the same job from two lists.** Backlog's tools pane checks, installs and updates
the plugins, marketplaces, MCP servers and applications its catalog names. The person maintains
a PowerShell script of about 2,600 lines in the Brain that does the same for the AI tools, from
another `ai-tools.json`. The installed app reads a third copy, last changed on 1 September.

**Neither sets up a new PC.** Of the 41 steps the person's guide, scripts and tool lists hold,
12 have a catalog row today. The pane cannot run steps in an order that waits for an earlier
step, run a step as administrator, or continue after a restart, so a fresh PC still needs the
guide beside the app.

**The pane needs no Backlog.** It reads only its own service and two optional ones. Its ties to
the rest of the app are the Machine and machine list, which Insights reads and session records
fill; the address of Backlog's own MCP server; the `backlog` catalog row and the question hooks
(ADR 0094 §10); and `ITaskStore`, used only to find the storage folder.

## Decision

```meta
```

### 1. A second app head, the modules unchanged

```meta
```

The app is called **Dev PCs**, with the package name `JSdotNet.DevPcs`. It is a .NET MAUI Blazor
app head, `src/App/Backlog.DevPcs/`, with a harness, `src/Harness/Backlog.DevPcs.WebHarness/`,
that shows the same screens in a browser and installs nothing. The modules stay in
`src/Modules/DevPc/` under their current names until the app moves to its own repository.

### 2. Version 1 sets up the whole PC

```meta
```

- **Order.** Each row of the list names the rows it needs, and a run follows that order. A failed
  step holds back only the steps that need it.
- **Administrator.** Each administrator step runs as a separate elevated process that writes its
  output to a file the app reads back. The app itself never runs as administrator.
- **Restart.** When a step needs a restart, the app saves its place and continues the run after
  sign-in.

### 3. A step may run a script

```meta
```

A step may run a PowerShell script. The app runs only scripts from the list's scripts folder
that the list names. It shows a script before its first run, and again after its content
changed. Each script asks nothing, can run again without harm, and ends with one of three
results: done, failed or restart needed. Each step can carry a check command that tells whether
it is already done.

### 4. One tool list in this repository

```meta
```

One tool list, with its scripts and the setup guide, lives in this repository under `.tools/`.

- **Read.** By default the app reads them from the `main` branch on GitHub. The repository is
  public, so no sign-in is needed. The app keeps the last copy it read and opens with it offline.
- **Edit.** A setting can point the app at a local checkout instead. Only a list read from a
  checkout can be edited, and the change is committed like any other.
- **Never in it.** A secret, an employer's plugin or link, or a person's account folders. The
  herdr account folders are a setting on each PC.

This replaces the specification's first choice, the Brain folder.

### 5. Settings on the PC, no machine identity

```meta
```

The settings live in `%LOCALAPPDATA%\DevPCs\settings.json`: where the list comes from and the
pane's preferences. The per-PC choices and the last run sit beside it. The app needs no machine
identity and opens neither Backlog's database nor Backlog's folders.

### 6. Its own MCP server

```meta
```

Dev PCs runs its own local MCP server while it is open, built as Backlog's is (ADR 0093 §1), on its
own port and without Backlog. AI sessions can list the entries per kind and per host, read the
PC's status and a step's output, and add, change or remove a list entry under the rules the
screens follow. Starting an install, an update or a setup step stays a click in the app. Dev PCs
registers this server with Claude from its own settings.

### 7. Disk space, after the setup run

```meta
```

Disk space is a separate feature of the app, built after the setup run works, and never a step
of it.

- **What.** Worktrees first, then Docker's stopped containers, untagged images and build cache;
  never a volume. Other caches are later work.
- **When.** It checks each drive on start and every hour while the app is open, and warns below
  15% free per drive. The limit is a first guess and can be changed in settings.
- **Never.** It deletes nothing by itself, and never offers a worktree in use: one where a file
  in it, or a Claude or Copilot session log for that folder, changed in the last 24 hours.

### 8. Released with Backlog, linked and nothing more

```meta
```

Dev PCs releases together with Backlog in `release-all.yml`, with its own MSIX identity and its
own `DevPCs.appinstaller`, until it moves to its own repository. Each app opens the
other through one link that carries nothing more: Backlog opens `devpcs://open`, and Dev PCs opens
`backlog://open` (ADR 0098 §10). Dev PCs reads whether Backlog is installed from Windows, which
knows the app registered for that link. There is no other connection between the two.

### 9. What stays in Backlog

```meta
```

The machine list, Backlog's own MCP registration and the header's link to Dev PCs stay in
Backlog. Backlog has no tools pane, and no setting for one.

The condition for the pane to leave was one PC set up and updated once with Dev PCs. The person
skipped that trial on 24 December 2026 and chose to remove the pane without it, so the condition
is not shown.

### 10. Left out

```meta
```

Wake-on-LAN, remote desktop and remote updates are left out. They need more than an app on one
PC.

## Amends

```meta
```

This record amends:

- **ADR 0085 §3.** The Machine and the machine list move to the Sessions module. Insights reads
  them from there. Dev PCs owns no Machine.
- **ADR 0094 §10.** Backlog writes its question hooks and its `backlog` server registration from
  its own Settings, not from a Dev PC catalog row. The list holds no `backlog` row.

## Why

```meta
```

- **The pane already splits off.** Its service and screens depend on no other Backlog module once
  the four ties in *Context* move, so a second head reuses the pane, its tests and the shared UI
  components (ADR 0085 §5).
- **A new PC must not need Backlog.** Backlog is one of the things a new PC installs; the tool
  that sets the PC up cannot depend on it, its store or its machine identity.
- **One list, reviewed.** In the repository every change to the list is a pull request, and a new
  PC reads it without a OneDrive sign-in. The repository is public, so the private parts stay
  out by rule.
- **The scripts already do the job.** Running a script as a step reuses them; the app adds the
  order, the elevation, the restart and the result.
- **Least privilege.** Only the step that needs administrator rights gets them.
- **One release.** One more build job beside desktop and mobile, under the same number, costs
  less than a second pipeline while both live here.

## Rejected

```meta
```

- **A command-line tool.** It starts sooner on a new PC, but loses the existing pane and its
  tests.
- **Its own repository now.** The shared UI code would first have to become packages. The move
  stays possible later, per *Consequences*.
- **Rewriting every script in C#.** More work, and the scripts already do the job. A step runs a
  winget or plugin row where the app has one, and a small script from `.tools/scripts/`
  otherwise.
- **The whole app as administrator.** Every install would then run with more rights than it
  needs.
- **A fixed list of phases.** Simpler, but one failure stops everything after it.
- **A shared settings folder with Backlog.** It ties the two apps together again and blocks the
  later move.
- **Testing real installs in CI.** Slow, and a runner differs from a real PC. The module tests
  stay, and the harness installs nothing.
- **The tool list in the Brain folder.** The specification's first choice: a change there gets
  no pull request, and a new PC needs a OneDrive sign-in to read it.

## Consequences

```meta
```

- **A blocked Backlog release blocks Dev PCs,** and the other way round, while they share
  `release-all.yml`.
- **Only the tests show that Dev PCs works.** The trial on a real PC was skipped (§9), and
  Backlog has no pane to fall back on.
- **The package name is fixed.** `JSdotNet.DevPcs` cannot change later without a reinstall.
- **Moving to its own repository needs:** Dev PC modules that reference no other Backlog module,
  kept by an architecture test; `Backlog.UI.Components` and the kernel types it uses as
  packages, or replaced; the same package name and signing certificate; and the last release
  here pointing its installer file at the new address, which is assumed and not yet tested.
- **Backlog's own registration must reach the herdr accounts.** Settings › MCP server lists the
  account folders on this PC and writes the registration into each.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-25 | §8: Dev PCs opens Backlog through `backlog://open`, beside the `devpcs://` link the other way. | The agreed Settings screen has Open Backlog (plan `+dev-pcs-app`). Backlog's package name would tie Dev PCs to it, and a `backlog://window/…` link opens an extra window. |
| 2026-12-24 | §9: Backlog's tools pane and its System tools switch are removed; the header link to Dev PCs stays. The consequence that the domain chapters describe more than is built goes. | The person skipped the PC trial §9 asked for and chose to go on with the removal (plan `+dev-pcs-app`), so the trial is not shown. The setup run, scripts, MCP server and disk space are built. |
| 2026-12-24 | §9: Backlog's tools pane is off by default for one release before it leaves; the System tools switch turns it back on, and the header link to Dev PCs stays. | The person started this step without the PC trial (plan `+dev-pcs-app`), so §9's condition for the pane to leave is not yet shown. |
| 2026-12-23 | Accepted as it stands, with its amendments of ADR 0085 §3, ADR 0093 §3 and ADR 0094 §10. | The person agreed every point in the specification, and confirmed the record on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806). |
| 2026-12-23 | References only: ADRs 0012, 0041, 0067 and 0073 are merged into 0093, 0094 and 0085. No decision changes. | Plan `backlog-solution-refactor`. |
| 2026-12-22 | §7 widened: disk space shows Docker's usage beside the worktrees and cleans up stopped containers, untagged images and build cache the person confirmed, never a volume; each Docker call has a deadline, and the harness simulates Docker (§1). | The person, testing the harness, asked that disk space cover Docker (plan `+dev-pcs-app`). |
| 2026-12-21 | Built: the four ties in *Context* are cut. The Machine and the machine list are in Sessions (§9), Backlog registers its MCP server and question hooks from its own Settings, and the Dev PC adapters read a catalog path instead of `ITaskStore`. The pane's preferences are in `DevPCs\settings.json` (§5). The app itself is not built. | Plan `dev-pcs-app`, entry `cut-ties`: the modules must reference no other Backlog module before a second head can reuse them. |
| 2026-12-20 | Proposed: Dev PCs becomes a second app in this repository, sets up the whole PC from one list in `.tools/`, runs its own MCP server, adds disk space later, and releases with Backlog; the Machine moves to Sessions; amends 0085 §3 and 0094 §10. | The Dev PCs app specification the person agreed on 20 December 2026 (plan `+dev-pcs-app`, entry `record-decision`). |
