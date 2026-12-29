# Desktop Stack

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/architecture/07-deployment-view.md#local-deployment-desktop"]
```

> The canonical, local-first Windows client. It owns the data and runs capture
> locally, so this is the richest layer of the graph.

## Windows

```meta
rating: adopted
type: platform
related: [".devbook/architecture/07-deployment-view.md#local-deployment-desktop"]
```

The target operating system for the desktop client.

- **Used for** — hosting the desktop app, its background workers, and the local
  task store.
- **Why** — the personal-use scope is Windows-only, which allows a native
  Windows UI stack instead of a cross-platform compromise.

## Windows App SDK

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/desktop.md#windows", ".devbook/tech/shared.md#net-runtime"]
```

The modern Windows application platform underneath the UI framework.

- **Used for** — these platform services:
  - windowing
  - app lifecycle
  - notifications
  - OS integration
- **Why** — the supported foundation for WinUI 3 desktop apps.

## WinUI 3

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/desktop.md#windows-app-sdk", ".devbook/tech/shared.md#c-language"]
related: [".devbook/architecture/04-solution-strategy.md#technology-choices", ".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md"]
```

The native Windows head that `.devbook/tech/shared.md#net-maui` uses on this platform.

- **Used for** — the desktop client's native shell, windowing, and OS
  integration, and the WebView2 surface that renders the UI
  (`.devbook/tech/shared.md#blazor-hybrid`).
- **Why** — it is MAUI's Windows head, and
  [ADR 0098 §1](../architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md) chose a MAUI shell.

## WebView2

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/desktop.md#windows-app-sdk"]
related: [".devbook/tech/shared.md#blazor-hybrid", ".devbook/tech/testing.md#playwright", ".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md"]
```

The Chromium-based embedded browser the desktop UI renders in.

- **Used for** — drawing every screen, in a `BlazorWebView` or, for the Devbook and
  Brain windows, as a page of the loopback listener
  ([ADR 0098 §10](../architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#10-the-surfaces-are-served-as-web-pages-opened-by-open_window-and-backlog)). It also
  exposes a Chrome DevTools Protocol (CDP) debugging port, so Playwright can
  attach to the running desktop app, not only the web harness.
- **Why** — its CDP port is a decisive reason for Blazor Hybrid
  ([ADR 0098 §1](../architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md)).

## Leaflet

```meta
rating: candidate
type: library
depends-on: [".devbook/tech/desktop.md#webview2"]
related: [".devbook/tech/cloud.md#azure-maps", ".devbook/tech/shared.md#mermaid", ".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md"]
alternatives: ["MapLibre GL JS"]
```

The JavaScript map library behind the Events map, vendored at 1.9.4; the map is built on it.

- **Used for** — drawing the Azure Maps raster tiles, panning and zooming. Pins and
  controls are the component library's buttons, placed by Leaflet's projection.
  It is vendored under `Backlog.UI.Components/wwwroot/lib/leaflet/`, as Mermaid is,
  so it loads with the network down.
- **Why** — small, BSD-licensed, and needs no WebGL for raster tiles
  ([local ADR 0101](../architecture/adr/0101-events-its-own-context-and-its-map.md)).

## System.Security.Cryptography.ProtectedData

```meta
rating: adopted
type: package
version: "11.0.0"
depends-on: [".devbook/tech/desktop.md#windows", ".devbook/tech/shared.md#net-runtime"]
related: [".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md#11-a-device-proves-itself-and-the-service-keeps-it-in-its-owners-partition", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/domain/sync/features.md#pairing-a-device", ".devbook/domain/sync/domain.md#registration-credential", ".devbook/domain/sync/domain.md#device-key"]
```

The .NET wrapper over the Windows Data Protection API (DPAPI).

- **Used for** — every credential the app stores, under `CurrentUser` scope:
  - `DpapiDeviceCredentialStore` in `Backlog.Modules.Sync.Adapters` seals the
    device's registration. It holds a registration credential only for a device
    without a [Device key](../domain/sync/domain.md#device-key), and the desktop
    head's key lives in CNG instead (local ADR 0093 §16). On the desktop head the
    file is `%LOCALAPPDATA%\Backlog\device-credential.json`. Each web harness keeps
    its own copy, so the two harnesses register as distinct devices.
  - `DpapiDeviceKeyStore` seals the desktop web harness's software device key.
  - `DpapiSpecManagerTokenStore` in `Backlog.Modules.Work/SpecManager` seals the
    spec-manager sign-in tokens.
  - `SecretEnvelope` seals the token and key values in `github.json` and
    `claude.json`, the Azure Maps key, and the secrets of the MCP grants. The GitHub
    adapter holds it, and `Backlog.Infrastructure.Claude`,
    `Backlog.Infrastructure.FileSystem` and `Backlog.Modules.Events` compile it in.
  - All of them seal through one `UserDpapi` call pair. The GitHub adapter holds
    it, and the Claude, file-system, Events, Sync and spec-manager adapters compile
    it in, since they share no project it could live in.
- **Why** — it is the OS-protected envelope every stored credential goes through
  ([local ADR 0102 §7](../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md)).

## Model Context Protocol C# SDK

```meta
rating: adopted
type: package
version: "2.5.0"
depends-on: [".devbook/tech/shared.md#aspnet-core", ".devbook/tech/shared.md#net-runtime"]
related: [".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/tech/ai-development.md#model-context-protocol-servers"]
```

The `ModelContextProtocol` packages behind the MCP servers this repository ships.

- **Used for** — `ModelContextProtocol.Core` is referenced by `Backlog.Infrastructure.Mcp`
  and, through it, by each context's module, whose use cases define the
  tools. `Backlog.Channel.Mcp`, `Backlog.Modules.DevPc` and the AppHost reference
  `ModelContextProtocol`.
  `ModelContextProtocol.AspNetCore` in the desktop head and its web harness hosts
  the Streamable HTTP endpoint that agents reach as the `backlog` server. Dev PCs
  and its web harness host their own server with it until the app is retired
  ([ADR 0103 §8](../architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md#8-the-second-app-is-retired)),
  and `Backlog.Sync.Api` hosts the remote `/mcp` endpoint (local ADR 0093 §19).
- **Why** — the server lives inside the running app
  ([local ADR 0093 §1](../architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#1-the-server-lives-in-the-desktop-process-on-loopback)),
  and the official SDK carries the protocol, so the repository writes only tools.

## Microsoft.CodeAnalysis.CSharp

```meta
rating: adopted
type: package
version: "5.13.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only", ".devbook/architecture/05-building-block-view.md"]
```

Roslyn's C# parser, used for syntax trees and nothing else.

- **Used for** — `CSharpCodeReader` in `Backlog.Modules.Devbook` reads the
  Code level of the C4 zoom surface. It parses each `*.cs` under a component's folder with
  `CSharpSyntaxTree.ParseText` and lists the types, their members, and the uses
  between types it can see by name. It reads on demand and caches by the files'
  timestamps. The package reaches only the desktop side: the mobile head does
  not reference the Devbook adapter.
- **Why** — the Code level is syntax trees only
  ([local ADR 0090 §3](../architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only)).
  Because nothing is compiled, the package version need not follow the SDK's
  compiler.

## GitHub CLI

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#github-platform"]
related: [".devbook/architecture/04-solution-strategy.md#thin-cloud-rich-desktop"]
alternatives: ["Octokit.NET", "raw REST calls"]
```

The local integration path to GitHub from the desktop (`gh`).

```mermaid
sequenceDiagram
    participant Transport as ResolvingGitHubTransport
    participant Gh as gh
    participant Api as github.com
    Transport->>Gh: who is signed in?
    Gh-->>Transport: the login
    Transport->>Gh: that login's token
    Gh-->>Transport: the token, held in memory for five minutes
    Transport->>Api: the call, over HTTP
```

- **Used for** — creating and updating issues from backlog items without routing
  credentials through the cloud service. `ResolvingGitHubTransport` in
  `Backlog.Infrastructure.GitHub` is the seam. For a call that names no account,
  `gh api user` answers the first question and `gh auth token` the second.
  `GhCliTransport`, one `gh api` process per call, is the fallback when `gh`
  holds no github.com token or points at another host. It is also the route when
  `gh` runs on an app installation's token, such as a workflow's `GITHUB_TOKEN`:
  `gh api user` then answers 403 "Resource not accessible by integration", which
  counts as signed in with no login. The clients above the seam
  (issues, activity, billing, identity) never see a token.
- **Why** — it reuses the developer's authenticated GitHub session and is already
  the mandated tool for GitHub operations in this repository.

## MSIX Packaging

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/desktop.md#windows-app-sdk"]
related: [".devbook/architecture/07-deployment-view.md#installation-and-updates", ".devbook/tech/tooling.md#powershell"]
```

The packaging and update format for the Windows client: a signed MSIX sideloaded
from GitHub Releases, whose package, trust and data folder are
[Installation and Updates](../architecture/07-deployment-view.md#installation-and-updates).

- **Why** — the standard distribution model for Windows App SDK applications.
- **Checking a manifest change** — only a packaged Release build runs MakeAppx
  over the manifest, and PR CI builds with `WindowsPackageType=None`, so check one
  with an unsigned local publish (`-p:AppxPackageSigningEnabled=false`, MSIX left on).

## App Installer (`.appinstaller`)

```meta
rating: adopted
type: format
depends-on: [".devbook/tech/desktop.md#msix-packaging"]
related: [".devbook/architecture/07-deployment-view.md#installation-and-updates"]
```

The XML manifest that turns a bare MSIX into an updatable install; its update
checks and how it is generated are
[Installation and Updates](../architecture/07-deployment-view.md#installation-and-updates).

- **Why** — App Installer's `UpdateSettings` gives launch-time and background
  update checks without a custom update server.
