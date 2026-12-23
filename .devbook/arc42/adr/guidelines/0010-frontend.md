# ADR 0010: Frontend

```meta
related: [".devbook/design/color-scheme.md", ".devbook/design/typography-and-layout.md", ".devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0010 (dated 2026-12-23,
`defaults/arc42/adr/0010-frontend.md`), imported 2026-12-23.

## Decision

**Blazor for web, .NET MAUI Blazor Hybrid for desktop and phone, one component library for both.** The UI
lives under `src/App/`. Hosts stay thin: routing, authentication wiring and platform services behind
interfaces the components declare.

- Every UI runs as an Aspire resource, the web host with `.WithBrowserLogs()`.
- The MAUI host gets service discovery, resilience and telemetry like every other resource.
- A UI in another process calls the API through a typed client per module
  ([0009](0009-http-api.md)). A local-first desktop or phone app hosts the modules in process and calls
  their handlers.
- A form shows a command's `[Rule<T>]` rules while a person types, through `JSdotNet.Validation.Blazor`.
- Colours, typography, spacing and motion are design tokens: CSS custom properties in one stylesheet,
  read from CSS isolation files. A component never hard-codes one. A theme swaps the token values.
- A component catalog shows every shared component in isolation, in Development only.
- The Playwright suite covers the UI through the web host ([0014](0014-testing.md)).

React, Angular, Vue and Svelte are not options.

## How Backlog applies it

- `Backlog.Desktop` and `Backlog.Mobile` are .NET MAUI Blazor Hybrid heads (local ADR 0098 §1). Their
  screens live in `Backlog.Desktop.UI`, `Backlog.Mobile.UI` and the modules' `.UI` projects.
- `Backlog.UI.Components` is the shared component library. `SharedControlAdoptionTests` refuses a raw
  `button`, `input`, `select` or `textarea` in an application screen.
- The desktop hosts the modules in process: a screen injects the handler interface.
- The tokens live in `src/Core/Backlog.UI.Components/wwwroot/components.css`, which every host includes
  once. `DesignTokenTests` holds that, and `.devbook/design/color-scheme.md` states the same tokens for a
  reader.
- `Backlog.UI.Storybook` is the component catalog, and `StorybookCoverageTests` holds its coverage.
- Three web harnesses, for the desktop, the phone and Dev PCs, host the same screens in a browser. They
  serve Playwright and local runs, and are never deployed.

## Deviations and gaps

- **Each module ships its own `.UI` project**, and the apps under `src/App/` compose them
  ([local ADR 0085 §5](../0085-solution-structure-modules-use-case-files-and-contracts.md)).
- **One ServiceDefaults serves services and MAUI heads.** There is no separate MAUI project for it, and
  the phone head does not call it ([0013](0013-resilience.md#deviations-and-gaps)).
- **The component library and the catalog are projects of their own**, under `src/Core/` and
  `src/Harness/`.
- **The product is dark mode only** by decision (`.devbook/design/design-principles.md`), so there is
  one set of token values.
- **The VS Code extension is TypeScript**, the language its host runs.
- Only the planned-hours field validates through `JSdotNet.Validation.Blazor`.
- No lint rule catches a hard-coded value inside a component. The test checks where tokens are defined.
