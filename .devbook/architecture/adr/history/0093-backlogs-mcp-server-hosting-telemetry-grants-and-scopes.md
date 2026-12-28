# ADR 0093: Backlog's MCP server: hosting, telemetry, grants and scopes History

```meta
related: [".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | §11: `import_plan` needs `work:write`, an exception to bulk changes under `work:admin`. | The person: agents write plans, and one call is bounded to its plans, deletes nothing and can be restored whole. |
| 2026-12-24 | §16 loses its exception: the VS Code extension, which kept a stored credential, is gone. | The person dropped the IDE channel. |
| 2026-12-24 | §11: git places a worktree with no run recorded and no session naming a repository, for `list_runs` and `get_run`. | [PR #2918](https://github.com/JSdotNet/Backlog/pull/2918): a herdr worktree lies outside the registered clone, so a project manager was refused its own quiet worktrees. |
| 2026-12-23 | A person accepted that the local listener keeps grants rather than becoming an OAuth 2.1 server (§10), and, with ADR 0103, that Backlog writes its own registration (§3). Proposed keeps the request log and the server's skill. | The person, on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806): there is no identity provider to exchange a token with, and the pipe already proves which user calls. |
| 2026-12-23 | Status no longer takes over as built that the local listener keeps grants over OAuth. Proposed names it, and §10 marks it. No decision changes. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: ADR 0069 was still proposed when this record merged it. Being built is not being accepted. |
| 2026-12-23 | Carried from ADRs 0012 and 0058 as amended on `main` (`8586805df`, PR #2787, landed by `2ea88ff9e`). §3: Backlog writes its user-scope `backlog` registration from Settings › MCP server, as a `headersHelper` entry in each Claude folder, and refuses without a delivery grant. The Dev PC tool list holds no `backlog` row, and its `${BACKLOG_MCP_*}` placeholders are gone. §10: a registration copied to another machine grants nothing, and the Tools pane reads nothing of a grant. ADR 0103, which decides §3's part, is still proposed, so §3 is marked proposed. | Plan `dev-pcs-app`, entry `cut-ties` (ADR 0103 §9): Dev PCs must run without Backlog. |
| 2026-12-22 | §2: both hosts reference the channel project `Backlog.Channel.Mcp`, which holds the one tool list, rather than `Backlog.Desktop.UI` (ADR 0085 §8). | Plan `backlog-solution-refactor`, entry `r18a-adr-0085-amend`: the shell stops referencing every module. |
| 2026-12-20 | §5: `transition` moves the task through its own status change, and a refusal carries the rule's id. It no longer rewrites the status token or asks the lifecycle graph itself. | Plan step `r5-status-through-aggregate`: the tool, not the task, applied the lifecycle rule. |
| 2026-12-20 | The project manager's list names `devbook_list_chapters` and `devbook_read_chapter`; the old names still answer as aliases (ADR 0085 §4). | The tools were renamed for the devbook. |
| 2026-12-20 | One record for the MCP server, merging ADRs 0012, 0024, 0058, 0059 and 0069. | Plan `backlog-solution-refactor`. |
| 2026-12-19 | Each repository's project manager has a grant of its own, bound to that repository. | It called under the Manager grant, which reaches every repository. |
| 2026-12-04 | `factory:sequence` joins the delivery grant. | The sequencer's tools record a person's answer. |
| 2026-12-03 | The `herdr:mods` scope and its grant. | herdr mods read and answer through the listener. |
| 2026-11-27 | A device without a working key store is refused. | The fallback quietly brought back the stored credential. |
| 2026-11-25 | Proposed: grants stay, and the server ships its own skill (was ADR 0069). | The difference from org ADR 0016 (then 0011) had no local decision. |
| 2026-11-24 | Tokenless calls get the scopes the person opens (was ADR 0059). | No session in the Claude desktop app could reach Backlog. |
| 2026-11-18 | Device keys, the remote connector and Windows Hello are built. | Plan `zero-trust-auth`. |
| 2026-11-11 | Grants, device keys and the owner's GitHub sign-in replace the shared token (was ADR 0058). | One plaintext token opened every tool to every caller. |
| 2026-10-08 | Claude Code's telemetry arrives on the listener (was ADR 0024). | A run's cost is Claude Code's own figure. |
| 2026-09-30 | The listener loses its feature flag. | The server is part of the product. |
| 2026-09-22 | Backlog is an MCP server inside the desktop app (was ADR 0012). | A session had nothing to ask Backlog with. |
