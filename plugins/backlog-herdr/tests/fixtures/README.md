# Fixtures

## Recorded output

What the adapter tests read in place of a running herdr, and the project manager's tests in place
of a running Backlog. The home folder is written as `you`.

| File | Recorded | From |
| --- | --- | --- |
| `hc-ls-recorded.json` | 2026-12-04, hc 0.1.23 | `hc ls --json --all` on the development machine: an idle Claude Code terminal, shells, and two killed terminals |
| `hc-send-blocked.json` | 2026-12-03, hc 0.1.23 | `hc send` to a terminal blocked on Claude's login, exit 9, as herdr-ide's `docs/rehearsal.md` quotes it |
| `hc-get-blocked-question.json` | 2026-12-07, hc 0.1.23 | `hc get --json` of a Claude terminal blocked on its `AskUserQuestion` dialog, trimmed to the fields the adapter reads |
| `hc-interrupt-stopped.json` | 2026-12-07, hc 0.1.23 | `hc interrupt --json` to that terminal, exit 0: Esc ended the dialog |
| `get-run.json` | held to the app by `GetRunFixtureTests` in `tests/Backlog.Modules.Sessions.UnitTests` | Backlog's `get_run` for a run waiting at Personal Validation, its id replaced; when that test fails, its message holds the new answer |

## Copied from herdr-ide

What the tests read of the `herdr-ide` plugin, unchanged from its version 0.77.0. The originals are in
JSdotNet/herdr-ide, whose weekly contract check reports a copy that is behind: copy the file again then.

| File | Original |
| --- | --- |
| `herdr-ide/start-claude.ps1` | `plugins/herdr-ide/scripts/start-claude.ps1` in JSdotNet/herdr-ide |
| `herdr-ide/change-notes.js` | `plugins/herdr-ide/mods/backlog-changes/change-notes.js` in JSdotNet/herdr-ide |
