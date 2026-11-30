# Desktop Stack

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/arc42/07-deployment-view.md#local-deployment-desktop"]
```

> The canonical, local-first Windows client. It owns the data and runs capture
> locally, so this is the richest layer of the graph.

## Windows

```meta
rating: adopted
type: platform
related: [".devbook/arc42/07-deployment-view.md#local-deployment-desktop"]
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
related: [".devbook/arc42/04-solution-strategy.md#technology-choices", ".devbook/arc42/adr/0001-desktop-stack-maui-blazor-hybrid.md"]
```

The native Windows head that `.devbook/tech/shared.md#net-maui` uses on this platform.

- **Used for** — the desktop client's native shell, windowing, and OS
  integration, and the WebView2 surface that renders the UI
  (`.devbook/tech/shared.md#blazor-hybrid`).
- **Why** — [ADR 0001](../arc42/adr/0001-desktop-stack-maui-blazor-hybrid.md)
  chose a MAUI shell over a plain WinUI 3 app, and MAUI's Windows head is WinUI 3.
  The app is Razor components, not WinUI XAML, and keeps WinUI 3's native
  filesystem access and background workers.

## WebView2

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/desktop.md#windows-app-sdk"]
related: [".devbook/tech/shared.md#blazor-hybrid", ".devbook/tech/testing.md#playwright", ".devbook/arc42/adr/0001-desktop-stack-maui-blazor-hybrid.md"]
```

The Chromium-based embedded browser the desktop UI renders in.

- **Used for** — hosting the `BlazorWebView` that draws every screen. It also
  exposes a Chrome DevTools Protocol (CDP) debugging port, so Playwright can
  attach to the running desktop app, not only the web harness.
- **Why** — that port is one of the two decisive reasons ADR 0001 chose Blazor
  Hybrid over plain MAUI XAML. It is why Debug builds stay unpackaged: MSIX would
  break the Aspire desktop resource and the CDP attach.

## Leaflet

```meta
rating: candidate
type: library
depends-on: [".devbook/tech/desktop.md#webview2"]
related: [".devbook/tech/cloud.md#azure-maps", ".devbook/tech/shared.md#mermaid", ".devbook/arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md"]
alternatives: ["MapLibre GL JS"]
```

The JavaScript map library behind the Events map, vendored at 1.9.4; the map is built on it.

- **Used for** — drawing the Azure Maps raster tiles, panning and zooming. Pins and
  controls are the component library's buttons, placed by Leaflet's projection.
- **Why** — small, BSD-licensed, and needs no WebGL for raster tiles
  ([local ADR 0061](../arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md)).
  It is vendored under `Backlog.UI.Components/wwwroot/lib/leaflet/`, as Mermaid is,
  so it loads with the network down.

## Local Task Store

```meta
rating: adopted
type: library
depends-on: [".devbook/tech/shared.md#sqlite", ".devbook/tech/shared.md#microsoftdatasqlite", ".devbook/tech/shared.md#json"]
related: [".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync"]
alternatives: ["Markdown files with YAML frontmatter", "LiteDB"]
```

The file-backed persistence layer, implemented in-app rather than bought in.

- **Used for** — `Backlog.Infrastructure.Sqlite` holds the tables
  [SQLite](shared.md#sqlite) lists. `RootedSqliteTaskRepository`,
  `RootedSqliteRoadmapPlanRepository` and `RootedSqliteInboxRepository` bind them
  to the user's workspace root, so the desktop head and the web harness open the
  same database the same way. Each adapter creates only its own tables. Settings
  and feature flags stay JSON files beside the database, per device on purpose.
- **Why** — [ADR 0003](../arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md)
  chose one self-consistent database over a markdown-document store with two
  derived indexes. Markdown remains the *content* of an entry, as a text column.

## Background Workers

```meta
rating: candidate
type: library
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/arc42/04-solution-strategy.md#thin-cloud-rich-desktop"]
```

In-process hosted services that poll external sources on the local machine.

- **Used for** — YouTube, website, and email capture; GitHub issue sync; and
  stale-item detection.
- **Why** — keeping fetching local is what keeps external credentials off the
  cloud (quality goal 2).
- **Why `candidate`** — no hosted service is implemented yet, and the capture
  paths run on demand.

## System.Security.Cryptography.ProtectedData

```meta
rating: adopted
type: package
version: "11.0.0"
depends-on: [".devbook/tech/desktop.md#windows", ".devbook/tech/shared.md#net-runtime"]
related: [".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md#identity", ".devbook/arc42/adr/0030-stored-credentials-go-through-the-os-protected-envelope.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/domain/sync/features.md#pairing-a-device", ".devbook/domain/sync/domain.md#registration-credential", ".devbook/domain/sync/domain.md#device-key"]
```

The .NET wrapper over the Windows Data Protection API (DPAPI).

- **Used for** — every credential the app stores, under `CurrentUser` scope:
  - `DpapiDeviceCredentialStore` in `Backlog.Infrastructure.Sync` seals the
    device's registration. It holds a registration credential only for a device
    without a [Device key](../domain/sync/domain.md#device-key), and the desktop
    head's key lives in CNG instead (local ADR 0058 §2). On the desktop head the
    file is `%LOCALAPPDATA%\Backlog\device-credential.json`. Each web harness keeps
    its own copy, so the two harnesses register as distinct devices.
  - `DpapiDeviceKeyStore` seals the desktop web harness's software device key.
  - `DpapiSpecManagerTokenStore` in `Backlog.Infrastructure.SpecManager` seals the
    spec-manager sign-in tokens.
  - `SecretEnvelope` seals the token and key values in `github.json`,
    `claude.json` and `azure-foundry.json`. The GitHub adapter holds it, and the
    Claude and Azure Foundry adapters compile it in.
  - All of them seal through one `UserDpapi` call pair. The GitHub adapter holds
    it, and the Claude, Azure Foundry, Sync and spec-manager adapters compile it
    in, since they share no project it could live in.
- **Why** — it is the OS credential store local ADR 0005's Identity section names
  for Windows. Local ADR 0030 makes it the rule for every stored credential.
  The app has no key to generate, rotate, or leak.

## Model Context Protocol C# SDK

```meta
rating: adopted
type: package
version: "2.4.0"
depends-on: [".devbook/tech/shared.md#aspnet-core", ".devbook/tech/shared.md#net-runtime"]
related: [".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/tech/ai-development.md#model-context-protocol-servers"]
```

The `ModelContextProtocol` packages behind the desktop app's own MCP server.

- **Used for** — `ModelContextProtocol.Core` in `Backlog.Infrastructure.Mcp`
  defines the tools, and `Backlog.Desktop.UI` references `ModelContextProtocol`.
  `ModelContextProtocol.AspNetCore` in the desktop head and its web harness hosts
  the Streamable HTTP endpoint that agents reach as the `backlog` server.
- **Why** — local ADR 0012 puts the server inside the running app, so it reads
  the store the person does. The official SDK carries the protocol; the
  repository writes only tools.

## Microsoft.CodeAnalysis.CSharp

```meta
rating: adopted
type: package
version: "5.12.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/arc42/adr/0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md#3-the-code-level-is-syntax-trees-only", ".devbook/arc42/05-building-block-view.md"]
```

Roslyn's C# parser, used for syntax trees and nothing else.

- **Used for** — `CSharpCodeReader` in `Backlog.Infrastructure.Devbook` reads the
  Code level of the C4 zoom surface. It parses each `*.cs` under a component's folder with
  `CSharpSyntaxTree.ParseText` and lists the types, their members, and the uses
  between types it can see by name. It reads on demand and caches by the files'
  timestamps. The package reaches only the desktop side: the mobile head does
  not reference the Devbook adapter.
- **Why** — local ADR 0046 §3 draws level 4 from the source and never from an
  authored diagram. Syntax trees need only the files, so nothing compiles or
  restores and no SDK has to match. A clone the app never builds reads the same
  as one it does. A branch snapshot carries the devbook folders and no source, so
  its Code view has nothing to parse. Because nothing is compiled, the package
  version need not follow the SDK's compiler.

## GitHub CLI

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#github-platform"]
related: [".devbook/arc42/04-solution-strategy.md#thin-cloud-rich-desktop"]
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
  holds no github.com token or points at another host. The clients above the seam
  (issues, activity, billing, identity) never see a token.
- **Why** — it reuses the developer's authenticated GitHub session and is already
  the mandated tool for GitHub operations in this repository.

## MSIX Packaging

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/desktop.md#windows-app-sdk"]
related: [".devbook/arc42/07-deployment-view.md#installation-and-updates", ".devbook/tech/tooling.md#powershell"]
```

The packaging and update format for the Windows client.

- **Used for** — building the desktop app as a signed, sideloadable MSIX and
  installing/updating it on the user's machines.
- **Why** — the standard distribution model for Windows App SDK applications.
- **How** — Release builds for Windows switch to `WindowsPackageType=MSIX` and
  emit a single signed MSIX (`AppxBundle=Never`, `SideloadOnly`). Debug stays
  unpackaged (`WindowsPackageType=None`), so the Aspire desktop resource and
  Playwright's WebView2 CDP attach keep working. The MSIX is published as a GitHub
  Release asset and sideloaded, not distributed through the Microsoft Store. Its
  `Identity Name` (`JSdotNet.Backlog.Desktop`) and `Publisher` (`CN=JSdotNet`)
  must match the App Installer's `MainPackage` exactly, or updates will not apply.
  The package is self-signed, so the target machine must trust the signing
  certificate before the first install.
- **Where it writes** — the manifest sets
  `desktop6:FileSystemWriteVirtualization` to `disabled`, with the
  `unvirtualizedResources` capability that requires. The packaged app writes to
  the `%LOCALAPPDATA%\Backlog` named on the Storage settings page, not the
  package's `LocalCache\Local` redirect. Earlier installs left state in the
  redirect, and `PackagedAppData` adopts it on first start (see
  [Installation and Updates](../arc42/07-deployment-view.md#installation-and-updates)).
- **Checking a manifest change** — only a packaged Release build runs MakeAppx
  over the manifest, and PR CI builds with `WindowsPackageType=None`. Check a
  manifest change with an unsigned local publish
  (`-p:AppxPackageSigningEnabled=false`, MSIX left on).

## App Installer (`.appinstaller`)

```meta
rating: adopted
type: format
depends-on: [".devbook/tech/desktop.md#msix-packaging"]
related: [".devbook/arc42/07-deployment-view.md#installation-and-updates"]
```

The XML manifest that turns a bare MSIX into an updatable install.

```mermaid
sequenceDiagram
    participant Release as Release workflow
    participant GH as GitHub Releases
    participant Windows as App Installer (Windows)
    participant App as Desktop app
    participant PM as PackageManager
    Release->>Release: New-AppInstaller.ps1 fills the template
    Release->>GH: publish the MSIX and the .appinstaller
    Windows->>GH: check on launch and in the background
    App->>PM: version clicked: is there an update?
    PM-->>App: yes
    App->>GH: read the .appinstaller back
    GH-->>App: MainPackage/@Version
    App->>App: the update window names the version
```

- **Used for** — declaring the stable update source and the current package, so
  the app can check for and pull newer versions from GitHub Releases.
- **Why** — App Installer's `UpdateSettings` (`OnLaunch` and
  `AutomaticBackgroundTask`) gives launch-time and background update checks
  without a custom update server. Clicking the version in the app header drives
  the same mechanism through `PackageManager`.
- **How** — `build/New-AppInstaller.ps1` generates it from
  `build/Backlog.Desktop.appinstaller.template` during the release workflow. Its
  own `Uri` points at the stable `latest` release download. A tag, dispatch or
  Deploy All release takes Latest; a scheduled nightly takes it only when no
  higher-versioned release holds it. `MainPackage/@Uri` points at the tagged
  release asset. `Name`, `Publisher`, and `ProcessorArchitecture` match the
  signed MSIX.
- **Version name** — `PackageManager` only answers whether an update exists, so
  the app reads the manifest back through `AppInstallerManifest` to name the
  version. If the manifest is unreachable, the update is offered without one.
