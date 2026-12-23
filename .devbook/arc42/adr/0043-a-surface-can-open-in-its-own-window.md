# ADR 0043: A surface can open in its own window, and modules register the surfaces the shell shows

```meta
date: 2026-12-23
related: [".devbook/arc42/adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md#amendment", ".devbook/arc42/06-runtime-view.md#main-window-close-hide-and-quit", ".devbook/design/interaction-guidelines.md#save-timing-and-debounce", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md#1-the-server-lives-in-the-desktop-process-over-streamable-http-on-loopback", ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/guidelines/0005-modular-monolith-structure.md#deviations-and-gaps", ".devbook/design/interaction-guidelines.md#shell-header", ".devbook/design/interaction-guidelines.md#workspace-panes", ".devbook/design/component-libraries.md", ".devbook/design/accessibility.md#target-sizes-and-text", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md"]
```

Each module puts its screen in the desktop shell by registering a **`ShellSurface`** from
its `.UI` project, and one **`ISurfaceCatalog`** holds them all. Any registered surface
can also open in a separate OS window of its own, any number of times, beside the main
window. The same surfaces are served as web pages on the desktop app's loopback
listener, opened by a new `open_window` MCP tool, and reached from a `backlog://` link.
ADR 0022's one main view per window still holds: nothing is placed side by side inside
one window.

## Status

```meta
```

Accepted, 2026-10-29, at the close of the `shell-pop-out-windows` plan, once every step
it decided had landed on `plan/shell-pop-out-windows`. Proposed 2026-10-28 by the
flow-spec run `run-mvsnh91g-sidjhi`, the plan's first step, run unattended; the
decisions were settled with the repository owner before the plan was imported, and
this record writes them down. Built: §1 to §7, step by step, as the History records.
Amended 2026-11-04: §5 lets a person remember a popped-out window, one window at a
time. The repository owner decided it, and it is built, as the History records.
Amended 2026-11-10: §5 closes the main window to the notification area, so the app and
its MCP listener outlive it. The repository owner decided it under plan
`tray-keep-alive`, and it is built, as the History records.
Amended 2026-11-11: §4 moves **Keep on top** and **Remember this window** into the
popped-out window's title bar, and no surface draws a close of its own in a window. The
repository owner decided it, and it is built in the same pull request.
Amended 2026-12-23: §1 keeps a surface opened only from content out of the header, §4
lets a surface name its own window, and §6 adds the `devbook-demo` keys. The
repository owner approved them in PR #2842, which built them.

A **local** decision, numbered in the local sequence. Every bare ADR number below means
the local one. It keeps ADR 0022's rule of one main view per window and replaces ADR
0022's rule that the shell lists every surface itself (§1). It adds routes and a tool to
the listener ADR 0012 built, the way ADR 0024 and ADR 0038 did, and changes none of ADR
0012's decisions but one: its tool is the one group behind no feature flag, an exception
ADR 0012 §7 records.

## Context

```meta
```

**One window holds one surface at a time.** ADR 0022 gave the workspace exactly one
main view, and its amendments turned the Inbox and the Devbook into takeovers, because
the repository owner did not want side-by-side panes. A person who reads a chapter while
planning, or watches the roadmap while triaging, switches back and forth. A second OS
window answers that without side-by-side panes inside one window.

**The shell lists every surface itself.** Each surface is a member of the
`WorkspaceSurface` or `ShellView` enum and a branch in `Home.razor`, which also passes
each pane its callbacks, such as `OnOpenTask`. `WorkspaceSurface.cs` calls the enum
deliberate: it keeps the takeovers exclusive for free. Opening a surface anywhere but
`Home` would mean listing it a second time. A module's new screen is a shell edit.

**Modules already register their Settings pages.** A module's `.UI` project registers a
`SettingsSection` (`src/Core/Backlog.SharedKernel/SettingsSection.cs`) in the container,
as `AddInboxSettings` does, and the settings screen draws whatever is registered. The
shell needs no edit for a new page.

**The MAUI head keeps window state process-wide.** `MauiProgram.cs` registers
`WindowStateLifetime` as `Singleton`, so two windows would share one view state. The web
harness already registers it as `Scoped`, one per circuit.

**The desktop app already serves loopback HTTP.** ADR 0012's listener serves `/mcp` on
`127.0.0.1`. Claude Desktop's browser pane can load a page from it, and the management
bots need a way to hand the person a link that opens a surface.

## Decision

```meta
```

```mermaid
flowchart LR
    Modules["Module .UI projects"] -- "register ShellSurface" --> Catalog["ISurfaceCatalog"]
    Catalog --> Home["Home (main window)"]
    Catalog --> Window["SurfaceWindow (/window/{surfaceId})"]
    Catalog --> Web["Loopback web page (/window/{surfaceId})"]
    Catalog --> Tool["open_window MCP tool"]
    Catalog --> Link["backlog:// activation"]
    Tool -- "target: desktop" --> Window
    Tool -- "target: web" --> Web
    Link --> Window
```

### 1. A module registers its surface as a `ShellSurface`

```meta
```

A module puts its screen in the shell by registering a `ShellSurface` record in the
container from its `.UI` project, the way it registers a `SettingsSection` today.
`ShellSurface` lives in `Backlog.SharedKernel` beside `SettingsSection`. It carries:

| Field | Holds |
|---|---|
| Id | A stable string, such as `devbook`. What the route, the tool and the link name. |
| Title | The surface's name in the header and in its window's title. |
| Group | **View** (Tasks, Roadmap, Calendar, Board, Goals) or **takeover** (the rest). |
| `Order` | Its place within its group in the header, lowest first. |
| Component | The component type that renders it. |
| Feature flag | The flag it is offered behind, or none. |
| Query keys | The keys it accepts, such as `plan`, `entry`, `chapter` and `scope` (§6). |

`ISurfaceCatalog` holds the registered surfaces, ordered and filtered by their flags.
`Home`, `SurfaceWindow`, the desktop-served web pages, `open_window` and `backlog://`
activation all read this one catalog. A new module's surface appears in the header and
can pop out without any shell edit. A surface whose flag is off is hidden everywhere the
catalog is read.

A surface opened only from content, such as a click demo's window or the agent
request window, registers like any other but is never offered in the header: the
shell's `PlacedTakeovers` list leaves it out of the header's groups, and it opens on
the thing it shows.

The id `proposals` is reserved for the Review pane of the management bots' proposal
queue. Until that pane registers its `ShellSurface`, `proposals` answers "not
available", the same as an unknown id.

### 2. The surface enums are retired; stored names still load

```meta
```

The `WorkspaceSurface` and `ShellView` enums are retired, and surfaces are identified by
their string ids. The `LastSurface` and `LastView` values already stored in
`shell-navigation.json` still load: `ShellNavigationStore` maps each old enum name to the
new id, and ADR 0022 §6's migrations of older files read as before. The group, not an
enum, keeps a takeover exclusive with the main view in a window.

### 3. A jump goes through `ISurfaceNavigator`, scoped to its window

```meta
```

A surface jumps to another, as "Open task" or "Open in Devbook" do, through an
`ISurfaceNavigator` scoped to its window: `Show(surfaceId, query)`. It replaces the
`OnOpenTask`-style callbacks `Home` passes today. A jump stays in the window it was
clicked in: that window switches to the target surface, and its title follows.

### 4. Any surface pops out, as often as asked

```meta
```

Any registered surface can pop out, from the main window, any number of times: a
surface can be open in the main window and in several windows of its own at once.
The trigger, the popped-out window's slim header and what its controls do are the
shell header's layout:
[Shell Header](../../design/interaction-guidelines.md#shell-header).

The window's title bar reads the surface title, then a **Keep on top** pin and a
**Remember this window** bookmark, just left of the system's minimise, maximise and
close buttons. The desktop head draws both toggles as native controls in the trailing
content of MAUI's `Window.TitleBar`. The system still draws its caption buttons, so
dragging, double-click to maximise, the system menu and Snap layouts stay native. The
toggles cannot join the caption buttons themselves: Windows keeps that area for its own
buttons ([Title bar customization](https://learn.microsoft.com/en-us/windows/apps/develop/title-bar)).
The title bar's title follows the surface after a jump, as the window's title does.
A surface may name its own window instead, through the window it renders in: a click
demo's window reads the demo's file name, such as `features.demo.html`, so several
demo windows can be told apart in the taskbar. In the main window, and in a tab no head
names, the surface title stays.

Both toggles are icon-only and drawn by the desktop head alone. **Keep on top** keeps
the window in front of other windows, which a browser tab cannot do. **Remember this
window** marks this one window to reopen at the next start (§5); a window opened under
no window key, such as a web harness tab or a loopback page, draws it nowhere. Their
look, placement and target size are the design chapter's
([shell header](../../design/interaction-guidelines.md#shell-header)).

No surface draws a close of its own in a popped-out window: the OS close button closes
it. The window hands its surface no close callback, so a takeover's ✕ does not render
there.

### 5. Each window has its own view state; closing the main window hides it to the tray

```meta
```

Each window has its own view state. `WindowStateLifetime` becomes `Scoped` in the MAUI
head, the same as the web harness. Data and change signals stay process-wide singletons,
so a task saved in one window reloads in the others.

Closing the main window with ✕ or Alt+F4 flushes the navigation and window-bounds stores
and hides the window to a notification-area icon. The process and the MCP listener keep
running, and popped-out windows stay open. The
[runtime view](../06-runtime-view.md#main-window-close-hide-and-quit) draws the states.

- **The tray icon's menu** has **Open Backlog** and **Quit**. Double-clicking the icon
  restores the main window.
- **Quit** flushes the stores, closes every window and ends the app. Sign-out, shutdown
  and an MSIX update end it too.
- **A hidden main window comes back** on a plain second launch, a `backlog://` link, a
  toast press, or **Show in main window**.
- **The first hide** shows a one-time toast saying Backlog is still running.

Two per-machine settings sit on the MCP server settings page:

- **Keep running in the tray when closed** is on by default. Turned off, closing the main
  window quits the app again.
- **Start Backlog when I sign in** is off by default. It uses an MSIX `StartupTask`, and a
  start at sign-in opens straight to the tray with no window. An unpackaged build (Debug
  and Aspire) disables the switch with the note "Available in the installed app". When
  Windows reports the task disabled by the person or by policy, the switch is disabled
  and says to change it in Task Manager's Startup apps.

By default nothing reopens on the next start. A person opts in one window at a time: the
**Remember this window** toggle in a popped-out window's title bar (§4) marks that window
**remembered**.

A remembered window reopens on the next start, after the main window. It shows the
surface and query it showed when the app quit, after any jump or scope change. It opens
at its own last bounds, maximised if it was, moved onto a connected monitor.

- **Quitting the app keeps it remembered.** Quit is not a choice about the other
  windows.
- **Closing that window forgets it.** So does **Show in main window**, and so does
  pressing **Remember this window** again.
- **A surface the catalog no longer offers is skipped,** and its remembered window is
  dropped.
- **A missing, corrupt or older store opens nothing extra,** and never holds up the main
  window.

A window that is not remembered keeps the placement it had before: each surface
remembers the size and position of its last popped-out window, and the next pop-out of
that surface opens there. Each surface also remembers whether its windows were kept on
top, so the next one opens kept on top too. All three live in `shell-windows.json`: the
per-surface bounds stay under `surfaces`, unchanged, and the kept-on-top surfaces
(`onTop`) and the remembered windows (`remembered`) each get a section of their own
beside it.

### 6. The route is `/window/{surfaceId}`, with the query keys the surface registered

```meta
```

A popped-out window renders `/window/{surfaceId}`. The query takes the keys the surface
registered:

| Key | Surfaces | Opens |
|---|---|---|
| `plan=<tag>` | Tasks, Roadmap, Board | Filtered to that plan chip. |
| `entry=<id>` | Tasks | That entry in its editor, widening the window's scope to the entry's repository when the entry is outside it. |
| `chapter=<path>`, optional `scope=<owner/name>` or `scope=brain` | Devbook | That chapter of that repository, or that Brain note when `scope=brain` (ADR 0027). Without `scope`, the window's repository scope. |
| `repo=<owner/name>` or `repo=brain`, `page=<path>`, `demo=<path>`, optional `place=<address>` | Devbook demo (`devbook-demo`) | The demo `demo` names, only when it is one the Domain page `page` offers in that repository, at `place` when the demo names it, else at its first place. The repository key is `repo`, not `scope`: the window's scope chips rewrite a surface's `scope`, and a demo belongs to its page, not to the window's scope. |

### 7. The surfaces are served as web pages, opened by `open_window` and `backlog://`

```meta
```

**The web harness opens the route in a new browser tab.**

**The installed desktop app serves `/window/{surfaceId}` as an interactive web page** on
its existing loopback MCP listener (ADR 0012 §1), for Claude Desktop's browser pane. A
web link carries a single-use token, minted by the MCP tool and valid for 10 minutes. The
first load exchanges it for a cookie scoped to that loopback origin.

**A new MCP tool, `open_window(surface, plan?, entry?, chapter?, scope?, target)`.**
`surface` must be a registered id. `target: "desktop"` opens a native window;
`target: "web"` returns a tokenized link and opens nothing. Both answers also carry the
matching `backlog://window/{surfaceId}?…` link.

**A `backlog://` protocol is registered for the installed app.** Activating
`backlog://window/{surfaceId}?plan=…&entry=…&chapter=…&scope=…` opens a native window on
that surface in the running app. A `backlog://` link carries no token, so it stays valid
in a file read days later. Bots write it into briefs and digests, and mint a web link
only in a live session.

**No feature flag.** Pop-out, the routes and the MCP tool are always available. A
surface's own feature flag still hides it everywhere the catalog is read (§1).

**Amended 2026-11-11 by local ADR 0058 §4.** `open_window` and the link tokens it mints
need the `ui:open` scope, so only a grant holding it can open a window or mint a web
link. The cookie a link buys expires after 8 idle hours
rather than living as long as the app runs: each request it admits slides it, and a
page whose circuit is connected is never idle. A page asked for on an expired cookie
answers 401 with a page asking for the window to be opened again. The app logs every
link `open_window` mints with the surface, the caller and the token's expiry, never
the token.

## Consequences

```meta
```

Positive:

- **Two surfaces can be read at once** without side-by-side panes inside a window: the
  Devbook in one window, the Roadmap in another, Tasks in the main one.
- **A new module's screen is the module's change alone.** It registers a `ShellSurface`
  and appears in the header, in a window, on the web, in the tool and behind a link.
- **Agents and bots can show the person a surface.** A finished plan links straight to
  its tasks, a brief to the entry or the Review pane, a digest to a Brain note.
- **Jumps stop being shell plumbing.** `ISurfaceNavigator` replaces the callbacks `Home`
  passes each pane.

Negative:

- **`WindowStateLifetime` turning `Scoped` is the riskiest change.** A root-resolved
  worker that holds window state becomes a captive dependency. The plan audits them and
  turns scope validation on in Debug.
- **Exclusivity is no longer free.** The enum kept a takeover from coexisting with the
  main view by construction; now the group field and the catalog keep it, and a test has
  to.
- **The loopback listener serves interactive pages.** It grows from an MCP endpoint into
  a Blazor Server host for the browser pane, guarded by a token and a cookie besides
  ADR 0012's `Origin` check.
- **Places that assume one window must change**: the single notification-centre
  listener, and the `FirstOrDefault()` window lookups behind app notifications and the
  Brain folder picker.
- **The app outlives its main window.** A session keeps the `backlog` tools after the
  window closes, and the head owns a tray icon, a second-launch redirect and a startup
  task that the plan builds and has to test by hand.
- **A remembered window needs an identity that outlasts the run.** It keeps its window
  key across starts, and it reports every jump and scope change to the store, so it
  reopens on what it showed.
- **The title-bar toggles leave the Blazor component library.** They are MAUI controls
  in the head, which no test project references, so a unit model of the caption and a
  check with Accessibility Insights replace their bUnit tests.

Neutral:

- **Only a window the person remembered reopens at start.** By default nothing does, and
  each surface keeps only its last window's bounds and whether it was kept on top.
- **The phone is unchanged.** This record is about the desktop shell and the pages it
  serves.

## Rejected

```meta
```

- **Side-by-side panes inside one window.** ADR 0022 and its amendments removed them,
  and the repository owner did not want them back.
- **One window per surface, focused on a second ⧉.** A person may want the same surface
  twice, on two plans or two chapters; every click opens another window.
- **Shift+click or a context menu to pop out.** Neither is discoverable, and a button on
  hover and focus reaches keyboard users too.
- **Keeping the enums and listing each surface in the shell.** Every window, page, tool
  and link would need its own copy of the list, and a module's screen would stay a shell
  edit.
- **Restoring the whole window layout at start, automatically.** A layout of several
  windows across monitors that changed is more often wrong than right, and a window
  popped out for a minute is not one a person wants back tomorrow. The narrower answer
  is accepted instead: a person remembers the windows they want back (§5), so nothing
  reopens on a guess.
- **A remembered window that stays remembered after it is closed.** A window the person
  closed would come back unasked at the next start. Closing it forgets it; only
  **Remember this window** keeps a window across a quit.
- **Tokens in `backlog://` links.** A 10-minute token is dead in a digest read the next
  morning. The protocol opens only the installed app, so it needs none.
- **A feature flag for pop-out.** A window shows only a surface the catalog already
  offers, so the surface's own flag already decides where it appears; a second flag
  would only hide a way to reach what is on.
- **The toggles among the system caption buttons.** Windows keeps the caption buttons'
  area for its own buttons, so nothing can be added between them.
- **A title bar drawn by Blazor, merged with the slim header.** The toggles would stay
  library components, but the drag and passthrough regions would have to be re-sent on
  every layout and DPI change, and no source shows WebView2's non-client regions
  working in the WinUI `WebView2` MAUI hosts. The repository owner also asked for the
  toggles beside the caption buttons, not a merged header.
- **A surface's own ✕ in a popped-out window.** It repeated the OS close button beside
  it.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Amended §1, §4 and §6 for the click demo's window, `devbook-demo` (PR #2842): a surface opened only from content is not offered in the header, a surface may title its window (the demo's file name), and the demo's `repo`, `page`, `demo` and `place` keys. | The repository owner wants a demo beside its chapter in a window of its own, told apart by its file name; the record lagged the code. |
| 2026-12-03 | §4: the pop-out trigger and the slim header's contents moved to the shell header's design chapter. | A record keeps the architecture only; the window's layout is the shell header's, and no bounded context owns the shell. |
| 2026-11-11 | Amended §4: **Keep on top** and **Remember this window** move from the slim header into the popped-out window's native title bar, beside the caption buttons, and no surface draws a close of its own in a window. | The repository owner wants the toggles beside the system buttons and no second ✕ under the OS one. |
| 2026-11-11 | Amended §7 by local ADR 0058: `open_window` and its link tokens need the `ui:open` scope, the link cookie expires after 8 idle hours, and every minted link is logged. | Any holder of the shared MCP token could mint a link to full UI access for as long as the app ran. |
| 2026-11-10 | Amended §5: closing the main window hides it to the tray and keeps the process and the MCP listener running; the tray's **Quit** quits, and two per-machine switches choose keep-alive and start at sign-in. | Closing the window stopped the MCP listener, so every session lost the `backlog` tools until Backlog was opened again. |
| 2026-11-04 | Amended §5: a person can remember a popped-out window, which reopens on the next start at its own bounds; closing it forgets it. | The repository owner wants chosen windows back after a restart without the app guessing a whole layout. |
| 2026-11-04 | §4 and §5 gain a **Keep on top** toggle, remembered per surface, kept apart from **Remember this window**. | A Tasks window docked on a side monitor was covered by other windows, and two toggles on one glyph would read as one control. |
| 2026-10-29 | §7's link-token cookie is `Secure` as well as HttpOnly and SameSite=Strict. | A browser holds loopback to be a secure context, so the cookie still works there. |
| 2026-10-29 | Accepted. | The plan built every part, and the four Rejected reasons held against what it built. |
| 2026-10-28 | Proposed: modules register `ShellSurface`s in one catalog, any surface pops out into its own windows, and the loopback listener, `open_window` and `backlog://` open them. | A person wants two surfaces at once without side-by-side panes, and the bots need links that open a surface. |
