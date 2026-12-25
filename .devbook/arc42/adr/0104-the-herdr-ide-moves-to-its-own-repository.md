# ADR 0104: The herdr IDE moves to its own repository

```meta
date: 2026-12-25
related: [".devbook/arc42/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/05-building-block-view.md#agent-sessions"]
c4: [backlog.herdrPlugin]
c4-touches: [herdrIde, herdr]
```

The herdr IDE, the plugin `herdr-ide`, lives in
[JSdotNet/herdr-ide](https://github.com/JSdotNet/herdr-ide) and installs from that repository's
marketplace, `jsdotnet-herdr`. Backlog keeps the plugin `backlog-herdr` and the Sessions module's
herdr readers.

## Status

```meta
```

Accepted, 2026-12-25, when the pull request that records it (#2954) was marked ready and merged, and
built by the plan `herdr-repo`. A **local** decision, numbered in the local sequence.

## Why

```meta
```

**A change to the IDE waited on checks that say nothing about it.** The IDE is JavaScript mods, a
layout and a PowerShell launcher, and holds no .NET code. In this repository each change to it paid
for the whole product. The figures come from the plan `herdr-repo` and were not measured again for
this record:

| Step | Time |
| --- | --- |
| A `flow-code` run, median | 23 minutes |
| The .NET job in CI | 28 minutes |
| A simulated plan step | About 2 minutes |

QA also starts the whole Aspire application, which the IDE does not need.

**`backlog-herdr` works on Backlog's own data.** Its skills act on Backlog's queue, gates and
entries, and the app names one in the command that starts a project manager,
`/loop /backlog-herdr:project-manager`. They change together with the app.

**The herdr readers are product code.** The Sessions module reads herdr's live terminals and
account folders to show sessions in the app.

## Rejected

```meta
```

- **Keep the IDE here.** Every change to a mod keeps paying for the checks above.
- **Move `backlog-herdr` along.** Its skills would then sit apart from the queue, gates and entries
  they work on, and a change to those would need two pull requests.
- **Run the contract check on every pull request.** A change in one repository would then block
  work in the other. The check runs weekly instead.

## Consequences

```meta
```

- **A change in the IDE can break `backlog-herdr` with no red check here.** Its skills use the
  launcher, the settings files, the plan file and the terminal labels of `herdr-ide`.
- **The plugin dependency crosses marketplaces.** `backlog-herdr` depends on `herdr-ide` from
  `jsdotnet-herdr`, so a machine needs both marketplaces before it can install it.
- **A break can stay unseen for a week.** The contract check in JSdotNet/herdr-ide runs every Monday
  against Backlog's `main`, never on a pull request. It covers both directions, but not everything:

| Direction | Covered | Not covered |
| --- | --- | --- |
| The IDE uses Backlog | The names of the tools the mods call, and the words of the run-stages block | |
| Backlog uses the IDE | The plan file `execute-plan` writes, and Backlog's copies of `agent-settings.js`, the launcher and `change-notes.js` | The terminal labels, and the quotas file `quotas.json` |

- **The history moved too.** The plugin's commits were carried over, so its past is readable in
  JSdotNet/herdr-ide.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-25 | Status added. The weekly check also compares Backlog's copies of the launcher and `change-notes.js`. The decision is unchanged. | The final check of plan `herdr-repo` found the record without a Status, and the two copies compared by nothing. |
| 2026-12-24 | The plugin `herdr-ide` moves to JSdotNet/herdr-ide; `backlog-herdr` stays. | A change to the IDE waited on Backlog's build, CI and QA (plan `herdr-repo`). |
