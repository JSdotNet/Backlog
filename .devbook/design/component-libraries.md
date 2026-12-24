# Component Libraries

```meta
related: [".devbook/arc42/04-solution-strategy.md#technology-choices", ".devbook/arc42/adr/guidelines/0010-frontend.md", ".devbook/design/color-scheme.md#per-stack-token-mapping", ".devbook/design/content-editing.md", ".devbook/design/interaction-guidelines.md#drag-and-drop-reordering", ".devbook/design/accessibility.md#keyboard-navigation"]
```

> Research and recommendation of component libraries covering the **full**
> Backlog architecture: Desktop (.NET MAUI Blazor Hybrid, Razor in WebView2),
> Mobile (.NET MAUI Blazor Hybrid), IDE (VS Code and Visual Studio extensions), and Cloud
> (headless). The channel stacks are fixed by
> `.devbook/arc42/04-solution-strategy.md#technology-choices` and
> `.devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md`. This file
> recommends the component and library layer per channel against the product's
> needs: dark-mode-only, a shared token set, a Markdown WYSIWYG editor, and
> accessible drag-and-drop reorder. Facts about WinUI, MAUI and Fluent reflect
> published Microsoft documentation, and a claim that is a judgement call is
> marked as such. **No packages were installed.**

## Evaluation Criteria

```meta
```

| # | Criterion | Why it matters |
|---|---|---|
| EC1 | Dark-mode-only support | Product ships a single dark theme; libraries must theme cleanly to dark without fighting a built-in light default. |
| EC2 | Design-token / theming story | One logical token set must drive the Razor heads (desktop and mobile), the IDE webviews and the Visual Studio extension's WPF (see `color-scheme.md#per-stack-token-mapping`). |
| EC3 | Markdown rich-text / WYSIWYG editor | Core editing surface where Markdown is canonical (see `content-editing.md`). |
| EC4 | Accessible drag-and-drop reorder (list + tree) | Reorder of items and chapters with keyboard parity (see `interaction-guidelines.md#drag-and-drop-reordering`). |
| EC5 | Accessibility (WCAG AA) | Platform a11y semantics must be first-class (see `accessibility.md`). |
| EC6 | Maintenance / license / longevity | Prefer actively maintained, permissively licensed, first-party-aligned options. |
| EC7 | Diagrams, knowledge graphs, and charts | Flow, C4, domain, technology graph, and dashboard visualizations are core Devbook surfaces. |

EC stands for evaluation criterion. The prefix keeps EC4, the reorder criterion,
apart from the C4 model in [C4 workspaces](#c4-workspaces).

## Key Finding: Tokens Are the Shared Layer

```meta
related: [".devbook/design/color-scheme.md#per-stack-token-mapping"]
```

> **No single component library spans every channel.** Desktop and mobile share
> one: both are .NET MAUI Blazor Hybrid heads that draw Razor over
> `Backlog.UI.Components`. The VS Code webview renders web content but not Razor,
> and the Visual Studio extension renders WPF. The layer **all** channels share is
> the design-token set (`color-scheme.md`).

The **Markdown WYSIWYG editor** is the one component worth sharing between the IDE
channels. A web-based editor (TipTap, ProseMirror or Milkdown, or Monaco for raw)
can run in the VS Code webview and in the Visual Studio extension's WebView2.

## Per-Channel Recommendations

```meta
related: [".devbook/arc42/04-solution-strategy.md#technology-choices", ".devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md"]
```

### Desktop — .NET MAUI Blazor Hybrid (Razor in WebView2)

```meta
related: [".devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/design/interaction-guidelines.md#shell-header"]
```

The desktop renders its whole UI as Razor components in WebView2
([ADR 0098 §1](../arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md)), so it uses
the webview channels' rendering technology.

**Adopted: `Backlog.UI.Components`, a first-party, domain-free Razor class
library**, reviewed in the storybook. None of the candidates below was taken.
It buys what [the tokens finding](#key-finding-tokens-are-the-shared-layer)
predicted: no library theme to fight, and every component under review in one
place. The cost is that accessibility semantics, keyboard support and reorder
are the product's own work rather than inherited.

| Aspect | How the library meets it |
|---|---|
| Theming (EC1/EC2) | The product `--color-*` CSS custom properties, per `color-scheme.md#per-stack-token-mapping`; no WinUI `ResourceDictionary`. |
| Markdown editor (EC3) | Its own `MarkdownEditor` and `MarkdownLiveEditor`, per `content-editing.md`. |
| Reorder (EC4) | **Hand-rolled on pointer events**, not a drag-and-drop library: WebView2 aborts a native drag ([ADR 0098 §1](../arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#1-the-desktop-channel-is-net-maui-blazor-hybrid)). Keyboard reorder is built in, per `interaction-guidelines.md#keyboard-accessible-reordering`. |
| A11y (EC5) | ARIA within the WebView2 content; native `AutomationProperties` on the thin MAUI/WinUI 3 shell chrome. |

- **A11y (EC5):** the shell chrome is the window and title bar. Verify both with
  Accessibility Insights.
  - A popped-out window's **Keep on top** and **Remember this window** toggles
    are native MAUI controls in its title bar, outside `Backlog.UI.Components`
    (`interaction-guidelines.md#shell-header`). They are the one place the
    app's controls leave the library.
  - Each needs its UI Automation name, tooltip and toggle state checked there,
    since no bUnit test or storybook page can render them.

### Mobile — .NET MAUI Blazor Hybrid (Razor in BlazorWebView)

```meta
related: [".devbook/arc42/adr/guidelines/0010-frontend.md", ".devbook/arc42/05-building-block-view.md#mobile-app"]
```

The phone renders its whole UI as Razor components in a `BlazorWebView`, as the
desktop does. This is the permanent choice, not a fallback for a native UI:
[guideline ADR 0010](../arc42/adr/guidelines/0010-frontend.md) puts one component
library under both.

**Adopted: `Backlog.UI.Components`**, the library the desktop uses. Native MAUI
controls with the Community Toolkit were considered and not taken.

| Aspect | How the library meets it |
|---|---|
| Theming (EC1/EC2) | The same `--color-*` CSS custom properties as the desktop, from the library's `components.css`; no MAUI resource dictionary. |
| Markdown editor (EC3) | The library's own `NoteEditor`, per `content-editing.md`. |
| Reorder (EC4) | Not built. When it is, it takes the library's pointer gesture and keyboard commands, with `interaction-guidelines.md#autoscroll` in the single column. |
| A11y (EC5) | ARIA within the web view, per `accessibility.md`; test TalkBack and OS text scaling. |

### IDE — VS Code extension (TypeScript webview)

```meta
```

| Aspect | Recommendation |
|---|---|
| Base controls | **`@vscode-elements/elements`**, or **Fluent UI Web Components** for a richer set; either themes from CSS variables. |
| Theming (EC1/EC2) | Expose the product `--color-*` CSS custom properties; product dark tokens beat host theme vars on content surfaces. |
| Markdown editor (EC3) | **TipTap (on ProseMirror)** or **Milkdown** for WYSIWYG; **Monaco** for the raw-Markdown escape hatch. |
| Reorder (EC4) | **dnd-kit** (accessible, keyboard support, `@dnd-kit/sortable` + tree) preferred; **SortableJS** is lighter but weaker on built-in keyboard a11y. |
| A11y (EC5) | ARIA + `aria-live`; respect host reduced-motion/high-contrast. |

`@vscode-elements/elements` is the maintained successor to the deprecated VS Code
Webview UI Toolkit. Monaco already ships with VS Code.

### IDE — Visual Studio extension (C#, WPF)

```meta
```

| Aspect | Recommendation |
|---|---|
| Base controls | **WPF** with VS shell theming; reuse the same token set as a WPF `ResourceDictionary`. |
| Markdown editor (EC3) | Host the **shared web editor in WebView2** for parity with the other channels (recommended). |
| Reorder (EC4) | WPF `ItemsControl`/`TreeView` drag reorder + explicit keyboard Move commands. |
| A11y (EC5) | UIA/`AutomationProperties`. |

### Cloud — ASP.NET Core Minimal APIs

```meta
```

| Aspect | Recommendation |
|---|---|
| UI | **None.** Headless sync/coordination service (`.devbook/arc42/04-solution-strategy.md#thin-cloud-rich-desktop`) — no component library needed. |

## Candidate Comparison

```meta
```

Rating: ✔ strong · ◑ partial/with work · ✘ weak/absent · — n/a.

| Candidate | Channel fit | EC1 Dark-only | EC2 Tokens | EC3 MD editor | EC4 DnD reorder | EC5 A11y | EC6 Maint/License |
|---|---|---|---|---|---|---|---|
| **.NET MAUI + Community Toolkit** | (evaluated for mobile, not adopted) | ✔ (`UserAppTheme`) | ✔ (resources) | ✘ native (host web editor) | ◑ (`CanReorderItems`; keyboard manual) | ✔ (SemanticProperties) | ✔ MIT / first-party |
| **FluentUI-Blazor** | (evaluated for the Razor heads, not adopted) | ✔ | ◑ (Fluent tokens; map to product) | ✘ (no MD editor) | ◑ | ✔ | ✔ MIT |
| **MudBlazor** | (evaluated for the Razor heads, not adopted) | ✔ | ◑ (MudTheme; light-oriented defaults) | ✘ | ◑ (MudDropContainer) | ◑ | ✔ MIT |
| **Fluent UI Web Components / React** | Webview | ✔ | ✔ (design tokens) | ✘ (no MD editor) | ✘ (bring your own) | ✔ | ✔ MIT |
| **`@vscode-elements/elements`** | VS Code webview | ✔ (theme vars) | ◑ (host theme vars) | ✘ | ✘ | ✔ | ✔ MIT (maintained successor) |
| **Radix + shadcn/ui** | Webview | ✔ | ✔ (CSS vars) | ✘ | ◑ (pair with dnd-kit) | ✔ (Radix primitives) | ✔ MIT |
| **TipTap (ProseMirror)** | Editor (all via web host) | ✔ | ✔ (CSS) | ✔ (WYSIWYG, MD via config) | — | ✔ (ProseMirror) | ✔ MIT core (some pro modules paid) |
| **Milkdown** | Editor | ✔ | ✔ | ✔ (Markdown-native, plugin-based) | — | ✔ | ✔ MIT |
| **ProseMirror (direct)** | Editor | ✔ | ✔ | ✔ (max control, more work) | — | ✔ | ✔ MIT |
| **Monaco** | Raw-MD hatch | ✔ | ◑ (editor themes) | ◑ (source, not WYSIWYG) | — | ◑ | ✔ MIT |
| **dnd-kit (+ sortable/tree)** | Reorder (web) | — | — | — | ✔ (keyboard + live regions) | ✔ | ✔ MIT |
| **SortableJS** | Reorder (web) | — | — | — | ◑ (weak built-in keyboard a11y) | ◑ | ✔ MIT |
| **Mermaid** | Devbook Markdown diagrams | ✔ | ◑ (theme variables and CSS) | — | — | ◑ (SVG semantics need labels) | ✔ MIT / active |
| **AntV G6** | (evaluated, not adopted — see `#diagram-and-graph-strategy`) | ✔ | ✔ (CSS/container styling + node palettes) | — | ◑ (canvas interactions; keyboard companion list required) | ◑ | ✔ MIT / active |
| **AntV X6** | Future editable flow editor | ✔ | ✔ | — | ◑ | ◑ | ✔ MIT / active |
| **Apache ECharts** | (evaluated, not adopted — see `#diagram-and-graph-strategy`) | ✔ | ✔ | — | — | ◑ | ✔ Apache-2.0 / active |
| **diagrams.net / draw.io** | Optional full GUI diagram editor | ✔ | ◑ | — | ◑ | ◑ | ✔ Apache-2.0 / active |

## Recommendation Summary

```meta
```

| Layer | Recommendation | Rationale |
|---|---|---|
| Shared design layer | **Tokens, not components** — one logical token set (`color-scheme.md`) emitted to CSS and, for the Visual Studio extension, WPF XAML. | No component library covers Razor, the VS Code webview and WPF; tokens are the durable contract. |
| Desktop | **`Backlog.UI.Components`** (adopted), first-party, over the product CSS tokens. | See `#desktop--net-maui-blazor-hybrid-razor-in-webview2`. |
| Mobile | **`Backlog.UI.Components`** (adopted), the desktop's library, in a `BlazorWebView`. | See `#mobile--net-maui-blazor-hybrid-razor-in-blazorwebview`. |
| VS Code | **`@vscode-elements`/Fluent Web Components** + product CSS tokens. | Themeable, host-aligned, maintained. |
| Visual Studio | **WPF + shared tokens**, editor via WebView2. | Reuses the shared web editor; avoids a second editor. |
| Markdown WYSIWYG editor (IDE channels) | **TipTap or Milkdown** (WYSIWYG) + **Monaco** for the raw hatch, in each IDE channel's web host. | The single highest-value reuse: Markdown-canonical, round-trip-friendly, one implementation. |
| Drag-and-drop reorder (IDE webview channels) | **dnd-kit** (`sortable` + tree). | Built-in keyboard support and live-region announcements satisfy EC4/`interaction-guidelines`. |
| Devbook Markdown diagrams | **Mermaid** for rendered Flow, C4, sequence, state, class/domain-model style diagrams from fenced Markdown. | Text-as-code keeps Markdown canonical, with no binary diagram format. |
| Technology graph | **Blazor components positioned with CSS**, drawing the `.devbook/tech` graph as the views of the Technology area. | Every technology is a real `button`, in the accessibility tree; CSS places tens of nodes unaided. |
| Knowledge graphs | **A first-party canvas renderer** in `Backlog.UI.Components`, drawing a 3D-projected, area-clustered atlas. | Both graphs are local Markdown; writing the projection is smaller than vendoring the alternative. |
| Future editable diagramming | **AntV X6** for node/edge flow editors; **diagrams.net/draw.io** only if a full general-purpose GUI editor is needed. | Still true, and still future: nothing in the product edits a diagram yet. |
| Charts and dashboards | **The first-party `Metric*` components** (adopted) in `Backlog.UI.Components`. | Razor over the product tokens, with no script library to vendor or theme. |

- **Markdown WYSIWYG editor (IDE channels):** the web hosts are VS's WebView2
  and VS Code's webview. The desktop and the phone use the library's own editor.
- **Drag-and-drop reorder (IDE webview channels):** native channels add explicit
  keyboard Move commands. The desktop is not covered, because it cannot run a
  drag-event library at all; see the reorder row in
  `#desktop--net-maui-blazor-hybrid-razor-in-webview2`.
- **Technology graph:** the picture is in the accessibility tree as well as in
  its list companion. A stack is tens of nodes, and CSS places that many without
  a layout engine.
- **Knowledge graphs:** the atlas draws over the Brain and over a repository's
  devbook, on a local-first desktop. A general-purpose graph library is sized for
  data this product does not have, and could only have arrived over a CDN, which
  `#risks-and-gaps` forbids in production.
- **Future editable diagramming:** both options are editing tools. The atlas
  only reads, and the Technology area writes back one field of a chapter, not a
  diagram. Either would arrive vendored, not from a CDN.


## Diagram and Graph Strategy

```meta
related: [".devbook/tech/technology-graph.md", ".devbook/arc42/adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md", ".devbook/tech/tooling.md#c4hero", ".devbook/design/content-editing.md", ".devbook/design/accessibility.md", ".devbook/domain/devbook/features.md#technology-view", ".devbook/arc42/adr/0101-events-its-own-context-and-its-map.md"]
```

Backlog should solve diagrams in layers instead of relying on one component suite:

| Need | Choice | Guidance |
|---|---|---|
| Flow, C4, sequence, state, class/domain-model diagrams in devbook Markdown | **Mermaid** | Render fenced `mermaid`/`mmd` blocks directly inside devbook-folder Markdown; show the source when rendering fails or assets are unavailable. |
| A C4 model of the system, authored beside the chapters and drawn inside them | **c4hero** (authoring) + **a first-party renderer** (drawing) | One Structurizr workspace, `.devbook/arc42/workspace.dsl`, edited in c4hero and drawn by the app from the DSL. |
| Technology graph exploration | **Blazor components positioned with CSS** | Draw the `.devbook/tech` graph as the five views of the [Technology view](../domain/devbook/features.md#technology-view). |
| Knowledge graph exploration | **A first-party canvas renderer** | Draw the Brain's atlas and the repository devbook atlas as a 3D-projected map. |
| Geographic map of event places | **A vendored slippy map with online tiles** | Draw the Events pane's map. The library and the tile and geocoding services are local ADR 0101's. |
| Editable workflow/flowchart designer | **AntV X6** (future) | Add when users need to create or edit node-edge diagrams visually. |
| Charts and dashboards | **The first-party `Metric*` components** | Draw metrics, trends and part-to-whole charts, in the roles of `color-scheme.md#chart-roles`. |
| Full general-purpose diagram editor | **diagrams.net / draw.io** (optional future) | Consider only when a broad GUI editor outweighs Markdown-first diagrams. |

- **Mermaid:** it is the only renderer for a fence. Archify, which offered a
  second rendering, is retired (local ADR 0091 §1); see `#archify-artifacts` below.
- **c4hero and the first-party renderer:** the app draws wherever a chapter
  embeds a view as `![…](c4:<view key>)`. Mermaid cannot be themed into the
  shape a C4 view wants: it sizes its own boxes, draws no glyph and writes every
  colour inline. See `#c4-workspaces` below.
- **Blazor components positioned with CSS:** the Clusters map and the Complexity
  scatter place each technology with CSS. Every technology is a real `button`, so
  nothing is drawn on a canvas. Colour marks the type family; status is fill,
  hollow until `adopted`, so it never rests on colour. Each pointer view keeps
  the list or table companion below.
- **A vendored slippy map with online tiles:** the Events pane's map is the one
  exception to offline asset bundling below. The library ships with the app,
  but its tiles come from a tile server, so the map needs the network (local
  ADR 0101). Every pin and edge pill is a real `button` over the tiles, and the
  list below the map is the keyboard companion. Offline, the map shows a note
  in place of the tiles, per `interaction-guidelines.md#offline`. Marks and
  their halo are `color-scheme.md#events-map-marks`.
- **The first-party `Metric*` components:** they replace Apache ECharts for good.
  Each is a Razor component that draws inline SVG or CSS, so a chart takes the
  product tokens directly. A chart type the family lacks is added to it, not
  brought in with a charting library.
- **A first-party canvas renderer:**
  - The repository devbook atlas covers every folder but `.devbook/tech`. The
    map has one cluster per area and sizes nodes by in-degree. It draws curved
    edges, and a camera moves to what is selected. Colour comes from
    `color-scheme.md#chart-roles`.
  - The same renderer draws the [Lobes
    atlas](../domain/brain/features.md#lobes-atlas): the Brain and every devbook
    as brains, one region per lobe. That is `backlogLobesAtlas`, hosted by
    `GraphAtlas` over a `LobesAtlasModel`. Its colours are the Brain's accent
    and gold from `color-scheme.md`, and its canvas is `aria-hidden` beside the
    same index.

All diagram and graph rendering must follow the product defaults:

- dark mode only;
- local, offline asset bundling for production, except the Events map's tiles;
- no save buttons;
- Markdown stays canonical for devbook documents;
- every pointer interaction has a keyboard-accessible companion surface with
  announced state changes.

For a canvas the last of those is the design, not a caveat. A `canvas` element
publishes nothing to the accessibility tree. A node drawn at the size a
readable layout allows is roughly a third of the 44px target
`accessibility.md#target-sizes-and-text` requires. The pointer surface therefore
cannot be the primary one, however carefully labelled. The canvas is
`aria-hidden`, and the graph is **also** rendered as a focusable list of its
nodes:

- The list is on screen rather than visually hidden, ordered as the folder
  reads, and carries each node's status and relation counts as text.
- Selection is one model behind both, announced once through a polite live
  region as position, status and counts.
- The list is one tab stop. Its arrows, Home and End move the focus and the
  canvas's spotlight from row to row and leave the selection alone.
- Enter or Space selects, as a click does, so a detail sheet opens only when the
  reader asks. Escape closes the sheet and gives the focus back to its row.

A reviewer should be able to unplug the mouse and lose nothing but the picture.

### C4 workspaces

```meta
related: [".devbook/tech/tooling.md#c4hero", ".devbook/design/content-editing.md", ".devbook/design/accessibility.md", ".devbook/domain/devbook/features.md#c4-zoom-navigation", ".devbook/arc42/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md"]
```

A C4 view is not a chapter diagram: it is one view of a model authored beside the
architecture chapters. The rules below make it read as part of the section rather
than as a second product bolted to its side.

While the model is on, the Architecture panel is one surface that offers these
affordances, described in
[C4 zoom navigation](../domain/devbook/features.md#c4-zoom-navigation):

- a zoom bar naming the element each level is about;
- a left navigation with a find field and the views as a tree;
- an inspector for the selected element;
- Decisions and Debt overlays;
- − / Fit / + zoom controls.

| Rule | Guidance |
|---|---|
| Drawn here, in this palette | The product lays out and draws a view on one hue, never a hue per level. |
| One surface, not an entry in the chapter list | The model takes the whole panel, and chapters and records open inside it. |
| Every gesture has a control beside it | Zooming in by double-clicking a card is also a **Zoom in** chip and the Enter key. |
| Where you are stays on screen | The zoom bar names each level's element and rings the current step. |
| Dimmed, not hidden | A record's container view dims what the record does not name and leaves it in place. |
| The reference is drawn on both sides | A view names the chapter section that documents it; a chapter lists the views it embeds. |
| What could not be read is said, not hidden | The unreadable constructs appear as a plain list, not as an error. |
| The generated Mermaid is never shown as the source | The `.dsl` is the authored text, not the Mermaid generated from it. |

- **Drawn here, in this palette:** a library that sizes its own boxes and writes
  its own colours cannot sit inside a section. Levels are told apart by weight
  and glyph on the single hue `color-scheme.md#chart-roles` allows: solid for the
  subject, outline for anything outside it.
- **One surface, not an entry in the chapter list:** a C4 view is not a chapter,
  so it stays out of the chapter list even though the section that embeds it draws
  it inline. With no workspace the surface shows its chapters alone, with no
  picture. The surface replaced the earlier **C4** tab and is always on (local ADR
  0090 §1).
- **Every gesture has a control beside it:** drilling in by clicking a box is
  invisible to a keyboard. `accessibility.md#target-sizes-and-text` is the rule;
  a shape in an SVG is not a focusable target, so the pointer cannot be the only
  way.
- **Where you are stays on screen:** a reader three levels in still sees which
  system and container the open view belongs to.
- **Dimmed, not hidden:** the shape of the diagram stays readable, and a filter
  reads as emphasis rather than a different picture.
- **The reference is drawn on both sides:** both read the same authored
  statement, the section's `![…](c4:<view key>)` embed, so the two cannot
  disagree. A view no chapter embeds says so in words rather than showing an
  empty row.
- **What could not be read is said, not hidden:** a workspace the reader only
  partly understood still draws a complete-looking picture. The list is a
  footnote to something that rendered, not an error that stopped one.
- **The generated Mermaid is never shown as the source:** a reader who wants the
  source wants the workspace, not the Mermaid it was turned into.

C4 workspaces are always on; no switch gates them. `tools/diagrams/C4.md` carries the
arrangement, the DSL subset, and what the drawing cannot say.

### Archify artifacts

```meta
related: [".devbook/arc42/adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md", ".devbook/design/design-principles.md", ".devbook/design/accessibility.md"]
```

Retired. Local ADR 0091 §2 retires Archify, so a chapter diagram carries no artifact,
no renderer switch and no out-of-date notice: Mermaid draws it.

### Click demos

```meta
related: [".devbook/design/design-principles.md", ".devbook/design/accessibility.md"]
```

**A click demo is framed by `DemoView`.** A demo goes into the frame as `srcdoc`,
and the stage around the frame goes full screen with the way out inside it. Because
a demo shows the product rather than a diagram, three rules govern it. Devbook's
demo address contract (`devbook.demo.address@1`) governs the frame.

| Rule | Guidance |
|---|---|
| The demo keeps its own look | The document goes in unchanged: the app pins no theme and lays no stylesheet over it. |
| The sandbox allows scripts and nothing else | The frame carries `sandbox="allow-scripts"` without `allow-same-origin`, as the contract requires of every host. |
| The places a chapter names are chips | Every address the page's or its chapters' `demo` fields name is a chip above the frame. |

A demo is the one framed document the dark-mode default does not reach, and it
talks to the pane only through its messages.

- **The places a chapter names are chips:** the chips take the badge style of
  the pane's header. The first is sent as `demo:goto` once the demo reports
  `demo:ready`, and the chip that is open reads as pressed. A demo shown for its
  page alone has no chip row.

The frame reloads only when the document's text changes, so a save of the
chapter beside it keeps the place the reader clicked to. The review surface is
Storybook → *Diagrams* → **A click demo**, which frames a copy of devbook's
sample demo.

- **`Fill` gives the frame its host's height:** a host that shows a demo in place
  of a page, as the Domain view's Demo option does, sets it, and the frame takes
  the height left under the chips. A demo inside running content leaves it off and
  keeps the fixed height. Its review surface is *Diagrams* → **A click demo
  filling its container**.
- **`OnOpenInWindow` draws New window:** beside Full screen, and only when the
  host passes a delegate, so a host that cannot open a window offers none. A
  press hands the host the place the reader last picked, or null for a demo with
  no places. **`OpensAt`** opens the demo at one of its places rather than the
  first, so the window a press opens carries that place over; a place the demo
  does not name opens the first. Its review surface is *Diagrams* → **A click
  demo that opens in a new window**.

## Risks and Gaps

```meta
```

| Risk / gap | Impact | Mitigation |
|---|---|---|
| No component library shared with the IDE channels | Duplicated component effort between the Razor heads and the two IDE extensions | Accept it; invest in the shared **token pipeline** and, between the IDE channels, the shared **web editor**. |
| Token pipeline not yet decided | Drift between CSS and the Visual Studio extension's XAML token values | Adopt a build-time token source (e.g. Style Dictionary → XAML + CSS). `[TODO: clarify]` if in scope for v1. |
| Native controls lack accessible keyboard reorder out of the box | EC4 gap on the Visual Studio extension's WPF | Implement explicit Move up/down/top/bottom commands + live announcements per `interaction-guidelines.md#keyboard-accessible-reordering`. |
| Web editor hosted in an IDE webview | Startup cost, bridge complexity, offline asset bundling | Bundle editor assets locally (local-first); measure cold-start; keep a native raw-text fallback. |
| Diagram libraries can become remote-CDN dependencies | Local-first UX breaks offline and can leak usage metadata | Vendor every diagram library, as Mermaid is; a future X6 arrives the same way. |
| Canvas graphics have no native keyboard semantics | Users may be unable to inspect graph-only relationships by keyboard or screen reader | The focusable node list in `#diagram-and-graph-strategy` is the answer, and the primary surface. |
| A first-party renderer inherits every semantic a library would have brought | Keyboard operability, focus order, announcements and reduced motion are all the product's own work | Pin them with a test that fails when the node list stops matching the model. |
| A hand-written projection has no upstream to inherit fixes from | Layout bugs, depth-sorting artefacts and performance regressions are found here or not at all | Keep the renderer data-driven and free of domain knowledge, as `components.js` already is. |
| Round-trip Markdown fidelity | Editor could rewrite/lose untouched content | Enforce `content-editing.md#round-trip-fidelity` and add round-trip tests; prefer Milkdown or ProseMirror with a strict serializer. |
| TipTap "Pro" modules / SortableJS keyboard a11y | Cost or accessibility shortfall | Prefer TipTap/ProseMirror OSS core or Milkdown; prefer dnd-kit over SortableJS for accessible reorder. |
| Fluent/Mud default palettes are light-oriented | Fighting built-in light themes (EC1) | Override with product dark tokens; verify no light defaults leak; test high-contrast. |
| Razor in a web view can feel less native on the phone | Touch, scrolling and system gestures are the product's own work | Accept it for one library on both heads; check each phone screen on a device. |

- **Native controls lack accessible keyboard reorder out of the box:** the desktop
  uses none. It has its own pointer gesture in the shared library, with the
  arrow-key route built in.
- **Diagram libraries can become remote-CDN dependencies:** no diagram library
  loads from a CDN today. This is what took the graph renderer first-party; see
  `#materialization`.
- **Canvas graphics have no native keyboard semantics:** preserve the layer
  cards, relationship chips and source Markdown alongside the list, and announce
  selection state before adding editable graph interactions.
- **A hand-written projection has no upstream to inherit fixes from:** the
  renderer can be exercised from the storybook against models the app never
  produces.

`[TODO: clarify]` final selection between **TipTap** vs **Milkdown** for the
shared editor, and whether the token pipeline is delivered in the first release.

## Materialization

```meta
related: [".devbook/design/README.md#living-reference-the-ui-storybook", ".devbook/tech/shared.md#mermaid", ".devbook/tech/shared.md#net-maui"]
```

What the product uses today, against the recommendations above. The desktop's
base controls, editor and reorder are the adopted library, in
`#desktop--net-maui-blazor-hybrid-razor-in-webview2`; where each control lives
is [UI Components](../arc42/05-building-block-view.md#ui-components).

| Layer | Recommended | In use |
|---|---|---|
| Design tokens | One logical set emitted per stack | One `:root` block in `components.css`, linked by every host; hand-maintained, not generated. The herdr mods read `plugins/herdr-ide/theme/backlog-theme.js`, generated from that plugin's own `tokens.json`, which follows no stylesheet here. Every herdr mod, the vendored ones included, takes its colours through the module's `palette()`, so a herdr theme pick cannot change them |
| Mobile base controls | `Backlog.UI.Components` | The Android head hosts `Backlog.Mobile.UI`, Razor over the library, in a `BlazorWebView` |
| Reorder — mobile | The library's pointer gesture and keyboard commands, plus autoscroll | None. `src/App/Backlog.Mobile*` reorders nothing, so the mobile row in `#per-channel-recommendations` is a requirement |
| Diagrams | Mermaid | `DiagramView`, storybook *Diagrams* |
| Technology graph | Blazor components positioned with CSS | `TechnologyClustersView` and `TechnologyComplexityView`, in the Devbook module |
| Knowledge graphs | A first-party canvas renderer | `GraphAtlas` and `backlogLobesAtlas`; storybook *Graph atlas*, *Lobes atlas*, *Graph explorer* |
| Charts | The first-party `Metric*` components | `src/Core/Backlog.UI.Components/Metrics/`, drawn mostly by the Insights parts; storybook *Usage metrics*, *AI usage and cost*, *Productivity over time* |

`MarkdownLiveEditor` renders every block except the one holding the caret, which
opens as its own source. `GraphAtlas` draws over the Brain and over a
repository's devbook, its `.devbook/tech` chapters left out, and
`backlogLobesAtlas` draws the Lobes atlas through the same host. `GraphView` and
`GraphExplorer` still draw the list, lane, spine and cluster layouts beside it.
Storybook *Technology page* shows the library parts the Technology views draw
on.

Notes:

- **Mermaid is vendored**, at the version [its `tech/` chapter](../tech/shared.md#mermaid) records, in the library's own `wwwroot`,
  under `src/Core/Backlog.UI.Components/wwwroot/lib/mermaid/`, and `components.js`
  imports only that copy, the first time a diagram renders. Every host serves it
  through the library's static web assets, so diagrams draw with no network, which
  is the local-first rule in `#risks-and-gaps` met. The folder's README says where
  the files came from and how to move the version. The diagram source is still
  shown when Mermaid fails to load or render.
- A browser runs a module script only when it is served with a JavaScript
  content type, and Mermaid's entry and chunks are `.mjs` files. MAUI 10.0.110's
  Windows content-type table has no `.mjs` entry, so the desktop app maps it to
  `text/javascript` itself, in `src/App/Backlog.Desktop/Services/ModuleScriptResponses.cs`
  (PR #1348). Without that hook the desktop app shows diagram source where the
  storybook and the web harness show a picture.
- AntV G6 is not used. The library holds no loader for it, and no
  `.devbook/tech` chapter records it.

