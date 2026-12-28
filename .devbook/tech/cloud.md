# Cloud Stack

```meta
rating: candidate
related: [".devbook/tech/technology-graph.md", ".devbook/architecture/07-deployment-view.md#cloud-deployment-azure"]
```

> The Azure side of the system: a deliberately thin sync service (sync
> coordination, webhook forwarding, push, and the machine registry). Backlog
> calls no hosted model ([local ADR 0095 §1](../architecture/adr/0095-model-calls-and-audio.md)).
>
> [.NET Aspire](shared.md#net-aspire) runs this service locally. It composes
> every channel, so it lives in `shared.md`.

## ASP.NET Core Minimal APIs

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/shared.md#aspnet-core", ".devbook/tech/shared.md#c-language"]
related: [".devbook/architecture/04-solution-strategy.md#thin-cloud-rich-desktop", ".devbook/architecture/09-architecture-decisions.md"]
alternatives: ["Azure Functions", "Controller-based ASP.NET Core"]
```

The HTTP surface of the cloud service.

- **Used for** — `Backlog.Sync.Api`, which serves two groups of endpoints.
  `/api/sync/devices/*` handles registration, pairing-code, pairing, and token.
  The bearer-protected `/api/sync/inbox` handles capture, list, edit, and acknowledge.
  Webhook intake, push dispatch, and the remote PC registry are to follow.
- **Why** — the organization's governed .NET stack for services; minimal APIs fit
  a handful of endpoints. The API head sits over the `Backlog.Modules.Sync`
  module, with its stores and Azure channels folded into it
  (the Cosmos stores over `Backlog.Infrastructure.Cosmos`).

## Microsoft.AspNetCore.Authentication.JwtBearer

```meta
rating: adopted
type: package
version: "11.0.1"
depends-on: [".devbook/tech/shared.md#aspnet-core"]
related: [".devbook/architecture/adr/guidelines/0011-security.md", ".devbook/domain/sync/context.md"]
```

Validates the device token on every sync request.

- **Used for** — `Backlog.Sync.Api`'s authentication pipeline. On every
  request, with no server-side session, it checks issuer, audience, lifetime,
  signature, and a pinned signing algorithm, ahead of the owner-scoping
  authorization filter.
- **Why** — inherited ADR 0011 requires stateless validation of every field on a
  device-session JWT, and this is the governed package that does it.

## Microsoft.IdentityModel.JsonWebTokens

```meta
rating: adopted
type: package
version: "8.25.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/domain/sync/context.md"]
```

The token library the sync service issues its own device tokens with.

- **Used for** — `JwtDeviceTokenIssuer` minting the 30-minute HS256 device
  token (`sub`, `owner_id`, `jti`, `iat`, `nbf`, `exp`) that a device presents
  on every sync call.
- **Why** — it is a direct reference, and its central pin also applies to the copy
  `Microsoft.AspNetCore.Authentication.JwtBearer` brings in transitively, so
  signing and validation share one build of the library.

## Microsoft.AspNetCore.OpenApi

```meta
rating: adopted
type: package
version: "11.0.1"
depends-on: [".devbook/tech/shared.md#aspnet-core"]
```

Generates the OpenAPI document for the sync API.

- **Used for** — `AddOpenApi()` and an anonymous `MapOpenApi()` in
  `Backlog.Sync.Api`.
- **Why** — the first-party generator for minimal APIs, with no Swashbuckle
  dependency.

## Scalar.AspNetCore

```meta
rating: adopted
type: package
version: "3.3.0"
depends-on: [".devbook/tech/cloud.md#microsoftaspnetcoreopenapi"]
related: [".devbook/domain/sync/context.md#interfaces"]
```

Renders the sync API's OpenAPI document as an interactive API reference.

- **Used for** — `MapScalarApiReference()` at `/scalar` in `Backlog.Sync.Api`, in
  Development only, beside `MapOpenApi()`.
- **Why** — the API reference org ADR 0009 names; it reads the
  first-party document and adds no generator of its own.

## Azure.Identity

```meta
rating: adopted
type: package
version: "1.21.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/tech/cloud.md#azure-web-pubsub"]
```

Microsoft Entra token credentials.

- **Used for** — `Backlog.Sync.Api/WebPubSub` reaches the hub
  through `Aspire.Azure.Messaging.WebPubSub`, which registers the service client
  with `DefaultAzureCredential`. In Azure that resolves to the sync service's
  managed identity. `Backlog.Sync.Api/Security` reads the signing key and the named
  secrets from [Key Vault](#azure-key-vault) with `ManagedIdentityCredential`.
- **Why** — the governed way to obtain an Entra token, so the sync service holds
  no key.

## Azure Container Apps

```meta
rating: trial
type: platform
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis"]
related: [".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/architecture/07-deployment-view.md#release", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md"]
alternatives: ["Azure App Service"]
```

The compute host for the cloud service: one consumption-plan container app,
scaled to zero, as [Cloud Deployment](../architecture/07-deployment-view.md#cloud-deployment-azure)
and [Provisioning and Delivery](../architecture/07-deployment-view.md#provisioning-and-delivery) describe.

- **Why** — scale-to-zero costs nothing while nobody syncs
  ([local ADR 0087](../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).
- **Rating** — `trial`: the `Deploy Sync` workflow has completed only a `preview`
  run, and no second device has synced against the service in real use.

## Azure Maps

```meta
rating: candidate
type: service
related: [".devbook/tech/desktop.md#leaflet", ".devbook/architecture/03-context-and-scope.md#external-interfaces", ".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md"]
alternatives: ["MapTiler", "OpenStreetMap tiles and Nominatim", "OpenFreeMap"]
```

The map service behind the Events map, on the EU endpoint, called from the Events
module's `AzureMaps/` folder, `Backlog.Modules.Events/AzureMaps/`. Built; the account is not yet provisioned.

- **Used for** — two calls the desktop makes itself, with the key it stores:
  - **Render**, Get Map Tile: the raster road tiles the map shows.
  - **Search**, Get Geocoding: the point for an event address, once per saved change.
- **Why** — Backlog already runs in Azure, the free tier covers one person's map, and
  the EU endpoint keeps the address in the EU
  ([local ADR 0101](../architecture/adr/0101-events-its-own-context-and-its-map.md)).

## Azure Cosmos DB

```meta
rating: trial
type: service
related: [".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync", ".devbook/domain/sync/context.md", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md"]
alternatives: ["Azure PostgreSQL", "Azure Table Storage"]
```

The serverless cloud store for cross-device coordination state: one account and
one database, whose containers [Cloud Service](../architecture/05-building-block-view.md#cloud-service)
names and whose keys, identity and retention are
[Cloud Deployment](../architecture/07-deployment-view.md#cloud-deployment-azure).
Local runs use the Cosmos vNext emulator the Aspire AppHost starts.

- **Why** — serverless billing and the change feed as the sync protocol
  ([local ADR 0087](../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).
- **Rating** — `trial`: the hand-deployed sync service reaches it, but no real
  multi-device use has validated it.

## Azure Blob Storage

```meta
rating: trial
type: service
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis"]
related: [".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/tech/cloud.md#azure-cosmos-db"]
```

The attachment store beside the Cosmos replica, provisioned as
[Cloud Deployment](../architecture/07-deployment-view.md#cloud-deployment-azure) describes.
`Backlog.Sync.Api/BlobStorage` uses `Azure.Storage.Blobs` through the
`Aspire.Azure.Storage.Blobs` client integration; locally the AppHost runs Azurite.

- **Why** — a capture carries metadata only, and a device holds no storage
  credential ([local ADR 0087 §9](../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).
- **Rating** — `trial`, like the rest of the Azure tier: provisioned and running,
  not validated by real use.

## Azure Key Vault

```meta
rating: trial
type: service
related: [".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/architecture/adr/guidelines/0011-security.md"]
```

The secret store for the cloud service; what it holds and who reads it are
[Cloud Deployment](../architecture/07-deployment-view.md#cloud-deployment-azure).

- **Why** — no secret lives in app configuration, a Bicep parameter or a GitHub
  secret ([local ADR 0093 §16](../architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#16-a-device-proves-itself-with-a-non-exportable-key)).

## Azure Monitor

```meta
rating: trial
type: service
related: [".devbook/architecture/07-deployment-view.md#provisioning-and-delivery", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md"]
alternatives: ["Aspire dashboard only"]
```

The telemetry sink for the deployed cloud service: a Log Analytics workspace and
a workspace-based Application Insights resource over it, provisioned and capped as
[Provisioning and Delivery](../architecture/07-deployment-view.md#provisioning-and-delivery)
describes. Locally the same signals go to the Aspire dashboard.

- **Why** — the deployed service scales to zero and has no dashboard, so without
  a sink its telemetry ends when the replica does.
- **How** — the container app environment logs through the `azure-monitor`
  destination and a diagnostic setting, because the `log-analytics` destination
  wants the workspace's shared key inline and this deployment issues no keys.

## Azure Web PubSub

```meta
rating: candidate
type: service
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis"]
related: [".devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/domain/notifications/context.md", ".devbook/architecture/05-building-block-view.md#cloud-service"]
alternatives: ["Server-sent events on the sync service"]
```

The realtime channel to the desktops (local ADR 0039).

- **Used for** — telling a desktop to pull the `notifications` container now. A
  desktop holds a WebSocket to one hub, and the sync service publishes to it when
  a notification or a reply lands. The message carries no document.
- **Why** — the hub holds the connections, so the sync service keeps scaling to
  zero ([local ADR 0039](../architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)).
- **How** — the Free tier (`Free_F1`), whose 20 concurrent connections and 20,000
  messages a day cover a personal setup. `infra/sync/main.bicep` declares the
  resource with local auth off and a `notifications` hub that refuses anonymous
  connects. The sync service reaches it with its managed identity, which holds
  the Web PubSub Service Owner role. The service-side client is
  `Aspire.Azure.Messaging.WebPubSub`, in `Backlog.Sync.Api` alone.
  A desktop holds a plain `ClientWebSocket` on the URL that negotiate hands it.
  There is no emulator, so the Aspire run has no hub and polls.
- **Rating** — `candidate`: built and deployed on 2026-11-04, but not yet used
  for real.

## Azure Notification Hubs

```meta
rating: candidate
type: service
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis", ".devbook/tech/cloud.md#firebase-cloud-messaging"]
related: [".devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/domain/notifications/context.md", ".devbook/tech/mobile.md#android"]
alternatives: ["Firebase Cloud Messaging called directly, with workload identity federation"]
```

The push service the sync service sends Android notifications through (local
ADR 0039).

- **Used for** — waking the Android phone with a data-only push that carries a
  notification's id, kind, severity, state, title and summary, and never its
  body.
- **Why** — the sync service talks only to Azure, and the hub relays to
  [Firebase Cloud Messaging](#firebase-cloud-messaging) (FCM)
  ([local ADR 0039](../architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)).
- **How** — the Free tier, which allows one million pushes a month and 500
  devices. It takes no managed identity, so the service holds two rule keys, as
  [Cloud Deployment](../architecture/07-deployment-view.md#cloud-deployment-azure) describes.
  The service-side client is
  `Microsoft.Azure.NotificationHubs` 4.2.0, in
  `Backlog.Sync.Api` alone. It keeps one FCM v1
  installation per phone and sends to the owner's tag. There is no emulator, so
  the Aspire run has no hub and pushes nothing.
- **Rating** — `candidate`: built and deployed on 2026-11-04, but not yet used
  for real; pushes wait on the hub's FCM v1 credential.

## Firebase Cloud Messaging

```meta
rating: candidate
type: service
related: [".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/tech/mobile.md#android", ".devbook/tech/mobile.md#xamarinfirebasemessaging", ".devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md"]
```

The Android push transport behind
[Azure Notification Hubs](#azure-notification-hubs) (local ADR 0039).

- **Used for** — delivering the hub's pushes to the Android phone. The sync
  service never calls it directly.
- **Why** — the native push channel for Android, and Android is the only phone
  platform.
- **How** — a one-time Firebase console setup. Its FCM v1 credential lives only
  inside the hub, entered by hand. The phone takes its token and the data
  messages through [Xamarin.Firebase.Messaging](mobile.md#xamarinfirebasemessaging).
- **Rating** — `candidate` until the first push reaches a phone.
