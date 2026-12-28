# Accessibility

```meta
related: [".devbook/design/color-scheme.md#contrast-rules-wcag-aa-minimum", ".devbook/design/interaction-guidelines.md", ".devbook/design/design-principles.md#keyboard-first"]
```

> Target: **WCAG 2.1 Level AA** as a minimum across every channel: the desktop
> and mobile .NET MAUI Blazor Hybrid apps. The product is dark-mode-only, keyboard-first, and has no save
> buttons. Adapted from the JSdotNet design style guide
> (`04-motion-and-interaction`, `06-component-patterns`, `07-iconography`,
> `09-interaction-patterns`).

## Target and Scope

```meta
```

| Rule | Requirement |
|---|---|
| Conformance | Every channel MUST meet **WCAG 2.1 AA**. Primary body text targets AAA contrast (see `color-scheme.md`). |
| Platform APIs | Native channels MUST expose correct accessibility semantics via their platform API; webview content uses ARIA. |
| Parity | A feature usable by mouse MUST be usable by keyboard and assistive tech on every channel. |
| Testable | Each rule below is a review acceptance criterion. |

**Platform APIs** map to channels as follows. UIA/`AutomationProperties` covers
native shell chrome (desktop's thin MAUI/WinUI 3 shell).
SemanticProperties covers any native MAUI XAML on mobile. ARIA covers
webview-rendered content (the desktop's and the mobile head's Razor UI).

## Contrast

```meta
related: [".devbook/design/color-scheme.md#contrast-rules-wcag-aa-minimum"]
```

The contrast minimums for every pairing are declared in
`color-scheme.md#contrast-rules-wcag-aa-minimum`, and only there. Icon contrast
is in `#iconography-accessibility`.

- `color-text-disabled` is exempt (signals unavailability).
- Color MUST NOT be the only means of conveying information/state — always pair
  with text, icon, or shape.

## Keyboard Navigation

```meta
related: [".devbook/design/design-principles.md#keyboard-first", ".devbook/design/interaction-guidelines.md#keyboard-accessible-reordering"]
```

| Rule | Requirement |
|---|---|
| Full operability | Every interactive element and command MUST be operable by keyboard alone, with no keyboard traps. |
| Logical order | Tab order MUST follow visual/reading order. |
| Standard keys | Enter/Space activate; Escape closes menus/dialogs and cancels a reorder; arrow keys navigate composite widgets; T on a focused roadmap bar or milestone toggles a pinned trace, and Escape releases it unless a grab or a JS gesture takes Escape first (see `interaction-guidelines.md#timelines-and-roadmaps`). |
| Reorder without a mouse | Reordering items and chapters MUST be fully possible by keyboard (grab/move model + explicit Move up/down/top/bottom commands); see `interaction-guidelines.md#keyboard-accessible-reordering`. |
| Editing without a mouse | The Markdown editor, slash menu, raw-Markdown toggle, and all block insertions MUST be keyboard-operable (see `content-editing.md`). |
| Shortcuts discoverable | Keyboard shortcuts MUST be discoverable via the command palette and documented; they MUST NOT clobber platform/assistive-tech shortcuts. |
| Non-native controls | Elements not natively focusable that become interactive MUST get `tabindex="0"` (or platform equivalent) and explicit focus styles. |

Intentional modal focus traps that release on close are the one exception to
*Full operability*. Composite widgets are menus, tabs, lists and the slash menu.

### Sync Direction Picker

```meta
related: [".devbook/domain/devbook/features.md#sync-verdicts-beside-a-chapter", ".devbook/design/accessibility.md#target-sizes-and-text"]
```

The editable `sync` direction of a devbook file is a picker: one badge-sized
button naming the direction in force. Enter or Space opens a menu of the five
directions, and `inherit` when the file states one. With the focus on the button,
an arrow states a direction without opening the menu, and the focus stays put.

| Key | States |
|---|---|
| ArrowUp | `report` |
| ArrowLeft | `pull` |
| ArrowRight | `push` |
| ArrowDown | nothing — the file inherits |

- A held arrow states once: repeats are ignored, because each change writes a
  file.
- An arrow held with Alt, Ctrl, Meta or Shift is not the picker's and passes
  through untouched. Alt+ArrowLeft stays the browser's Back.
- An arrow naming what the file already states raises nothing.
- The button carries `aria-keyshortcuts` and names its arrows in its title. A
  focused button's new name is rarely read out, so a polite live region
  announces each change.

### Requirement: Sync direction by arrow key

```meta
type: requirement
tests: [e2e:dotnet:Backlog.EndToEndTests.SyncDirectionKeysTests.An_arrow_states_its_direction, e2e:dotnet:Backlog.EndToEndTests.SyncDirectionKeysTests.A_held_arrow_states_once, e2e:dotnet:Backlog.EndToEndTests.SyncDirectionKeysTests.A_modified_arrow_is_not_the_picker_s]
```

The sync direction picker SHALL state a direction from its arrow key once per
press, and SHALL leave a repeated or modified arrow alone.

#### Scenario: An arrow states its direction

- **Given** a file that states no direction and the picker has focus
- **When** the person presses ArrowRight
- **Then** the file states `push`
- **And** the focus stays on the picker

#### Scenario: A held arrow states once

- **Given** the picker has focus
- **When** the person holds ArrowUp until it repeats
- **Then** the file states `report` once

#### Scenario: A modified arrow is not the picker's

- **Given** the picker has focus
- **When** the person presses Alt+ArrowLeft
- **Then** the file's direction is unchanged

### Roving Button Groups

```meta
related: [".devbook/domain/devbook/requirements.md#requirement-clusters-opens-on-the-selections-layer", ".devbook/design/accessibility.md#target-sizes-and-text"]
```

An element marked `data-roving-buttons` makes its direct-child buttons one tab
stop. The shared script in `components.js` moves the stop among them, so every
host gets the same keys without writing its own handler. The first host is the
Technology Clusters map: each cluster is one group of its open-layer button and
its dots.

| Key | Moves the focus and the stop to |
|---|---|
| ArrowRight / ArrowDown | the next button, wrapping from the last to the first |
| ArrowLeft / ArrowUp | the previous button, wrapping from the first to the last |
| Home | the first button |
| End | the last button |
| Enter / Space | nothing: the button's own click runs |

- The host renders the starting stop: `tabindex="0"` on one button and `"-1"` on
  the rest. Tab enters the group on that button and leaves it on the next press.
- A disabled button is skipped. A key held with Alt, Ctrl, Meta or Shift is not
  the group's and passes through untouched.
- The script refuses the default of each handled key, so the arrows do not
  scroll the page and Home and End do not jump it to an end. It changes nothing
  else the keys do.
- A group always keeps exactly one stop. When a re-render removes or disables the
  stop's button, the script gives the stop back to the first enabled button. When
  a group ends up with two stops, it keeps the focused one, else the first.

## Screen Reader / Announcements

```meta
related: [".devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary", ".devbook/design/interaction-guidelines.md#drag-and-drop-reordering"]
```

| Rule | Requirement |
|---|---|
| Names & roles | Every control MUST expose an accessible name, role and state to the platform a11y API. |
| Live regions | Transient status MUST be announced via an appropriate live region without moving focus. |

The platform a11y API is ARIA, UIA or SemanticProperties. Icon-only controls MUST
have an explicit label (see `#iconography-accessibility`).

### Save-State Announcements

```meta
```

The save-state indicator is not a button, so it MUST be announced:

| State | Announcement | Politeness |
|---|---|---|
| Saving | "Saving" | polite (`role="status"`) |
| Saved | "All changes saved" | polite |
| Offline | "Offline. Changes are saved locally and will sync when you reconnect." | polite |
| Conflict | "A newer version was saved. Your change was reconciled." | assertive (`role="alert"`) |
| Error | "Couldn't save your last change. Retrying." + focusable retry | assertive (`role="alert"`) |

Routine `Saving` and `Saved` announcements MUST be throttled, so a screen reader
is not flooded while someone types continuously.

### Reorder Announcements

```meta
```

| Event | Announcement |
|---|---|
| Pick up | "Grabbed [item name]. Use arrow keys to move, Space to drop, Escape to cancel." |
| Move | "Moved to position 3 of 8." (position + total) |
| Indent (chapter) | "Now at heading level 3." |
| Drop | "Dropped [item name] at position 3 of 8." |
| Cancel | "Move cancelled. [item name] returned to position 5." |

Reorder announcements use an `aria-live` region (assertive during an active
grab).

### Editor Announcements

```meta
```

| Rule | Requirement |
|---|---|
| Block changes | Applying a block type (heading, list, code) via slash/autoformat SHOULD announce the resulting block type. |
| Validation/errors | Inline errors MUST be linked via `aria-describedby` and announced (see `interaction-guidelines.md#error-states`). |
| Unsupported blocks | Raw passthrough blocks MUST be labelled as raw Markdown so users know they are editing source. |

## Focus Visibility

```meta
related: [".devbook/design/interaction-guidelines.md#focus-and-selection"]
```

| Rule | Requirement |
|---|---|
| Always visible | Keyboard focus MUST always be visible; `outline: none` (or platform equivalent) without a compliant replacement is prohibited. |
| Style | Focus uses a `color-border-focus` outline at `border-width-2` with a 2 px offset. |
| Contrast | The focus indicator MUST meet 3:1 against adjacent surfaces. |
| Restore | Closing a modal/drawer MUST return focus to the triggering control. |
| Distinct states | Focus, hover, and selection MUST be visually distinguishable. |

Use `outline`, not shadow-only, so focus survives Windows High Contrast. After a
keyboard reorder, focus MUST stay on the moved item's handle.

## Reduced Motion

```meta
related: [".devbook/design/interaction-guidelines.md#motion-and-reduced-motion"]
```

| Rule | Requirement |
|---|---|
| Honor preference | The product MUST honor `prefers-reduced-motion` (and the platform equivalent on WinUI/MAUI). |
| Degrade gracefully | Under reduced motion, use instant changes or opacity-only fades. |
| Function preserved | Reduced motion MUST NOT remove functionality: drag autoscroll, reorder, and save feedback still work, without decorative motion. |

Slide-ins and parallax stop, and so do translate, scale and rotate effects.
Spinners show a static or indeterminate state, and the skeleton pulse is
disabled.

## Target Sizes and Text

```meta
related: [".devbook/design/typography-and-layout.md#iconography", ".devbook/design/interaction-guidelines.md#shell-header"]
```

| Rule | Requirement |
|---|---|
| Touch/click targets | Interactive targets MUST be ≥ 44 × 44 px, even when the visual glyph is smaller. |
| Spacing | Adjacent targets MUST have enough spacing to prevent mis-activation (use the spacing scale). |
| Minimum text | Readable text MUST NOT be smaller than `font-size-sm` (14 px). |
| Respect user scale | Use scale tokens (rem / device-independent units); layouts MUST reflow without loss of content up to 200% zoom. |
| Not meaning by style alone | Do not convey meaning by weight, italic, or color alone — pair with text or icon. |

The target minimum includes icon-only buttons and drag handles. Scale tokens let
OS and browser font-size and zoom settings take effect.

**Exception — the sync direction picker.** It is a badge-sized button, below
44 × 44 px.

- **Why:** the picker is an inline control beside a file's status, and a 44 px
  button would stand far taller than the heading it sits on.
- **Bounds:**
  - Every direction stays reachable without a pointer, per
    `#sync-direction-picker`: the arrows, and the menu Enter or Space opens.
  - The exception covers this picker only. Any other control below 44 × 44 px
    needs its own exception here.

**Exception — the dots on the Technology Clusters map.** On All layers each
technology is a dot button that opens its layer on it. A dot's press area is its
own cell in the cluster's grid, and the dot is drawn at 0.8 of that cell. The
cell is at most 2% of the map's width, and smaller in a crowded cluster. Press
areas tile the cluster and never overlap a neighbour's.

- **Why:** WCAG 2.2's 2.5.8 equivalent-control clause applies, because the side
  panel offers the same action at full size.
- **Bounds:**
  - The side panel's layer list opens any layer, and its technology list picks
    any technology in the open layer.
  - Every dot is reachable without a pointer, through its cluster's
    [roving button group](#roving-button-groups).
  - The exception covers these dots only. The cluster circles, pills and
    satellites on the same map are not covered by it.

**Exception — the drag grips.** A grip that is an item's only press origin, as
on a goal card or a No goal row, is 1.5rem (24 px) wide and 2.75rem (44 px) tall.
The width is WCAG 2.2's 2.5.8 AA minimum.

- **Why:** the grip is the pointer's shortcut for a move the row already offers.
  A wider grip would take the row's width from its title on every row of a dense
  list.
- **Bounds:**
  - Every move a grip makes is reachable without it: a goal through **Move up**
    and **Move down**, a No goal row through **Attach…**
    (`interaction-guidelines.md#drag-affordances`).
  - A task row's grip needs no exception: the whole row is its press origin.
  - The exception covers drag grips only, at no less than 24 × 44 px.

**Exception — the caption toggles.** A popped-out window's **Keep on top** and
**Remember this window** sit in its native title bar, and their targets are the
title bar's 32 px height, not 44 px (`interaction-guidelines.md#shell-header`).

- **Why:** the system's minimise, maximise and close buttons beside them are
  32 px tall. A taller caption would cost every popped-out window height, a
  docked one most. The repository owner decided it.
- **Bounds:**
  - Each toggle is at least 32 × 32 px and keeps the spacing rule above.
  - Each stays operable by keyboard, as a button.
  - The exception covers these two toggles only. Any other control in the title
    bar needs its own exception here.

**Exception — the open remark count in the Devbook menu.** It is a button 44 px
wide and 28 px tall, the height of its row
(`interaction-guidelines.md#devbook-status-marks`).

- **Why:** the menu's rows are 28 px tall, so a 44 px target would cover the counts
  of the rows above and below it.
- **Bounds:**
  - The page stays reachable by pressing its row, and the count by keyboard.
  - The exception covers this count only, at no less than 44 × 28 px.

**Exception — the Brain chip's ↗ segment.** It is at least 24 px wide and as tall
as the chip it is part of (`interaction-guidelines.md#shell-header`). The width is
WCAG 2.2's 2.5.8 AA minimum.

- **Why:** the segment shares the scope's row, whose chips are shorter than 44 px.
  A 44 px width would take about 20 px more from a header that folds as it narrows.
- **Bounds:**
  - It stays operable by keyboard, as a button with its own tab stop.
  - The exception covers this segment only, at no less than 24 px wide and the
    chip's full height.

## Iconography Accessibility

```meta
related: [".devbook/design/typography-and-layout.md#iconography"]
```

| Element | Requirement |
|---|---|
| Icon-only button/link | MUST have an accessible label (`aria-label` / AutomationProperties.Name / SemanticProperties.Description). |
| Standalone meaningful icon | Provide a text alternative (`role="img"` + title, or platform equivalent). |
| Decorative icon | MUST be hidden from assistive tech (`aria-hidden="true"` + `focusable="false"`, or platform equivalent). |
| Icon + visible label | Hide the icon from AT so the label is not read twice. |
| Color | Icon color MUST meet 3:1 contrast and MUST NOT be the sole carrier of meaning. |

## Per-Channel Notes

```meta
related: [".devbook/design/component-libraries.md", ".devbook/architecture/04-solution-strategy.md#technology-choices"]
```

| Channel | Accessibility notes |
|---|---|
| Desktop — .NET MAUI Blazor Hybrid | UI is Razor in WebView2 (ADR 0098 §1): use ARIA for the app content. |
| Mobile — .NET MAUI Blazor Hybrid | UI is Razor in a `BlazorWebView`: use ARIA for the app content, as on desktop. |

- **Desktop:** `AutomationProperties` still applies to the thin native
  shell/window chrome. Verify with Accessibility Insights, and keep focus visible
  (outline-based) in High Contrast.
- **Mobile:** `SemanticProperties` applies only to native MAUI XAML. Support
  Narrator/VoiceOver/TalkBack and OS text-scaling, and keep single-column
  reorder keyboard/switch accessible.

`[TODO: clarify]` whether a formal accessibility audit / VPAT is required per
release, and which assistive technologies are in the supported test matrix.

## Materialization

```meta
related: [".devbook/architecture/05-building-block-view.md#accessibility-semantics", ".devbook/architecture/tdr/0007-the-icon-set-has-no-size-tokens-and-lacks-the-status-icons.md", ".devbook/architecture/tdr/0008-chapter-reorder-is-unbuilt.md", ".devbook/architecture/tdr/0020-color-border-misses-the-3-to-1-boundary-contrast.md", ".devbook/architecture/tdr/0021-reorder-announcements-are-polite-during-a-grab.md", ".devbook/architecture/tdr/0022-target-sizes-are-unverified.md"]
```

How the controls carry these rules is in the
[building block view](../architecture/05-building-block-view.md#accessibility-semantics).
The gaps are debt records
[0007](../architecture/tdr/0007-the-icon-set-has-no-size-tokens-and-lacks-the-status-icons.md),
[0008](../architecture/tdr/0008-chapter-reorder-is-unbuilt.md),
[0020](../architecture/tdr/0020-color-border-misses-the-3-to-1-boundary-contrast.md),
[0021](../architecture/tdr/0021-reorder-announcements-are-polite-during-a-grab.md) and
[0022](../architecture/tdr/0022-target-sizes-are-unverified.md).
