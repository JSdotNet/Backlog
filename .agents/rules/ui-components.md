---
name: ui-components
description: An application screen renders the shared component library's components rather than growing its own copies; how to make a component fit, and what to do when it cannot.
paths:
  - "src/App/**"
  - "src/Modules/**"
  - "src/Core/Backlog.UI.Components/**"
---

# UI components

`src/Core/Backlog.UI.Components` is the product's own component library. It is a
deliberate choice over a third-party suite
(`.devbook/design/component-libraries.md#materialization`), and the price of that choice
is that accessibility semantics, keyboard support, and focus handling are the
product's own work rather than something inherited. That price is paid once, in
the library. A hand-rolled copy in a screen does not pay it at all.

## The rule

**A screen under `src/App/**` or `src/Modules/**` renders the library's
component. It does not write its own version of one.**

This holds regardless of how small the copy is or how exactly it matches today.

The rule applies to both shapes a copy takes:

- a **raw interactive element** where the library ships a component —
  `<button>`, `<input>`, `<select>`, `<textarea>`;
- a **plain element wearing a component's own class** — a `div`, `span`, or `p`
  carrying `save-indicator`, `badge`, `empty-state`, `card`, or any other class a
  library component draws.

## Making a component fit

The usual reason to reach for a copy is that the component does not wear the
screen's classes. It almost always can:

- **`BaseClass`** replaces the class every instance of that component carries —
  `<Alert BaseClass="tools-panel__message" />` emits `<p class="tools-panel__message">`.
- **`CssClass`** appends to it, for a modifier on top of the component's own.
- **`Bare`**, on the components that shape a wrapper, drops the wrapper so the
  screen keeps its own layout — `Tabs`, `TextField`, `TextArea`.
- **`Form`**, on `SelectField`, is the same kind of switch pointing the other
  way: it *adds* the wrapper, so a select in a dialog wears a visible label
  above a bordered control instead of the bare inline control the metadata
  editors need. A component whose default shape suits one host and not another
  grows a second shape rather than a second component, and the per-part class
  parameters below default per shape so adopting one costs a single parameter.
- The per-part class parameters (`TitleCssClass`, `DescriptionCssClass`,
  `ListCssClass`, …) hand over the inner class names, and passing `null` drops
  that element's class entirely.

Between them, a component can usually emit the exact markup the screen was
hand-rolling — same element, same classes, no stylesheet change.

Classes are the usual obstacle, but not the only one: sometimes the screen needs
to put something *inside* the component and there is nowhere for it to go. That
is a content slot rather than a class hook — `TextField`'s `Suffix`, which the
repository settings screen fills with the marker saying whether a knowledge
folder is really there — and it is added the same way, on the component, so that
one field can grow a trailing adornment without a second input existing.

**If it cannot, add the hook to the library.** A new parameter on one
component is a smaller change than a second implementation, and it is the change
that leaves the storybook telling the truth. Adding a hook means the storybook
too: `StorybookCoverageTests` requires every component to be rendered there.

## When there is nothing to adopt

Sometimes the answer really is that the library has no component for the job, or
that adopting the one it has is separate work with its own visual consequences.
That is a legitimate answer, and it is recorded in one place rather than left
implicit: the exception lists in
`tests/Backlog.ArchitectureTests/SharedControlAdoptionTests.cs`. Each entry is
keyed on a class the element carries and carries a written reason. A companion
test deletes exceptions that stop matching anything, so the list cannot quietly
become a loophole.

## What is enforced, and what is not

`SharedControlAdoptionTests` fails the build on:

1. a raw `button`, `input`, `select`, or `textarea` in an application screen;
2. an element wearing a class that a library component renders. The list of
   those classes is derived from the library on every run — the intersection of
   what the components' sources name and what `components.css` styles — so it
   tracks the library instead of being a copy of it;
3. a `p`, `div`, or `span` wearing an **app-owned** class whose BEM element or
   modifier reads as a feedback shape — `__empty`, `__status`, `--error`,
   `__count`, and the rest of `FeedbackWords`. Rules 1 and 2 both ask whether a
   name belongs to the library, so `<p class="pane__loading" role="status">`
   passes them while being every bit as much a second `Alert`. This rule cannot
   ask who owns the name, so it asks what the name *says*.

Rule 3 skips two things on purpose. Names the library owns are rule 2's business,
so a `badge__state` inside a badge is not a finding twice over. And an element
holding a component is a layout wrapper rather than a copy — `app-footer__status`
exists to hold a `SaveIndicator` and reserve its width. That second test is a
heuristic and it errs toward silence: a copy that happens to contain a component
is missed, which is the price of not flagging every wrapper in the shell.

So the test still does not see everything. A class composed in C# rather than
written in markup is invisible to it — `AppUpdate.cs` builds
`app-version__status--error` in a switch expression, and no scan of `.razor`
files will ever find it. And a copy under a name that describes its subject
rather than its shape passes rule 3 by saying nothing.

When adding markup to a screen, the question to ask is therefore still not "does
this class name collide with the library", nor "will the test catch me", but
**"is the library already drawing this shape?"**

## Screen patterns

Some screens are a pattern as well as a set of components: the parts are the
library's, and how they are put together is a rule in `.devbook/design/`. A
screen that follows one reads that chapter before adding to it.

- **Settings pages** — `.devbook/design/settings-pages.md`. A module that
  registers a `SettingsSection` follows it: the headline, the menu group, the
  badge, the declared card titles the search reads, `SettingsCard`, figure tiles,
  lists that expand in place, and the `settings/{page}` address.

## Where the library is reviewed

The storybook (`src/Harness/Backlog.UI.Storybook`, or the `ui-storybook` Aspire
resource) renders every component with no application behind it. It is where a
component's behaviour is checked and where a new hook is demonstrated. See
`.agents/rules/storybook.md`.

`UiLibraryBoundaryTests` keeps that possible by proving the library references no
module, adapter, or application — a component that reads state instead of taking
a parameter cannot be rendered there.

A part named for one context, which no other context draws, sits in the
`Components/` folder of that context's `.UI` project instead (local ADR 0085 §5):
the quick capture sheet in Capture's, the notification card in Notifications'. It
needs a story too, and injects nothing but the script runtime.
