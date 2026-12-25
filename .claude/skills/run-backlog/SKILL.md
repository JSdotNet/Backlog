---
name: run-backlog
description: "Build and launch this repository's application the way this repository says to, and leave it running. Use when: running or starting the app locally, 'run it', 'start the app', resuming work on a branch, or a flow's verify phase needs the application running."
goal: "Leave this repository's application running and healthy, and report the command that started it, the health verdict, and its entry points. Never hand the person a command to run themselves."
---

# Start the Application

Backlog runs through one Aspire AppHost.

## Run

```bash
aspire start --isolated --non-interactive --apphost src/Aspire/Backlog.Aspire.AppHost/Backlog.Aspire.AppHost.csproj
```

- Run it from the worktree root. It needs the .NET SDK and a running container runtime,
  because `cosmos` and `storage` are emulators.
- Always pass `--isolated`, in every worktree and every parallel session. It gives this run
  its own ports and user-secrets state. Other worktrees on this machine run their own AppHost
  at the same time.
- To QA on a seeded or old-shape workspace without touching the shared `Backlog.Debug` one,
  set `BACKLOG_DESKTOP_WORKSPACE_PATH` to an absolute folder before `aspire start`; the
  desktop web harness then keeps its `settings.json` and `backlog.db` there. Seed it with a
  `backlog.db` only, or drop `rootDirectory` from a copied `settings.json`, which would
  otherwise send the database back to its old folder. The AppHost's reset-local-data
  command still clears the shared workspace, not this one.
- Use forward slashes in `--apphost`, and pass the same path to every later `aspire`
  command for this run.
- **Never trust the exit code.** `aspire start` detaches and exits `0` even when the AppHost
  failed to come up. The health verdict comes from `aspire describe` (see Healthy).
- To stop this worktree's AppHost, run `aspire stop --apphost <same path>`. Never use
  `--all`, and never kill `dotnet`, `dcp` or `Aspire*` processes by name, because they may
  belong to another worktree. For CLI details, run `aspire <command> --help`, or
  `aspire docs search <query>` and `aspire docs get <slug>`. Both answer for the installed version.

1. **Check that it is not already running.** Run `aspire ps --format Json` and look for this
   worktree's AppHost path. If it is there, reuse that one and say so. An AppHost from another
   worktree is not yours.
2. **Run the command** in the background. If it fails, report the failure. Never swap in
   `aspire run`, `dotnet run`, or a command without `--isolated`.
3. **Confirm this AppHost registered.** Run `aspire describe --apphost <same path>`. It fails
   when this AppHost never came up. That failure is the startup failure, whatever the exit
   code was.
4. **Wait for the signals under Healthy** with `aspire wait <resource> --status up --apphost <same path>`
   per resource, or by polling `aspire describe --format Json --apphost <same path>`. Stop waiting
   on a `FailedToStart` or `Exited` for a resource that should run, or after two minutes with no
   state change. Never report a partly started app as healthy.
5. **Read the entry points from this run** (see Entry points). Every port changes on every
   start.

Report the command, the health verdict (listing each expected resource with its state), and
the entry-point URLs, in a few lines. Leave the app running: `capture`, `diagnose`, and a flow's
later stages all use it.

## Healthy

- **Pass `--apphost` on every call.** Several worktrees run an AppHost at once; without
  `--apphost <same path>`, `aspire describe`, `aspire logs` and `aspire otel` may answer about
  another worktree's. Check a resource's project path in `aspire describe --format Json`: it
  must be under this worktree.
- **Healthy** means `sync`, `desktop-web-harness`, `mobile-web-harness` and `ui-storybook`
  are all `Running`. `mobile-web-harness` waits for `sync`, so a short delay before it starts
  is normal.
- **Not started is healthy.** `desktop`, `devpcs`, `mobile-android`, `mobile-maui-android-emulator`,
  and `mobile-tunnel` use `WithExplicitStart()`, so
  sitting `NotStarted` is the healthy state, not a failure. Start one only when the task
  needs that channel. Start `mobile-tunnel` before `mobile-maui-android-emulator`: the
  tunnel publishes `sync` to the emulator, which waits for it rather than failing.
  `desktop-web-harness-browser-logs`, `mobile-web-harness-browser-logs` and
  `ui-storybook-browser-logs` (from `.WithBrowserLogs()`) also sit `NotStarted` until
  their `open-tracked-browser` command opens a tracked Edge or Chrome; that browser's
  console, errors and failed requests then stream into the child's console log.
- **Absent is healthy.** The Android head's OTLP tunnel is wired only when a run pins the
  dashboard's OTLP port.
- **Slow is healthy.** Nothing waits on the `cosmos` emulator, its `backlog` database or its
  containers. They can take minutes, or stay unhealthy. Until they are ready, `sync`
  answers `503 sync.replica_unavailable`. The harnesses, the Devbook pane and
  `ui-storybook` work without them.

## Entry points

Every host binds `localhost:0`, so the OS picks a new port on every run. Never hard-code a
port, and never reuse one from an earlier session, a log, or another worktree. Read each URL
from `aspire describe --apphost <same path>` for this run. The dashboard URL is printed by
`aspire start`.

| Entry point | Answers |
| --- | --- |
| Aspire dashboard | Did it start, and what is failing? Resource states, console output, structured logs, traces. |
| `desktop-web-harness` | Does a desktop screen work? This is the main UI target: every pane (Tasks, Dashboard, Roadmap, Sessions, Devbook, Settings), and any screen at phone width by resizing the viewport. |
| `mobile-web-harness` | Does Inbox quick-capture work? Its root is a capture box plus an inbox list whose Triage button acks through `sync`. It hosts no other pane. |
| `devpcs-web-harness` | Does a Dev PCs screen work? The second app's first start, setup run, Overview, tool list and Settings, over a list read from GitHub or a checkout and a settings folder under the harness's own `obj`. It installs nothing: the setup run's steps are simulated, and `Harness:SetupRun:Fail` names rows whose step fails. Settings' App updates and Backlog sections are simulated too: `Harness:AppUpdate:State` (`UpToDate`, `Available`, `Required`, `Unsupported`, `Failed`, `Unknown`), `Harness:Backlog:Installed` and `Harness:Backlog:OpenFails`. `Harness:ThisPc:SwitchedOn` names the rows, by key, this PC switched on; it is written only while the harness has no `this-pc.json`. |
| `ui-storybook` | Does a shared component look and behave right on its own? It hosts `Backlog.UI.Components` alone, with no app or cloud behind it, next to the design chapters that govern each component. |
| `sync`, and `openapi/v1.json` on it | Does the sync API accept and answer this call? The OpenAPI document is served only in Development. |

A fresh load of `desktop-web-harness` reopens the surface the previous run left open. The
remembered surface is stored per worktree in `shell-navigation.settings.json`. Check where
the page actually landed before you act on it: a click meant to open the Dashboard may
instead close a takeover that was already on screen.

## Sign in

- The harnesses have no user sign-in locally. The sync features need a paired device
  instead. On `desktop-web-harness`, go to Settings → Features and turn on `sync`, then go
  to Settings → Devices and choose **Register this device**. `mobile-web-harness` shows a
  pairing-code entry while it is unpaired, and takes a code copied from the desktop
  harness's **Pair with a code**. The service checks a bearer token on
  `/api/sync/devices/me` and every `/api/sync/inbox` endpoint, so pair before exercising
  them. To unpair the phone harness again, outbox included, run its `forget-pairing`
  command: `aspire resource mobile-web-harness forget-pairing --apphost <same path>`. It
  touches this worktree's harness only.
- Each harness keeps its own device credential under its own `obj/local-development/`
  (`BACKLOG_DESKTOP_DEVICE_CREDENTIAL_PATH`, `BACKLOG_MOBILE_DEVICE_CREDENTIAL_PATH`), so
  the two register as two devices under one owner.
- Restarting `sync` generates a new signing key. That drops every device token and sync
  cursor, but not the pairings themselves: they live in the Cosmos `devices` container, and
  the client trades its credential for a fresh token on the next sync. A wiped emulator, or
  **Forget this device**, is what unpairs; the Devices tab offers re-pairing on the spot.
- No external secret is needed. If one ever is, record only a pointer to where it lives.
- Never type a password, token or key into a form yourself. Open the page, say where the
  credential lives, and let the person sign in.

## Claude Code telemetry

The desktop app receives Claude Code's OpenTelemetry logs at `/v1/logs` and keeps each
`claude_code.api_request` event once, in the `claude_api_requests` table of the workspace's
`backlog.db` (local ADR 0093 §9). Nothing else Claude Code sends is kept.

- **Read the URL, never build it.** Settings → **Claude Code** shows the endpoint and a
  `settings.json` block. The page is offered only while the `sessions` feature is on
  (Settings → Features). In the desktop app the endpoint is `/v1/logs` on the MCP server's
  loopback port, behind a telemetry token of its own — the MCP server's token is refused
  there with `401`, and the telemetry token reaches no other route. **Copy the settings block**
  carries the token; the block drawn on the page hides it. A new MCP port, or a block copied
  before the telemetry token existed, means copying the block again.
- **An app without the page does not serve it.** A desktop build from before the receiver
  answers `404` on `/v1/logs` even with a valid token. Point Claude Code only at an app that shows the page.
- **The harness serves it too.** `desktop-web-harness` maps `/v1/logs` on its own origin,
  with no token, and its Settings → Claude Code page shows that URL. Its port changes on
  every run, so use it in a project's `.claude/settings.json` or that shell's environment
  for one check, never in the user-level file.

The `env` block of `~/.claude/settings.json` (or a project's `.claude/settings.json`):

| Key | Value |
| --- | --- |
| `CLAUDE_CODE_ENABLE_TELEMETRY` | `1` |
| `OTEL_LOGS_EXPORTER` | `otlp` |
| `OTEL_EXPORTER_OTLP_LOGS_PROTOCOL` | `http/protobuf`, as the copied block writes it. `http/json` works too: the endpoint reads both. |
| `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` | The endpoint Settings → Claude Code shows. |
| `OTEL_EXPORTER_OTLP_LOGS_HEADERS` | `Authorization=Bearer <token>`, from the copied block. The harness needs none. |
| `OTEL_LOG_TOOL_DETAILS` | `1`, so each request's `agent.name` and `skill.name` arrive instead of being redacted. Without it a stage whose sub-agents ran shows an estimated cost, never a reported one. |

- The copied block uses the logs signal's own keys, so an exporter for metrics or traces
  that is already configured elsewhere keeps going there, and the token goes only to this
  endpoint.
- Never set `OTEL_LOG_USER_PROMPTS` or `OTEL_LOG_ASSISTANT_RESPONSES`. The receiver would
  drop those events anyway, so all they would do is send what the session said to the
  endpoint.
- Edit the file by merging the `env` keys into it. Keep every other key as it was.
- **Check it arrived.** The settings are read when a session starts, so start a new Claude
  Code session and run one prompt in it. Its session id is the name of its transcript under
  `~/.claude/projects/`. Then read `claude_api_requests` in the workspace's `backlog.db`
  with any SQLite client, `WHERE session_id = '<that id>'`: one row per model request, with
  the model, the effort, the cost and the tokens. In the app, the Sessions page shows them on
  the selected session: its cost and effort in the detail panel, each stage's cost on the stage
  rows, and the run's on its run line.

## Never

- Restart an instance that is already running without saying so.
- Run destructive setup as part of starting: `desktop-web-harness`'s **Reset local data**
  command, a Cosmos volume prune, or `git clean`. Propose it instead. Every worktree on the
  machine shares one `%LOCALAPPDATA%\Backlog.Debug` workspace. When a task does ask for the
  reset, stop `desktop-web-harness` first — it holds the task database open — and expect it
  to forget the remembered surface too.
- Put a secret in this file. It is committed.
