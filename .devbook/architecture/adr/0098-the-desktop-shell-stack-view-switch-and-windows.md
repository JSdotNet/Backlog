# ADR 0098: The desktop shell: stack, view switch and windows

```meta
date: 2026-12-28
related: [".devbook/architecture/09-architecture-decisions.md", ".devbook/architecture/02-constraints.md", ".devbook/architecture/04-solution-strategy.md", ".devbook/architecture/06-runtime-view.md#main-window-close-hide-and-quit", ".devbook/architecture/10-quality-requirements.md#opening-a-devbook-page-delays-a-press-in-work-by-at-most-200-milliseconds", ".devbook/design/interaction-guidelines.md#shell-header", ".devbook/design/interaction-guidelines.md#workspace-panes", ".devbook/design/interaction-guidelines.md#group-shape-says-cardinality", ".devbook/design/interaction-guidelines.md#save-timing-and-debounce", ".devbook/design/component-libraries.md", ".devbook/design/accessibility.md#target-sizes-and-text", ".devbook/domain/work/features.task.md#search-filter-and-organize", ".devbook/domain/work/features.task.md#board-view", ".devbook/domain/work/features.plan.md#reading-and-rescheduling-on-a-timeline", ".devbook/domain/calendar/features.md#calendar-view", ".devbook/domain/events/features.md#events-pane", ".devbook/domain/insights/features.md#personal-productivity-dashboard", ".devbook/domain/sessions/features.md#session-inventory", ".devbook/domain/sessions/features.md#in-progress-by-task", ".devbook/domain/inbox/features.md#incoming-queue", ".devbook/domain/factory/features.md#in-the-devbook", ".devbook/domain/factory/requirements.md#factory-map", ".devbook/domain/devbook/requirements.md#repository-devbook-areas", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#1-the-server-lives-in-the-desktop-process-on-loopback", ".devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md", ".devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md", ".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md", ".devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md", ".devbook/architecture/adr/guidelines/0004-solution-structure.md#deviations-and-gaps", ".devbook/domain/brain/requirements.md#requirement-setting-up-the-brain-leaves-its-window-open", ".devbook/domain/devbook/requirements.md#requirement-settings-followed-from-a-devbook-window-opens-in-the-main-window", ".devbook/domain/devbook/requirements.md#requirement-a-result-opens-in-its-own-devbook"]
c4: [backlog.desktop, backlog.desktop.shell]
c4-touches: [backlog.mobile, backlog.cloud, backlog.desktop.inbox, backlog.desktop.devbook, backlog.desktop.work, backlog.desktop.sessions, backlog.desktop.insights, backlog.desktop.factory, backlog.desktop.devPc, backlog.desktop.mcp]
```

The desktop channel is a .NET MAUI Blazor Hybrid app: Razor components in WebView2 inside the
WinUI 3 head. Its shell shows one **main view** or one **takeover** per window, and each module
brings its screens as **surfaces** registered in one catalog. Any surface can open in OS windows
of its own, through the `open_window` tool or from a `backlog://` link, and any but Dev PCs as a page on
the app's loopback listener. The Devbook opens only in windows, and the Brain, Events, the Calendar,
Insights and Dev PCs each only in one. Closing the main window hides the app in the notification area.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built, with the two decisions of
2026-12-25: the Devbook and the Brain in their own windows (§2 to §7, §9, §10), in plan
`devbook-brain-windows`, and the Factory page's move into the Devbook (§4, §7, §9, §10). Built
2026-12-28: the Devbook and Brain windows show the served page (§7, §10). Two other decisions of
2026-12-28 are not yet built. Dev PCs is one window that is never served (§2, §3, §6, §7, §9, §10);
today the header links to a second app (ADR 0103). Events, the Calendar and Insights each open only in
one window of their own (§2 to §7, §9, §10). Today the Calendar is a view of the main window, and
Events and Insights are takeovers in it. Each also pops out into any number of windows, drawn in
process, and `open_window` takes no `event`. A **local** decision; every bare ADR number below means
the local one.

## Context

```meta
```

This record merges ADR 0001 (the desktop stack), 0022 (one main view picked by a view switch) and
0043 (a surface can open in its own window).

**The stack must be startable and testable like the rest of the system** while it stays
local-first (chapter 2): content on the local disk, native background workers holding local
credentials, full offline use. Plain WinUI 3 has no Chromium surface for Playwright and no Aspire
resource of its own. A browser app sandboxes storage and cannot host the workers.

**Several screens read the same tasks.** The Board and the Roadmap are readings of
the work, not places beside it. Side-by-side panes inside one window left each reading a slice of
the screen, and the repository owner did not want them.

**A person still wants two screens at once,** and agents need a link that shows the person a
screen. A second OS window answers both without side-by-side panes.

**A screen listed in the shell is a shell edit.** While the shell named every surface in an enum,
a module's new screen changed the shell, and every way to open a surface would have repeated the
list.

## Decision

```meta
```

```mermaid
flowchart LR
    Modules["Module .UI projects"] -- "register ShellSurface" --> Catalog["ISurfaceCatalog"]
    Catalog --> Home["Home: main view or takeover"]
    Catalog --> Window["SurfaceWindow (/window/{surfaceId})"]
    Catalog --> Web["Loopback page (/window/{surfaceId})"]
    Catalog --> Tool["open_window"]
    Catalog --> Link["backlog:// activation"]
    Tool -- "target: desktop" --> Window
    Tool -- "target: web" --> Web
    Link --> Window
```

### 1. The desktop channel is .NET MAUI Blazor Hybrid

```meta
```

`Backlog.Desktop` is a MAUI head on Windows, the WinUI 3 head, rendering `Backlog.Desktop.UI`'s
Razor components in WebView2. It runs as a full native process, so local files, background
workers and offline use hold as they would in plain WinUI 3. Interactive elements carry stable
`id` and `data-testid` attributes.

- **Aspire registers the head** as the explicit-start `desktop` resource, a `dotnet run` process,
  so a machine without the MAUI workload still starts the rest.
- **Playwright drives the same components** in `desktop-web-harness`, which hosts
  `Backlog.Desktop.UI` in a browser.
- **A Debug build opens WebView2's remote debugging port,** so the running app can be read over
  CDP (`.agents/skills/diagnose.md`).
- **A Release build is packaged as MSIX;** a Debug build runs unpackaged.
- **Every drag is built on pointer events.** WebView2 aborts a native HTML5 drag about five
  milliseconds after it opens, so a library built on drag events cannot run in the head
  ([component libraries](../../design/component-libraries.md)).

### 2. A module registers its surfaces in one catalog

```meta
```

A module's `.UI` project registers a `ShellSurface` (`Backlog.SharedKernel`) in the container, as
it registers a `SettingsSection`. `ISurfaceCatalog` holds them, views first and each group by
`Order`, and leaves out a surface whose feature is off unless its `WhileOff` says what it is then.

| Field | Holds |
| --- | --- |
| `Id` | A stable lower-case string, such as `devbook`: what a route, the tool and a link name. A second registration of one id is refused. |
| `Title` | Its name in the header and in its window's title. |
| `Group` | `View` or `Takeover` (§3). |
| `Order` | Its place within its group, lowest first. |
| `Component` | The component that renders it. |
| `FeatureKey` | The feature it is offered behind, or none. |
| `WhileOff` | What the id opens while that feature is off, or none. Only the Atlas has one: the Brain's own atlas, in one window (§6). |
| `QueryKeys` | The query keys it accepts (§9). |
| `EscapeCloses` | Whether Escape closes it, false for a surface that keeps Escape for its own keys. |
| `Window` | What its window is: only one or many (§6), with or without repository chips and **Show in main window**, whether it shows the page the listener serves or is drawn in process (§10), and whether it shows one repository of its own and reads no tasks. |
| A never-served mark | That no browser may show the surface: the listener refuses its page and `open_window` gives no web link (§10). Only Dev PCs has it. A surface without it can open on the web, also when its window is drawn in process. |

A module that renamed or moved a surface registers an `OlderSurfaceId` beside it: the retired id, the
query a request must carry to be read that way when the id is still in use, and what it opens now. The
catalog reads it only while the surface is offered and its feature is on.

`Home`, `SurfaceWindow`, the loopback pages, `open_window` and `backlog://` activation all read
this one catalog, so a module's new screen needs no shell edit. The id `proposals` is reserved for
the proposal queue's Review pane and answers "not available" until it registers.

A surface opened only from content, such as a click demo's window or the agent request window,
registers like any other but is never offered in the header: the shell's `PlacedTakeovers` list
leaves it out of the header's groups, and it opens on the thing it shows.

The Devbook, `devbook`, and the Brain, `brain`, are two surfaces. The header offers each of them, and
Events, `events`, the Calendar, `calendar`, Insights, `insights`, and Dev PCs, `dev-pcs`, through a
control that opens a window (§6). All six register as takeovers without **Show in main window**, and
the main window never shows such a takeover.

### 3. One main view, always; a takeover hides it

```meta
```

A window's workspace shows exactly one **view** surface: Goals, Tasks, Board, Roadmap or
Changes. A view is never closed, only replaced by another view; pressing the pressed one changes
nothing, and neither Escape nor a resize closes it. Tasks is what the shell opens on when nothing
was remembered, and a view the catalog stops offering falls back to Tasks.

A **takeover** surface — the Inbox, Sessions, Pull requests and the rest — hides the
workspace and keeps the main view underneath, so closing it shows that view as it was. One takeover
at a time. Escape closes a takeover unless it registered `EscapeCloses: false`, as the Inbox does,
whose Escape leaves triage. Routing an Inbox item reloads the task list's data and changes neither
the view nor the takeover. The header's groups, order and ways back are the
[shell header](../../design/interaction-guidelines.md#shell-header)'s. The shell has no side panes.

The Devbook, the Brain, Events, the Calendar, Insights and Dev PCs are neither view nor takeover of the
main window. They open only in windows of their own, in the same install and process.

### 4. The shell's choices are stored as surface ids, and older names still read

```meta
```

`shell-navigation.json` holds `lastView` and `lastSurface` as surface ids, written on every change,
beside choices a surface keeps, such as `boardColumns` and `calendarPlansShown`.
`ShellNavigationStore` reads an older file into this shape, so no path brings back a retired one:

| The file holds | It reopens as |
| --- | --- |
| No `lastView` | The Tasks view |
| `lastSurface: Roadmap` | The Roadmap view, over the workspace |
| `lastView: calendar`, or its older name `Calendar` | The Tasks view |
| Any other `ShellView` member name, `InProgress` included | That view's id; `InProgress` reads as `goals` |
| `lastSurface` of `devbook`, `factory`, `events`, `insights` or `dashboard`, or the older name `Dashboard` | No takeover: the last main view |
| Any other `WorkspaceSurface` member name | That takeover's id; `Workspace` reads as no takeover |
| An id no surface offers | The workspace, on the stored view or Tasks |

The retired names are kept as a read-only map, never written again. The Atlas's stored way back to
Events or Insights reads as the workspace.

**`factory` is an older name wherever an id is read.** The Factory page is a tab of the Devbook
(ADR 0094 §23), so `factory` reads as `devbook` with `tab=factory`: in `/window/factory`,
`backlog://window/factory`, `open_window` and a remembered window (§7). It opens a new Devbook window
on that tab.

- **When the link names no repository,** the window asks for one, then shows the tab.
- **While the `factory` flag is off,** `factory` is an id no surface offers.

**The Brain was a mode of the Devbook,** so `devbook` with `scope=brain` reads as `brain` in the same
places.

### 5. A jump goes through the navigator of its window

```meta
```

A surface jumps to another, as "Open task" or "Open in Devbook" do, through the
`ISurfaceNavigator` scoped to its window: `Show(surfaceId, query)`. The jump stays in the window it
was clicked in, and that window's title follows, with these exceptions:

| The jump goes to | It opens |
| --- | --- |
| A repository chapter, from any surface outside the Devbook | A new Devbook window |
| A Brain note, from any surface outside the Brain | The one Brain window |
| A task, from the Brain, the Calendar or an event | The main window |
| A Talk note, from an event | The main window, on the Inbox |
| **See usage**, from Sessions | The one Insights window, on its Sessions tab |
| **All sessions**, from Insights | The main window, on Sessions |
| The Atlas, from the Brain | The one Atlas window |
| Settings, from any popped-out window | The main window |

Settings is a page of the main window and no surface. A popped-out window therefore stops the link
to it and hands its address to the main window, because Settings' way back leads to the main
window's shell and would leave two of them.

So a task, a roadmap plan, the Inbox, an event, the weekly review and the Atlas each keep their own
window when they open a chapter or a note.

### 6. Any surface pops out, as often as asked

```meta
```

Any registered surface opens in another OS window from the main window, each press another window,
so one surface can be open in the main window and in several of its own. The exceptions are listed
below. The trigger and the
popped-out window's slim header are the
[shell header](../../design/interaction-guidelines.md#shell-header)'s.

- **The Devbook** opens another window at each press too, but only ever in windows. A window opened
  without a repository asks for one, and shows one repository at a time.
- **The Brain has one window.** Every way in opens it, or brings it forward when it is open.
- **The Atlas opened from the Brain has one window,** opened or brought forward the same way, on the
  Brain. While `atlas-lobes` is off it draws the Brain alone, and the header offers no Atlas.
- **Events, the Calendar and Insights have one window each,** opened or brought forward the same way.
  The header hides Events while its flag is off. Escape closes none of the three. The Calendar's and
  Insights' windows have repository chips of their own, and the Events window has none.
- **Dev PCs has one window,** opened or brought forward the same way. It has no repository chips and
  sits behind no feature flag.
- **Show in main window** is not offered in a Devbook, Brain, Events, Calendar, Insights or Dev PCs
  window, nor in the Atlas's while `atlas-lobes` is off.

The desktop head draws two icon-only toggles as native controls in the trailing content of MAUI's
`Window.TitleBar`, left of the caption buttons, which the system still draws: **Keep on top**, and
**Remember this window** (§7). A host with no OS windows draws neither. No surface draws a close
of its own in a popped-out window: the window hands it no close callback, and the OS close button
closes it.

The title bar's title follows the surface. A surface may name its own window instead, through the
window it renders in: a click demo's window reads the demo's file name, such as
`features.demo.html`, so several demo windows can be told apart in the taskbar. In the main window,
and in a tab no head names, the surface title stays.

### 7. Each window keeps its own view state, and a window reopens only when remembered

```meta
```

`WindowStateLifetime` is `Scoped` in both heads: one scope per MAUI window, and one per circuit in
the harness and in a served window, where a reload starts with new view state. Data and change signals
stay singletons, so a task saved in one window reloads in the others. A Debug build validates scopes, so a captive dependency fails at start. All windows share one
UI thread, but the pages of the Devbook, Brain and Events windows render off it (§10).
The [quality scenario](../10-quality-requirements.md#opening-a-devbook-page-delays-a-press-in-work-by-at-most-200-milliseconds)
holds what an open window costs a press in Work.

Nothing reopens by default. **Remember this window** marks one popped-out window to reopen at the
next start, after the main window, on what it last showed and at its own last bounds. Quitting
keeps it remembered; closing the window, **Show in main window** or a second press of the toggle
forgets it. A remembered surface the catalog no longer offers is dropped, unless its id is an older
name (§4), and a missing or corrupt store opens nothing extra. A window not remembered opens where
its surface's last window stood, kept on top if that one was. A saved setup run is the one other way
back: after its restart Windows opens Backlog on the Dev PCs window (ADR 0103 §2).

A remembered Calendar or Insights window reopens on the repository chips last pressed in it. One not
remembered starts on the main window's last scope.

`shell-windows.json` holds the per-surface bounds under `surfaces`, the kept-on-top surfaces under
`onTop`, and the remembered windows under `remembered`. A window remembered as `factory` reopens as a
Devbook window on the Factory tab, at its own bounds. One remembered as the Devbook on the Brain
reopens as the Brain window. The `factory` entries under `surfaces` and `onTop` are dropped.

### 8. Closing the main window hides it in the notification area

```meta
```

Closing the main window flushes the navigation and window stores and hides it to a tray icon; the
process, the MCP listener and the popped-out windows keep running. The tray's **Quit**, sign-out,
shutdown and an MSIX update end the app. A second launch, a `backlog://` link, a toast press or
**Show in main window** brings the main window back. The states are drawn in the
[runtime view](../06-runtime-view.md#main-window-close-hide-and-quit).

Two per-machine switches on the MCP server settings page govern it: **Keep running in the tray
when closed**, on by default, and **Start Backlog when I sign in**, off by default, an MSIX
`StartupTask` that starts straight to the tray and is disabled in an unpackaged build. When Windows
reports the startup task disabled by the person or by policy, the switch is disabled and points to
Task Manager's Startup apps.

### 9. A window's route is `/window/{surfaceId}`, with the keys its surface registered

```meta
```

A popped-out window renders `/window/{surfaceId}`, and the query takes only the keys its surface
registered. Among them:

| Key | Surfaces | Opens |
| --- | --- | --- |
| `plan=<tag>` | Tasks, Board, Roadmap | On that plan. |
| `entry=<id>` | Tasks | That entry in its editor, widening the window's scope to its repository. |
| `event=<id>` | Events (`events`) | That event in its editor, in the one Events window. |
| `tab=<id>` | Insights (`insights`) | On that tab, in the one Insights window. |
| `page=<id>` | Dev PCs (`dev-pcs`) | On that page, in the one Dev PCs window. |
| `chapter=<path>`, optional `scope=<owner/name>` | Devbook | That chapter in that repository. |
| `tab=<id>`, optional `scope=<owner/name>` | Devbook | That tab in that repository: one another context supplies, such as `factory`, or the Devbook's own `quality`. An id for a tab not offered there opens the Devbook as it would open without the key. |
| `chapter=<path>` | Brain (`brain`) | That Brain note (ADR 0092 §9), in the one Brain window. |
| `scope=<owner/name>` or `scope=brain` | Atlas (`atlas`) | On that repository or the Brain alone. |
| `repo=<owner/name>` or `repo=brain`, `page=<path>`, `demo=<path>`, optional `place=<address>` | Devbook demo (`devbook-demo`) | The demo `demo` names, only when it is one the Domain page `page` offers in that repository, at `place` when the demo names it, else at its first place. The repository key is `repo`, not `scope`: the window's scope chips rewrite a surface's `scope`, and a demo belongs to its page, not to the window's scope. |

A Devbook window opened without `scope` asks for a repository, then shows the chapter or tab in it.

### 10. The surfaces are served as web pages, opened by `open_window` and `backlog://`

```meta
```

- **The web harness** opens a pop-out in a new browser tab. It shows Dev PCs too, over simulations that
  install nothing.
- **The installed app serves `/window/{surfaceId}`** as an interactive server page on its loopback
  MCP listener (ADR 0093 §1), and no other page of the shell. It refuses
  the page of a surface marked never served (§2), which is `dev-pcs`. A web link carries a single-use
  token valid for 10 minutes; the first load exchanges it for an HttpOnly, `Secure`,
  SameSite=Strict cookie, which expires after 8 idle hours. A refused load answers 401 with a page
  asking for the window to be opened again.
- **`open_window(surface, target, plan?, entry?, event?, chapter?, tab?, scope?)`** refuses a surface or a
  key the catalog does not offer, a `scope` given without `chapter` or `tab`, and `chapter` given
  with `tab`. For `brain`, `chapter` goes without `scope`. `target: "desktop"` opens a native window,
  or brings forward the open window of a surface that has only one, and says whether one opened;
  `target: "web"` returns a tokenized link and opens nothing, and refuses a surface marked never
  served. Both answers carry the matching
  `backlog://window/{surfaceId}?…` link. The tool needs the `ui:open` scope, and every minted link is
  logged without its token (ADR 0093 §11).
- **The installed app registers the `backlog` protocol.** A `backlog://window/…` link opens a
  native window in the running app, or brings forward the one a single-window surface has open.
  It carries no token, so a brief or a digest read days later
  still opens it. `backlog://open` shows the main window and opens no other.
- **No feature flag** gates pop-out, the routes or the tool. A surface's own flag decides what the
  catalog offers under its id, as §2 says.

**The Devbook, Brain and Events windows show the served page.** Their pages render on a circuit, off the UI
thread. The window stays the app's own: its title bar and toggles, its bounds, whether it is
remembered, and the one Brain and the one Events window. Every other window keeps drawing its surface
in process.

- **Events is served for its edits, not for speed:** an edit in a served window survives a sign-out
  ([ADR 0101 §1](0101-events-its-own-context-and-its-map.md#1-events-is-a-bounded-context-for-knowledge-events-only)).
- **Dev PCs is always drawn in process,** because it is never served.
- **The Calendar and Insights are drawn in process.** One of them is served only once it is measured
  holding up a press in Work for longer than the
  [limit of 200 milliseconds](../10-quality-requirements.md#opening-a-devbook-page-delays-a-press-in-work-by-at-most-200-milliseconds).

```mermaid
stateDiagram-v2
  [*] --> Waiting: the listener is still starting
  [*] --> Served: the listener has its port
  [*] --> InProcess: the port is taken
  Waiting --> Served: the listener has its port
  Waiting --> InProcess: the port is taken, or 10 seconds pass
  Served --> Served: the port changes, the cookie expired, or the person reloads
  Served --> InProcess: the listener stops, or the page fails twice
```

- **A window always opens.** Without the listener it shows the same surface in process, and stays so
  until it closes, because a swap would lose what is being read.
- **The page names its window** by a key in its address. The listener follows the key only while that
  window is open. The page then reports to the app's own windows. Any other page is a browser tab.
- **Each load gets a new single-use token,** so the app starts every load of the window's own page.
  A reload is cancelled, and the app then loads the page on what the window last reported: its
  repository, and the page or tab a
  [remembered window](../../domain/devbook/requirements.md#requirement-a-window-remembers-what-it-last-showed)
  would reopen on.
- **A page fails** when it does not load, when it does not report what it shows within 10 seconds, when
  it goes to another window address before it reported, or when its WebView2 process ends. A load that
  a reload broke off is loaded again, up to ten times in a row, and is no failure. A page that reports
  clears an earlier failure, except that two processes ending within a minute always count as two.
- **The window shows no other site.** A link to one opens in the system browser.

## Why

```meta
```

- **One stack runs, tests and ships the desktop:** Aspire starts it, Playwright drives its
  components, and the WinUI head keeps every native guarantee. The mobile channel is MAUI too.
- **A view is a reading, not a place.** Exactly one is on screen, so the shell can never render
  empty, and a new reading costs one registered surface.
- **A takeover is somewhere a person goes and comes back from,** with the view waiting underneath.
  Triage reads full width.
- **A second window gives two screens at once** without side-by-side panes inside a window.
- **A chapter is read beside the work it describes,** so the Devbook and the Brain leave the main view
  alone. A person compares chapters and repositories, so each Devbook press is another window. The
  Brain is one person's one set of notes, so it has one window.
- **The Calendar, Events and Insights are read beside the work too,** so opening one leaves the main
  view in place. Each shows one person's one calendar, list of events or dashboard, so it has one window.
- **Dev PCs sets up this one PC,** so it has one window. It is never served, because a web page would put
  its install buttons in front of an AI session.
- **One catalog keeps every way in agreeing:** the header, a window, a page, the tool and a link.
- **A stored name is never rejected:** an older file still opens on a screen the main window shows.
- **A `backlog://` link stays valid** because the protocol opens only the installed app; a web
  link must be short-lived because the listener serves full UI access.
- **The app outlives its main window,** so a session keeps the `backlog` tools after the window
  closes.

## Rejected

```meta
```

| Option | Why not |
| --- | --- |
| Plain WinUI 3 | No Playwright, and only a generic executable in Aspire. |
| A standalone Blazor WebAssembly PWA | Sandboxed storage and no native background workers. |
| Board or Roadmap as side panes | They would sit beside the list they replace. |
| Board or Roadmap as takeovers | Escape would close the person's working view. |
| Side-by-side panes inside one window | Each reading had a slice of the screen; the owner removed them. |
| Keep the surface enums and list each surface in the shell | Every window, page, tool and link would repeat the list. |
| Reject or reset an older `shell-navigation.json` | The person loses the screen they left. |
| One window for every surface, focused on a second press | A person may want one surface twice, on two plans or two chapters. Only the surfaces §6 names have one window. |
| The Devbook as a takeover that can also pop out | Every chapter opened from a task replaced the view the person was working in. |
| Events, the Calendar or Insights in the main window, with a pop-out beside it | Opening one replaces the view the person was working in. |
| One Devbook window that switches between the Brain and repositories | Following a link out of a note replaced the note. |
| Restore the whole window layout at start | A layout across changed monitors is more often wrong than right. |
| A remembered window that stays remembered once closed | It would come back unasked. |
| Tokens in `backlog://` links | A 10-minute token is dead in a digest read the next morning. |
| A feature flag for pop-out | The surface's own flag already decides where it appears. |
| The toggles among the caption buttons | Windows keeps that area for its own buttons. |
| A title bar drawn by Blazor | Drag regions would be re-sent on every layout and DPI change. |
| A surface's own ✕ in a popped-out window | It repeats the OS close button. |
| Serve every window from the listener | Only a Devbook window was measured holding up a press. Events is served for its edits (§10). |
| Serve Dev PCs as a page, like any other surface | An AI session with the link would have a page with install buttons. |
| An error in the window when the listener has no port | The surface can still be drawn in process. |

## Consequences

```meta
```

- **The MAUI workload, Blazor Hybrid wiring and WebView2 are moving parts** plain WinUI 3 did not
  have.
- **End-to-end tests run the components in a browser, not the head.** The title-bar toggles, the
  tray and the startup task are MAUI code no test project references, checked by a unit model and
  by hand.
- **Exclusivity is no longer free.** The group field and the catalog keep one view or one takeover
  on screen, and tests have to.
- **A scoped window state can be captured** by a root-resolved worker; Debug scope validation
  catches it at start.
- **The loopback listener serves interactive pages,** guarded by a token and a cookie besides
  ADR 0093 §1's `Origin` check.
- **The retired enum names stay in a read map,** so an older file still reads.
- **A chapter cannot be read beside the task list in one window;** the Devbook's own window does that.
- **A restart returns to the Devbook, the Brain, the Factory tab, Events, the Calendar or Insights only
  through a remembered window.** An unremembered window of theirs does not come back. Dev PCs' returns
  the same way, or for a saved setup run.
- **Two months, two events or two dashboards cannot stand side by side,** because each surface has one
  window.
- **Most windows still share one UI thread,** the Calendar's, Insights' and Dev PCs' among them, so
  heavy work in one of them can hold up the others.
- **The Devbook, Brain and Events windows depend on the loopback listener,**
  and are drawn in one of two ways.
  A fault can show in one and not in the other.
- **A pane in those windows runs off the UI thread,** beside the main window's. A singleton it reads
  has to be thread-safe.
- **2026-12-26: a Devbook window opening the largest Domain page held up a press in Work** by 408 and
  653 milliseconds at the slowest, in two runs of 30 presses, over the limit of 200. The medians did
  not move, and the largest architecture page stayed within the limit
  ([figures](../10-quality-requirements.md#opening-a-devbook-page-delays-a-press-in-work-by-at-most-200-milliseconds)).
