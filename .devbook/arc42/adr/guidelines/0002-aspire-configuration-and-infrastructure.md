# ADR 0002: Aspire, configuration and infrastructure

```meta
related: [".devbook/arc42/07-deployment-view.md", ".devbook/tech/tooling.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0002 (dated 2026-12-15,
`defaults/arc42/adr/0002-aspire-configuration-and-infrastructure.md`), imported 2026-12-20.

## Decision

**Aspire 17 is mandatory for every app.**

- The AppHost is a `Microsoft.NET.Sdk` project that adds projects by path with
  `AddDotnetProject`. `Aspire.AppHost.Sdk`, `AddProject` and `AddCSharpApp` are obsolete, and
  their diagnostics are never suppressed.
- Every frontend resource calls `.WithBrowserLogs()`.
- Routine development actions, such as resetting a database, are resource commands
  (`WithCommand`), not scripts.
- A resource added, renamed or removed changes `.devbook/arc42/c4/aspire-map.json` in the same
  pull request ([0014](0014-generated-c4-model.md)).

**Configuration and secrets.**

- Configuration binds to options classes with validation and `ValidateOnStart()`. Feature code
  never reads a raw `IConfiguration` key.
- Aspire parameters are the source of settings and secrets. Nothing secret is committed.
- Managed identity is used wherever the target supports it.
- Tokens the app must keep are protected; API tokens are stored only as hashes.

**Infrastructure.** Aspire is the infrastructure code: `aspire publish` generates the Bicep and
`aspire deploy` applies it. There is no second tool and no portal change. Alert rules are
modelled in the AppHost.

## How Backlog applies it

- `src/Aspire/Backlog.Aspire.AppHost` orchestrates the sync service, Cosmos and Azurite
  emulators, the two web harnesses, the storybook, the app heads and the VS Code extension.
- `desktop`, `mobile-android`, `mobile-maui`, `ide-vscode-build` and `ide-vscode-host` start on
  demand. Seeing them `NotStarted` is expected.
- **Every host binds `localhost:0`.** Ports are assigned per run: read them from the dashboard,
  and use `--isolated` for a worktree or parallel session.
- The harnesses and the storybook call `WithBrowserLogs`. Resetting local data and forgetting a
  phone pairing are resource commands.
- `SyncDeployment.AddPublishedSyncSettings` models the sync tier's parameters, Application
  Insights component and exception alert in publish mode.
- These options classes validate on start: `SyncTokenOptions`, `SyncAttachmentOptions`,
  `ConnectorOptions`, `OwnerOptions`, `GitHubOAuthOptions`, `CosmosOptions` and
  `SpecManagerOptions`. `OptionsValidationTests` holds the rule.
- The sync service's section names follow its module: `Modules:Sync:Tokens` holds the signing key,
  issuer, audience and lifetime. Outside Development a missing or short key fails the start.
- The MAUI desktop head has no generic host to run the start validation. A bad
  `SpecManager__BaseUrl` fails there when the question source is resolved, before the first window.

## Deviations and gaps

- **The sync tier deploys from hand-written Bicep through `azd`**
  ([local ADR 0087 §4](../0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)), not
  through `aspire publish` and `aspire deploy`.
- **The installed desktop app takes the sync address from outside service discovery.** The
  shipped package is never started by an AppHost. `SyncServiceEndpoint` therefore reads the URL
  entered on Settings → Devices, then `BACKLOG_SYNC_URL`, then the service-discovery name. The
  Devices tab names the source in use.
- **A few registrations read a raw configuration key**, among them the Cosmos account endpoint, the Key Vault
  address and the Notification Hubs connection string. Each is read at start-up by the
  registration that owns it, never by feature code.
