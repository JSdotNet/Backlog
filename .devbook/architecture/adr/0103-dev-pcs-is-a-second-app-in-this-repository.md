# ADR 0103: Dev PCs is one window in Backlog

```meta
date: 2026-12-28
related: [".devbook/domain/dev-pc-management/context.md", ".devbook/domain/dev-pc-management/features.md", ".devbook/domain/dev-pc-management/requirements.md#requirement-backlogs-header-links-to-dev-pcs", ".devbook/design/interaction-guidelines.md#shell-header", ".devbook/architecture/06-runtime-view.md#main-window-close-hide-and-quit", ".devbook/architecture/07-deployment-view.md#release", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/architecture/adr/0062-repository-automation-stays-powershell-and-node.md"]
c4-touches: [backlog.devPcs.devPc, backlog.desktop.devPc, backlog.desktop.shell, backlog.desktop.mcp]
```

**Dev PCs** is one window in Backlog. It sets up a whole PC from one tool list kept in this
repository under `.tools/`, and keeps the PC up to date. Its modules stay apart: they depend on no
other Backlog module.

## Status

```meta
```

Accepted, 2026-12-23, and built by the plan `+dev-pcs-app` as a second app. Not yet built is the
decision of 2026-12-28: one window in Backlog (§1, §2 and §5 to §9). Today Dev PCs is the app
`JSdotNet.DevPcs`, with its own package, harness, installer file, release job and MCP server.
Backlog's header links to it, and it checks the disks on start and every hour while it is open.

A **local** decision, numbered in the local sequence. Every bare ADR number below means the
local one.

## Context

```meta
```

**One list replaced two.** Before Dev PCs, Backlog's tools pane and a PowerShell script each kept a
PC's tools up to date, from a list of their own. Neither could set up a new PC: run steps in order,
run one as administrator, or continue after a restart.

**The first answer was a second app.** Its modules need no other part of Backlog, so they moved to
an app of their own. That app has its own package, installer file, release job, updater and MCP
server, and the two apps open each other through links.

## Decision

```meta
```

### 1. One window in Backlog, the modules unchanged

```meta
```

Dev PCs is one surface of Backlog, `dev-pcs`, and opens only in one window
([ADR 0098 §6](0098-the-desktop-shell-stack-view-switch-and-windows.md#6-any-surface-pops-out-as-often-as-asked)).
The window has no repository chips, and its key `page` names the page it opens on. A button in the
[shell header](../../design/interaction-guidelines.md#shell-header) opens it.

- **Never on the web.** The window is drawn in process. The listener refuses its page, and
  `open_window` refuses `target: web` (ADR 0098 §10), so no AI session gets a page with install
  buttons.
- **In the harness.** Backlog's web harness shows the window over simulations and installs nothing.
- **The modules** stay in `src/Modules/DevPc/` under their current names. They depend on no other
  Backlog module, and an architecture test holds that.

### 2. Version 1 sets up the whole PC

```meta
```

- **Backlog first.** The setup guide starts with installing Backlog, which needs no sign-in to open.
- **Order.** Each row of the list names the rows it needs, and a run follows that order. A failed
  step holds back only the steps that need it.
- **Administrator.** Each administrator step runs as a separate elevated process that writes its
  output to a file Dev PCs reads back. Backlog itself never runs as administrator.
- **Restart.** When a step needs a restart, Dev PCs saves its place and continues the run after
  sign-in. Backlog's package turns registry write virtualization off, so Windows reads the entry
  that opens the run again.

### 3. A step may run a script

```meta
```

A step may run a PowerShell script. Dev PCs runs only scripts from the list's scripts folder
that the list names. It shows a script before its first run, and again after its content
changed. Each script asks nothing, can run again without harm, and ends with one of three
results: done, failed or restart needed. Each step can carry a check command that tells whether
it is already done.

### 4. One tool list in this repository

```meta
```

One tool list, with its scripts and the setup guide, lives in this repository under `.tools/`.

- **Read.** By default Dev PCs reads them from the `main` branch on GitHub. The repository is
  public, so no sign-in is needed. Dev PCs keeps the last copy it read and opens with it offline.
- **Edit.** A setting can point Dev PCs at a local checkout instead. Only a list read from a
  checkout can be edited, and the change is committed like any other.
- **Never in it.** A secret, an employer's plugin or link, or a person's account folders. The
  herdr account folders are a setting on each PC.

This replaces the specification's first choice, the Brain folder.

### 5. Settings on the PC, no machine identity

```meta
```

The settings live in `%LOCALAPPDATA%\DevPCs\settings.json`: where the list comes from and the
window's preferences. The per-PC choices and the last run sit beside it. The modules need no machine
identity and open neither Backlog's database nor Backlog's folders.

### 6. Its tools on Backlog's MCP server

```meta
```

Dev PCs publishes six tools as one group on Backlog's MCP server. It has no server, port or
registration of its own.

| Scope | Tools |
| --- | --- |
| `devpcs:read` | `devpcs_list_entries`, `devpcs_read_status`, `devpcs_read_step_output` |
| `devpcs:write` | `devpcs_add_entry`, `devpcs_change_entry`, `devpcs_remove_entry` |

A change follows the rules the screens follow. No tool starts an install, an update or a setup step:
that stays a click in the window.
[ADR 0093 §11](0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#11-scopes-decide-who-may-call-a-tool-that-is-switched-on)
says who holds each scope.

### 7. Disk space, after the setup run

```meta
```

Disk space is a separate feature of Dev PCs, built after the setup run works, and never a step
of it.

- **What.** Worktrees first, then Docker's stopped containers, untagged images and build cache;
  never a volume. Other caches are later work.
- **When.** It checks each drive when the window opens and every hour while it is open, and warns
  below 15% free per drive. Nothing is checked while the window is closed. The limit is a first guess
  and can be changed in settings.
- **Never.** It deletes nothing by itself, and never offers a worktree in use: one where a file
  in it, or a Claude or Copilot session log for that folder, changed in the last 24 hours.

### 8. The second app is retired

```meta
```

The app `JSdotNet.DevPcs` gets no last release, because it is installed only on the person's own PCs.

- **While it is installed,** Backlog's Dev PCs window is read-only: installs, updates, setup and
  changes to settings or the list wait. The window says why and offers to uninstall the app.
- **After a trial on one PC,** these go: the app, its package, its harness, `DevPCs.appinstaller`, its
  job in `release-all.yml`, the `devpcs://` link and its MCP server.

### 9. What stays in Backlog

```meta
```

The machine list and Backlog's own MCP registration are Backlog's, not the Dev PC modules'. Backlog
has no other tools pane, and no setting for one.

The condition for the old tools pane to leave was one PC set up and updated once with Dev PCs. The
person skipped that trial on 24 December 2026 and chose to remove the pane without it, so the
condition is not shown.

### 10. Left out

```meta
```

Wake-on-LAN, remote desktop and remote updates are left out. They need more than an app on one
PC.

## Amends

```meta
```

This record amends:

- **ADR 0085 §3 and §6.** The Machine and the machine list are the Sessions module's, and Insights
  reads them from there. Dev PCs owns no Machine. Its six tools join Backlog's server.
- **ADR 0093 §3, §7, §10 and §11.** Backlog's server gets the Dev PCs group and its two scopes, and
  Backlog removes the `dev-pcs` registration.
- **ADR 0094 §10.** Backlog writes its question hooks and its `backlog` server registration from
  its own Settings, not from a Dev PC catalog row. The list holds no `backlog` row.
- **ADR 0098 §2, §3, §6, §7, §9 and §10.** The catalog gets the `dev-pcs` surface and a mark for a
  surface that is never served.

## Why

```meta
```

- **A second app costs a second of everything.** It needs its own package, installer file, release
  job, updater and harness, its own MCP server with a port and a token, and a link each way. A window
  uses Backlog's.
- **The screens can be a window as they are.** They sit in the module's own `.UI` project, and a
  `.UI` project registers a surface without an edit to the shell (ADR 0098 §2).
- **A new PC can start with Backlog.** Backlog opens without a sign-in, and the modules need neither
  its store nor a machine identity.
- **One list, reviewed.** In the repository every change to the list is a pull request, and a new
  PC reads it without a OneDrive sign-in. The repository is public, so the private parts stay
  out by rule.
- **The scripts already do the job.** Running a script as a step reuses them; Dev PCs adds the
  order, the elevation, the restart and the result.
- **Least privilege.** Only the step that needs administrator rights gets them.

## Rejected

```meta
```

- **A second app beside Backlog.** This was the choice of 23 December 2026. Each reason it had is
  answered:

  | Its reason | What answers it |
  | --- | --- |
  | The pane already splits off from Backlog | The modules stay apart, and a window reuses their screens too |
  | A new PC must not need Backlog | The setup guide installs Backlog first, and it opens without a sign-in |
  | One reviewed list, read without a OneDrive sign-in | Unchanged: the list stays in `.tools/` (§4) |
  | The scripts already do the job | Unchanged: a step still runs a script (§3) |
  | Only an administrator step gets the rights | Unchanged: each runs as its own elevated process (§2) |
  | One more build job costs less than a second pipeline | A window needs neither |
  | The app can move to its own repository later | That plan is given up; the modules still depend on no other |

- **A command-line tool.** It starts sooner on a new PC, but loses the existing screens and their
  tests.
- **Its own repository.** The shared UI code would first have to become packages, and Dev PCs would
  again need a package and a release of its own.
- **Rewriting every script in C#.** More work, and the scripts already do the job. A step runs a
  winget or plugin row where Dev PCs has one, and a small script from `.tools/scripts/`
  otherwise.
- **All of Backlog as administrator.** Every install, and everything else Backlog does, would then
  run with more rights than it needs.
- **A fixed list of phases.** Simpler, but one failure stops everything after it.
- **A shared settings folder with Backlog.** It ties the modules to Backlog's storage, and they depend
  on no other Backlog module (§1).
- **Testing real installs in CI.** Slow, and a runner differs from a real PC. The module tests
  stay, and the harness installs nothing.
- **The tool list in the Brain folder.** The specification's first choice: a change there gets
  no pull request, and a new PC needs a OneDrive sign-in to read it.

## Consequences

```meta
```

- **A fault in Backlog can stop a setup run.** So can quitting Backlog or an MSIX update of it. The
  run is saved and continues.
- **Dev PCs has no icon of its own in Start.** A person opens it from Backlog.
- **A drive can fill up without a warning** while the window is closed.
- **Only the tests show that Dev PCs works,** until the trial on one PC (§8). Backlog has no other
  tools pane to fall back on.
- **Backlog's own registration must reach the herdr accounts.** Settings › MCP server lists the
  account folders on this PC and writes the registration into each.
