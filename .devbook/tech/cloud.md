# Cloud Stack

```meta
rating: candidate
related: [".devbook/tech/technology-graph.md", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure"]
```

> The Azure side of the system: a deliberately thin sync service (sync
> coordination, webhook forwarding, push, and the machine registry) and the
> managed AI service the desktop calls.
>
> [.NET Aspire](shared.md#net-aspire) runs this service locally. It composes
> every channel, so it lives in `shared.md`.

## ASP.NET Core Minimal APIs

```meta
rating: adopted
type: framework
depends-on: [".devbook/tech/shared.md#aspnet-core", ".devbook/tech/shared.md#c-language"]
related: [".devbook/arc42/04-solution-strategy.md#thin-cloud-rich-desktop", ".devbook/arc42/09-architecture-decisions.md"]
alternatives: ["Azure Functions", "Controller-based ASP.NET Core"]
```

The HTTP surface of the cloud service.

- **Used for** — `Backlog.Modules.Sync.Api`, which serves two groups of endpoints.
  `/api/sync/devices/*` handles registration, pairing-code, pairing, and token.
  The bearer-protected `/api/sync/inbox` handles capture, list, edit, and acknowledge.
  Webhook intake, push dispatch, and the remote PC registry are to follow.
- **Why** — the organization's governed .NET stack for services; minimal APIs fit
  a handful of endpoints. The API head sits over the `Backlog.Modules.Sync`
  module, with its stores and Azure channels in `Backlog.Modules.Sync.Api.Adapters`
  (the Cosmos stores over `Backlog.Infrastructure.Cosmos`).

## Microsoft.AspNetCore.Authentication.JwtBearer

```meta
rating: adopted
type: package
version: "11.0.0"
depends-on: [".devbook/tech/shared.md#aspnet-core"]
related: [".devbook/arc42/adr/guidelines/0012-authentication-external-identity-providers.md", ".devbook/arc42/08-crosscutting-concepts.md#task-sync"]
```

Validates the device token on every sync request.

- **Used for** — `Backlog.Modules.Sync.Api`'s authentication pipeline. On every
  request, with no server-side session, it checks issuer, audience, lifetime,
  signature, and a pinned signing algorithm, ahead of the owner-scoping
  authorization filter.
- **Why** — inherited ADR 0012 requires stateless validation of every field on a
  device-session JWT, and this is the governed package that does it.

## Microsoft.IdentityModel.JsonWebTokens

```meta
rating: adopted
type: package
version: "8.23.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/arc42/08-crosscutting-concepts.md#task-sync"]
```

The token library the sync service issues its own device tokens with.

- **Used for** — `JwtDeviceTokenIssuer` minting the 30-minute HS256 device
  token (`sub`, `owner_id`, `jti`, `iat`, `nbf`, `exp`) that a device presents
  on every sync call.
- **Why** — it is a direct reference at the version
  `Microsoft.AspNetCore.Authentication.JwtBearer` already resolves transitively,
  so signing and validation share one build of the library.

## Microsoft.AspNetCore.OpenApi

```meta
rating: adopted
type: package
version: "11.0.0"
depends-on: [".devbook/tech/shared.md#aspnet-core"]
```

Generates the OpenAPI document for the sync API.

- **Used for** — `AddOpenApi()` and an anonymous `MapOpenApi()` in
  `Backlog.Modules.Sync.Api`.
- **Why** — the first-party generator for minimal APIs, with no Swashbuckle
  dependency.

## Scalar.AspNetCore

```meta
rating: adopted
type: package
version: "3.3.0"
depends-on: [".devbook/tech/cloud.md#microsoftaspnetcoreopenapi"]
related: [".devbook/arc42/08-crosscutting-concepts.md#results-and-errors"]
```

Renders the sync API's OpenAPI document as an interactive API reference.

- **Used for** — `MapScalarApiReference()` at `/scalar` in `Backlog.Modules.Sync.Api`, in
  Development only, beside `MapOpenApi()`.
- **Why** — the API reference org ADR 0004 names; it reads the
  first-party document and adds no generator of its own.

## Azure.Identity

```meta
rating: adopted
type: package
version: "1.21.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/tech/cloud.md#azure-ai-foundry", ".devbook/tech/cloud.md#azure-web-pubsub", ".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md"]
```

Microsoft Entra token credentials.

- **Used for** — three callers, each with the credential it needs:
  - `DeveloperSignInTokenSource` in `Backlog.Infrastructure.AzureFoundry`,
    behind the `IAzureManagementTokenSource` port, reads Foundry cost data from
    the management plane. It uses an explicit `ChainedTokenCredential` of Azure
    CLI, Azure Developer CLI, and Visual Studio, not `DefaultAzureCredential`
    and its probing chain.
  - `AzureFoundryTranscriptionRegistration`, in the same project, gives the
    sync service's transcription client a `ManagedIdentityCredential` for the
    Foundry data plane (local ADR 0045).
  - `Backlog.Modules.Sync.Api.Adapters/WebPubSub` reaches the hub through
    `Aspire.Azure.Messaging.WebPubSub`, which registers the service client with
    `DefaultAzureCredential`. In Azure that resolves to the sync service's
    managed identity.
- **Why** — the governed way to obtain an Entra token, so the sync service holds
  no key. The desktop's chat completions still use the API key and take no
  Entra token.

## Azure Container Apps

```meta
rating: trial
type: platform
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis"]
related: [".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/07-deployment-view.md#release", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md"]
alternatives: ["Azure App Service"]
```

The compute host for the cloud service: one consumption-plan container app,
scaled to zero, as [Cloud Deployment](../arc42/07-deployment-view.md#cloud-deployment-azure)
and [Provisioning and Delivery](../arc42/07-deployment-view.md#provisioning-and-delivery) describe.

- **Why** — scale-to-zero costs nothing while nobody syncs
  ([local ADR 0005](../arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md)).
- **Rating** — `trial`: the `Deploy Sync` workflow has completed only a `preview`
  run, and no second device has synced against the service in real use.

## Azure AI Foundry

```meta
rating: adopted
type: service
related: [".devbook/tech/tooling.md#bicep", ".devbook/tech/tooling.md#azure-cli", ".devbook/tech/cloud.md#azureidentity", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md", ".devbook/arc42/adr/0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md"]
alternatives: ["Anthropic API directly", "local models"]
```

The managed model endpoint the product's own AI features call. It has two
callers, each configured on its own.

- **Used for** — two calls, both made from `Backlog.Infrastructure.AzureFoundry`,
  which keeps the endpoint settings, the credentials, and the HTTP details out of
  the UI and the modules:
  - **Chat completions from the desktop**, with the API key the desktop stores.
  - **Transcription from the sync service.** `AzureFoundryTranscriptionClient`
    sends a phone dictation's audio to the `gpt-4o-transcribe` deployment and
    returns the text, keeping neither (local ADR 0045). It authenticates with the
    sync service's managed identity, which holds Cognitive Services OpenAI User
    on the account. `infra/sync/main.bicep` grants that role only once
    `SYNC_FOUNDRY_ACCOUNT_NAME` names the account.
  - **Meeting transcription from the desktop** (local ADR 0049). The desktop
    sends a downloaded meeting recording to the same client and deployment with
    its own API key, and summarizes the transcript through its chat deployment
    (see **gpt-4o-transcribe** below).
- **Why** — one governed Azure resource with per-model deployments and a content
  filter policy, rather than a vendor key per developer machine.
- **How** — `infra/foundry/main.bicep` declares a `Microsoft.CognitiveServices`
  account of kind `AIServices` and its deployments, each behind a parameter.
  Three models are required. Three are optional: a balanced model, speech
  transcription behind `includeSpeechModel`, and a `text-embedding-3-small`
  deployment behind `includeEmbeddingModel`. The sync service calls the speech
  deployment. The devbook database's semantic tier would call the embedding
  deployment; nothing does yet, and the database is correct without it
  (`.devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md`).
  `.github/workflows/deploy-foundry.yml` runs build → validate → what-if → deploy
  from a self-hosted runner.
- **Local runs** — development runs never touch it: the Aspire AppHost starts
  `Backlog.AzureFoundry.TestService` instead. It points the desktop harness at
  it through `BACKLOG_AZURE_FOUNDRY_LOCAL_ENDPOINT`, for chat and for meeting
  transcription, and the sync service at its transcription stand-in through
  `Modules__Sync__Transcription__Endpoint`, with no credential.

## gpt-4o-transcribe

```meta
rating: trial
type: service
depends-on: [".devbook/tech/cloud.md#azure-ai-foundry"]
related: [".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md", ".devbook/arc42/adr/0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md"]
alternatives: ["gpt-4o-transcribe-diarize", "Azure AI Speech batch transcription", "whisper"]
```

The speech-to-text model deployed on the `backlog-foundry` account, behind
`includeSpeechModel` in `infra/foundry/main.bicep`.

- **Used for** — transcribing a phone dictation through the sync service (local
  ADR 0045), and a meeting recording from the desktop (local ADR 0049). The model
  detects the language itself.
- **Desktop** — `AddAzureFoundryDesktopTranscriptionClient` reads the endpoint,
  the API key and `AzureFoundrySettings.TranscriptionDeployment` (default
  `gpt-4o-transcribe`) on every call; Settings › AI providers shows the deployment
  as *Transcription deployment* on the Azure Foundry AI card. `AdtsRemuxer` reads
  the AAC frames of an ADTS recording and `Mp4AacReader` those of an MP4 or M4A
  one; `AacRemuxer` cuts either into M4A parts of at most five minutes, with no
  codec (local ADR 0049, §3).
  `AzureFoundryInboxRecordingTranscriber` sends them in order, then asks the
  chat deployment for the summary.
- **Limits** — per Microsoft's documentation, read 2026-11-10: 25 MB per request;
  mp3, mp4, mpeg, mpga, m4a, wav and webm only, so AAC in ADTS is remuxed to M4A
  first; 15 to 30 minutes of audio per synchronous request; `json` responses only,
  so no timestamps or speaker labels from the model.
- **Why** — the deployment was already provisioned, and it reuses the Foundry
  client and account both callers have.
- **Rating** — `trial`: dictation and meeting transcription both call it; the
  meeting path landed in PR #1806 and has no record yet of use in practice.

## Azure Maps

```meta
rating: candidate
type: service
related: [".devbook/tech/desktop.md#leaflet", ".devbook/arc42/03-context-and-scope.md#external-interfaces", ".devbook/arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md"]
alternatives: ["MapTiler", "OpenStreetMap tiles and Nominatim", "OpenFreeMap"]
```

The map service behind the Events map, on the EU endpoint, called from the Events
adapters, `Backlog.Modules.Events.Adapters/AzureMaps/`. Built; the account is not yet provisioned.

- **Used for** — two calls the desktop makes itself, with the key it stores:
  - **Render**, Get Map Tile: the raster road tiles the map shows.
  - **Search**, Get Geocoding: the point for an event address, once per saved change.
- **Why** — Backlog already runs in Azure, the free tier covers one person's map, and
  the EU endpoint keeps the address in the EU
  ([local ADR 0061](../arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md)).

## Azure Cosmos DB

```meta
rating: trial
type: service
related: [".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/08-crosscutting-concepts.md#task-sync", ".devbook/arc42/08-crosscutting-concepts.md#session-record-sync", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md"]
alternatives: ["Azure PostgreSQL", "Azure Table Storage"]
```

The serverless cloud store for cross-device coordination state: one account and
one database, whose containers [Cloud Service](../arc42/05-building-block-view.md#cloud-service)
names and whose keys, identity and retention are
[Cloud Deployment](../arc42/07-deployment-view.md#cloud-deployment-azure).
Local runs use the Cosmos vNext emulator the Aspire AppHost starts.

- **Why** — serverless billing and the change feed as the sync protocol
  ([local ADR 0005](../arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md)).
- **Rating** — `trial`: the hand-deployed sync service reaches it, but no real
  multi-device use has validated it.

## Azure Blob Storage

```meta
rating: trial
type: service
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis"]
related: [".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/tech/cloud.md#azure-cosmos-db"]
```

The attachment store beside the Cosmos replica, provisioned as
[Cloud Deployment](../arc42/07-deployment-view.md#cloud-deployment-azure) describes.
`Backlog.Modules.Sync.Api.Adapters/BlobStorage` uses `Azure.Storage.Blobs` through the
`Aspire.Azure.Storage.Blobs` client integration; locally the AppHost runs Azurite.

- **Why** — a capture carries metadata only, and a device holds no storage
  credential ([local ADR 0014](../arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md)).
- **Rating** — `trial`, like the rest of the Azure tier: provisioned and running,
  not validated by real use.

## Azure Key Vault

```meta
rating: trial
type: service
related: [".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/adr/guidelines/0013-authorization-zero-trust.md"]
```

The secret store for the cloud service; what it holds and who reads it are
[Cloud Deployment](../arc42/07-deployment-view.md#cloud-deployment-azure).

- **Why** — no secret lives in app configuration, a Bicep parameter or a GitHub
  secret ([local ADR 0058](../arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md)).

## Azure Monitor

```meta
rating: trial
type: service
related: [".devbook/arc42/07-deployment-view.md#provisioning-and-delivery", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md"]
alternatives: ["Aspire dashboard only"]
```

The telemetry sink for the deployed cloud service: a Log Analytics workspace and
a workspace-based Application Insights resource over it, provisioned and capped as
[Provisioning and Delivery](../arc42/07-deployment-view.md#provisioning-and-delivery)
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
related: [".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/08-crosscutting-concepts.md#notifications", ".devbook/arc42/05-building-block-view.md#cloud-service"]
alternatives: ["Server-sent events on the sync service"]
```

The realtime channel to the desktops (local ADR 0039).

- **Used for** — telling a desktop to pull the `notifications` container now. A
  desktop holds a WebSocket to one hub, and the sync service publishes to it when
  a notification or a reply lands. The message carries no document.
- **Why** — the hub holds the connections, so the sync service keeps scaling to
  zero ([local ADR 0039](../arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)).
- **How** — the Free tier (`Free_F1`), whose 20 concurrent connections and 20,000
  messages a day cover a personal setup. `infra/sync/main.bicep` declares the
  resource with local auth off and a `notifications` hub that refuses anonymous
  connects. The sync service reaches it with its managed identity, which holds
  the Web PubSub Service Owner role. The service-side client is
  `Aspire.Azure.Messaging.WebPubSub`, in `Backlog.Modules.Sync.Api.Adapters` alone.
  A desktop holds a plain `ClientWebSocket` on the URL that negotiate hands it.
  There is no emulator, so the Aspire run has no hub and polls.
- **Rating** — `candidate`: built and deployed on 2026-11-04, but not yet used
  for real.

## Azure Notification Hubs

```meta
rating: candidate
type: service
depends-on: [".devbook/tech/cloud.md#aspnet-core-minimal-apis", ".devbook/tech/cloud.md#firebase-cloud-messaging"]
related: [".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/08-crosscutting-concepts.md#notifications", ".devbook/tech/mobile.md#android"]
alternatives: ["Firebase Cloud Messaging called directly, with workload identity federation"]
```

The push service the sync service sends Android notifications through (local
ADR 0039).

- **Used for** — waking the Android phone with a data-only push that carries a
  notification's id, kind, severity, state, title and summary, and never its
  body.
- **Why** — the sync service talks only to Azure, and the hub relays to
  [Firebase Cloud Messaging](#firebase-cloud-messaging) (FCM)
  ([local ADR 0039](../arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)).
- **How** — the Free tier, which allows one million pushes a month and 500
  devices. It takes no managed identity, so the service holds two rule keys, as
  [Cloud Deployment](../arc42/07-deployment-view.md#cloud-deployment-azure) describes.
  The service-side client is
  `Microsoft.Azure.NotificationHubs` 4.2.0, in
  `Backlog.Modules.Sync.Api.Adapters` alone. It keeps one FCM v1
  installation per phone and sends to the owner's tag. There is no emulator, so
  the Aspire run has no hub and pushes nothing.
- **Rating** — `candidate`: built and deployed on 2026-11-04, but not yet used
  for real; pushes wait on the hub's FCM v1 credential.

## Firebase Cloud Messaging

```meta
rating: candidate
type: service
related: [".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/tech/mobile.md#android", ".devbook/tech/mobile.md#xamarinfirebasemessaging", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md"]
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
