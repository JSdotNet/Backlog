# ADR 0103: Dev PCs is one window in Backlog History

```meta
related: [".devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | Dev PCs is one window in Backlog, no second app (§1, §8). It is never served as a web page. A new PC installs Backlog first (§2), the six tools join Backlog's MCP server under two scopes (§6), and disks are checked only while the window is open (§7). The second app gets no last release and goes after a trial on one PC. | A second app needs a package, installer, release job, updater and MCP server of its own, and the modules stay apart without them. |
| 2026-12-25 | §8: Dev PCs opens Backlog through `backlog://open`, beside the `devpcs://` link the other way. | The agreed Settings screen has Open Backlog (plan `+dev-pcs-app`). Backlog's package name would tie Dev PCs to it, and a `backlog://window/…` link opens an extra window. |
| 2026-12-24 | §9: Backlog's tools pane and its System tools switch are removed; the header link to Dev PCs stays. The consequence that the domain chapters describe more than is built goes. | The person skipped the PC trial §9 asked for and chose to go on with the removal (plan `+dev-pcs-app`), so the trial is not shown. The setup run, scripts, MCP server and disk space are built. |
| 2026-12-24 | §9: Backlog's tools pane is off by default for one release before it leaves; the System tools switch turns it back on, and the header link to Dev PCs stays. | The person started this step without the PC trial (plan `+dev-pcs-app`), so §9's condition for the pane to leave is not yet shown. |
| 2026-12-23 | Accepted as it stands, with its amendments of ADR 0085 §3, ADR 0093 §3 and ADR 0094 §10. | The person agreed every point in the specification, and confirmed the record on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806). |
| 2026-12-22 | §7 widened: disk space shows Docker's usage beside the worktrees and cleans up stopped containers, untagged images and build cache the person confirmed, never a volume; each Docker call has a deadline, and the harness simulates Docker (§1). | The person, testing the harness, asked that disk space cover Docker (plan `+dev-pcs-app`). |
| 2026-12-20 | Proposed: Dev PCs becomes a second app in this repository, sets up the whole PC from one list in `.tools/`, runs its own MCP server, adds disk space later, and releases with Backlog; the Machine moves to Sessions; amends 0085 §3 and 0094 §10. | The Dev PCs app specification the person agreed on 20 December 2026 (plan `+dev-pcs-app`, entry `record-decision`). |
