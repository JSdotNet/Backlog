# ADR 0102: The repository registry: accounts, credentials, archive, renames and pull requests History

```meta
related: [".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | §9 and §11: the pull requests pane and `PullRequestStatusLines` move from the desktop shell to `Backlog.Modules.Repositories.UI`. Who owns pull-request state is unchanged. | ADR 0085 §5 gives the pane to its context. |
| 2026-12-20 | The module is named `Repositories`, not Repository Management. The session source reads the desktop app's store and herdr's folders too, not only the two default folders. | Plan `backlog-solution-refactor`. |
| 2026-12-03 | Goal pull requests are read by Work's goals (was ADR 0042). | Goals merged into Work (ADR 0097). |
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
