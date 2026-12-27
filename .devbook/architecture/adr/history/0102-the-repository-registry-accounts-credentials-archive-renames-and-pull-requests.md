# ADR 0102: The repository registry: accounts, credentials, archive, renames and pull requests History

```meta
related: [".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-24 | Out of scope: the Reviews mode of `herdr-ide` is now in JSdotNet/herdr-ide. The decision is unchanged. | A change to the IDE waited on checks that say nothing about it ([ADR 0104](../0104-the-herdr-ide-moves-to-its-own-repository.md)). |
| 2026-12-23 | §9 names the module's projects as built: `.Contracts`, one file per use case, and `.UI` with the pull requests pane and the settings pages. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: the module changed shape after §9 was written. |
| 2026-12-23 | §9 and §11: the pull requests pane and `PullRequestStatusLines` move from the desktop shell to `Backlog.Modules.Repositories.UI`. Who owns pull-request state is unchanged. | ADR 0085 §5 gives the pane to its context. |
| 2026-12-21 | Out of scope names both herdr plugins: the Reviews mode is `herdr-ide`'s, the project manager `backlog-herdr`'s. The decision is unchanged (was ADR 0042, as amended on `main`, `739bd4d8c`). | The herdr plugin was split into the IDE and Backlog's skills. |
| 2026-12-20 | One record for the repository registry, merging ADRs 0029, 0030, 0031, 0042 and 0060. The module is named `Repositories`, as built, where ADR 0042 said Repository Management; `SettledPullRequestStore` sits in the Repositories adapters. ADR 0031's "the session source still reads the two default folders" is gone: it reads the desktop app's store and herdr's folders too. Each record's verification list is left to its tests. Also left to the domain chapters: no feature switch gates archive, Remove stays the edit for a repository to forget, an unopenable envelope logs nothing, and the header scope follows a relabel at its next filter. | Plan `backlog-solution-refactor`. |
| 2026-12-19 | Out of scope gains the herdr plugin's pull request readers (was ADR 0042). | Plan `herdr-menu-modes` added readers outside the desktop app. |
| 2026-12-03 | Which rename relabels moved to the registry's invariants (was ADR 0060); what each pane does with an archived repository moved to the requirements (was ADR 0029); goal pull requests are read by Work's goals (was ADR 0042). | A record keeps the architecture only; Goals merged into Work (ADR 0097). |
| 2026-11-25 | A device key replaces the sync device credential, which stays for a device with no key store (was ADR 0030). | ADR 0093 §16. |
| 2026-11-24 | Alias moves amended as built: no subject tombstone, a local direction map, edit and backstop stamps, a cursor per store, moves merged as a union (was ADR 0060). | The build settled what the proposal left open. |
| 2026-11-24 | A renamed repository takes its new name as its alias, and its data follows (was ADR 0060). | A renamed repository kept answering to its old name. |
| 2026-11-19 | The legacy Claude flat file, the legacy GitHub global token and the registry carry-over are no longer read (was ADR 0030). | Every install had run v0.1.149 or later; PR #1910. |
| 2026-11-12 | The MCP token exception is closed by grants (was ADR 0030). | ADR 0093 §10. |
| 2026-11-03 | The status gains Review requested (was ADR 0042). | PR #1637, so a row can say "your review". |
| 2026-11-02 | Pull-request ownership accepted as built in PR #1617; only the end state is persisted (was ADR 0042). | The record still called itself proposed. |
| 2026-10-29 | Repositories owns pull-request state (was ADR 0042). | One pull request was read five ways. |
| 2026-10-15 | An archived repository stays in the registry (was ADR 0029). | A retired repository failed on every refresh, and Remove forgot it. |
| 2026-10-15 | Every stored credential goes through the OS-protected envelope (was ADR 0030). | Three stores wrote bearer keys in plaintext; issue #753. |
| 2026-10-13 | An unbound call borrows the CLI's token, in memory only (was ADR 0031). | A `gh api` process per call cost 100 to 300 ms. |
| 2026-09-16 | GitHub calls resolve their account per repository, and a `gh` token is never stored (was ADR 0031). | Calls for another owner's repositories came back 404. |
