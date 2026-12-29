# ADR 0098: The desktop shell: stack, view switch and windows History

```meta
related: [".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | §2, §3, §6, §7, §9, §10: Dev PCs, `dev-pcs`, opens only in one window, with the key `page`. The catalog has a mark for a surface that is never served, and `open_window` refuses `target: web` for it. | Dev PCs becomes one window in Backlog (ADR 0103). No AI session may get a page with install buttons. |
| 2026-12-28 | §2 to §7, §9, §10: Events, the Calendar and Insights each open only in one window of their own, never in the main window. Their stored names read as Tasks or no takeover, `open_window` takes `event`, and the Events window shows the served page. | The view a person works in stays in place, as for the Devbook and the Brain. Saving an event needs the thread Windows blocks at a sign-out, shutdown or MSIX update. |
| 2026-12-28 | §10: a reload opens what a remembered window would. | A window now reports a chapter picked by hand too, so a remembered one reopens on it. |
| 2026-12-28 | §10: the Devbook and Brain windows show the page the loopback listener serves, under the window's key, and fall back to drawing it in process. §7: their pages leave the shared UI thread. | On 2026-12-26 a Devbook window opening a large page held up a press in Work by more than 200 milliseconds. |
| 2026-12-26 | §5: Settings followed from a popped-out window opens in the main window. | The link turned the window into Settings, whose way back then made it a second main window. |
| 2026-12-26 | §2, §6: a surface may be another while its feature is off, and the Atlas is: the Brain's own atlas, in one window. §9: the Atlas takes a `scope` key, so a remembered one reopens on its scope. | With `atlas-lobes` off, the Brain's **Atlas** still opened over the note. |
| 2026-12-26 | §2: an older name is a registration of its own, which the catalog reads for every way in, not a field of the surface it opens. §4, §9: a `factory` address opens a Devbook window, which asks for a repository when it names none. | Two readers of older names met in one catalog, and the Factory opens where the Devbook now does. |
| 2026-12-25 | §10: the protocol also takes `backlog://open`, which shows the main window. | Dev PCs opens Backlog from its Settings (ADR 0103 §8), and no link did that without an extra window. |
| 2026-12-25 | §2, §3, §6: the Devbook and the Brain open only in windows of their own: a new Devbook window at each press, one Brain window, one Atlas window from the Brain. §4: a stored `devbook` or `factory` last screen opens the last main view, and `factory` elsewhere opens a new Devbook window on that tab. §5: jumps to a chapter, a note, and out of the Brain cross windows. §7, §9, §10: the `brain` surface and its keys; a Devbook window without a repository asks for one. | The repository owner wants the Work view to stay in place while reading (plan `devbook-brain-windows`). |
| 2026-12-25 | §4, §7: the id `factory` reads as the Devbook's Factory tab, and its per-surface bounds and kept-on-top entry are dropped. §9, §10: the Devbook takes a `tab` key, `open_window` a `tab` parameter, and `scope` goes with `chapter` or `tab`. | The Factory page moves into the Devbook (ADR 0094 §23), and older links, files and windows must still open it. |
| 2026-12-23 | §2: a surface opened only from content, the click demo's window and the agent request window, is not offered in the header. §6: a surface may title its window, the demo's file name. §9: the `devbook-demo` surface's `repo`, `page`, `demo` and `place` keys. | The repository owner wants a demo beside its chapter in a window of its own, told apart by its file name; the record lagged the code. |
| 2026-12-20 | No feature switch gates the Roadmap any more, and the tests drive the web harness, not the MAUI head over CDP. | Plan `backlog-solution-refactor`. |
| 2026-12-01 | The `inbox-pane` flag is retired; the Inbox is always offered. | The Inbox is finished. |
| 2026-11-19 | The side-pane migrations are removed; `lastEnabledPanes` is no longer read. | Every install had already rewritten its file. |
| 2026-11-18 | The Calendar leaves the view switch for a tab of its own and stays a view (ADR 0099). | The Calendar owns its grid. |
| 2026-11-11 | **Keep on top** and **Remember this window** move into the native title bar; no surface draws a close of its own in a window. | The owner wants them beside the system buttons and no second ✕. |
| 2026-11-11 | `open_window` needs `ui:open`, the link cookie expires after 8 idle hours, and every minted link is logged (ADR 0093 §11). | Any holder of the shared token could mint full UI access. |
| 2026-11-10 | Closing the main window hides it to the tray; **Quit** quits; keep-alive and start at sign-in are switches. | Closing the window stopped the MCP listener. |
| 2026-11-04 | A person can remember a popped-out window, and each surface remembers **Keep on top**. | The owner wants chosen windows back without the app guessing a layout. |
| 2026-10-29 | Pop-out windows accepted as built; the link cookie is `Secure`. | The plan built every part. |
| 2026-10-28 | Modules register surfaces in one catalog, the enums retire, and any surface pops out (was ADR 0043). | Two screens at once without side-by-side panes, and links for the bots. |
| 2026-10-17 | In progress becomes the Goals view (ADR 0097 §9). | Goals replace sprints. |
| 2026-10-15 | The Devbook takes the whole screen as a takeover, and the side panes go. | Side by side, each had half a screen. |
| 2026-10-13 | The repository scope gains the Brain (ADR 0092 §9). | The Brain is the scope of what no repository holds. |
| 2026-10-12 | The Inbox takes the whole screen, and keeps Escape. | Triage wants the whole screen. |
| 2026-10-07 | One main view picked by a view switch; takeovers replace it (was ADR 0022). | The Board, Calendar and In progress read the same tasks. |
| 2026-08-05 | .NET MAUI Blazor Hybrid replaces plain WinUI 3 (was ADR 0001). | Aspire must start the stack and Playwright must drive the UI. |
