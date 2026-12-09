targetScope = 'resourceGroup'

// Sync infrastructure for local ADR 0005 — an Azure-hosted task replica carries
// multi-device sync. Provisioned and deployed with `azd`; see docs/deployment/sync.md.
//
// The resource group itself is NOT created here. It is created by hand once, the
// same way infra/foundry/ expects one to exist, so a mis-typed environment name
// cannot spawn a second group nobody notices paying for.

@minLength(1)
@maxLength(24)
@description('Environment name. azd supplies this from AZURE_ENV_NAME; it seeds every resource name and the azd-env-name tag.')
param environmentName string

@minLength(1)
@description('Azure region for every resource. azd supplies this from AZURE_LOCATION.')
param location string = resourceGroup().location

// West Europe and North Europe both refuse new Cosmos accounts for this subscription
// ("high demand in <region>", ServiceUnavailable, zone redundancy off or not; the fix each
// offers is a region-access request), so the account lives next to the Foundry account
// instead. Cross-region latency from the container app is a few milliseconds on a store
// that is written by a sync round-trip, not a request path.
@minLength(1)
@description('Azure region for the Cosmos account. azd supplies this from AZURE_COSMOS_LOCATION; defaults to swedencentral.')
param cosmosLocation string = 'swedencentral'

@description('Container image for the sync service. Left empty on the first provision so a public placeholder runs; azd sets it to the built image on every deploy after that.')
param containerImage string = ''

@description('Cosmos DB database holding the replica containers — tasks, sessions, annotations, devbookSubjects, factoryConfigurations, knowledgeEvents, notifications and notificationReplies — and the two registry containers beside them.')
param databaseName string = 'backlog'

// ADR 0005 fixes this at 180 days. It is provisioned rather than written into
// service code so the retention stays an infrastructure setting, per that
// record's "retention is Cosmos TTL, not code".
@description('Seconds a task tombstone survives in the tasks container. ADR 0005 fixes this at 180 days.')
param taskTombstoneTtlSeconds int = 15552000

@description('Seconds a session record survives in the sessions container. ADR 0005 fixes this at 12 months.')
param sessionRetentionSeconds int = 31536000

@description('Seconds an annotation tombstone survives in the annotations container. Local ADR 0011 keeps it at the same 180 days as a task tombstone.')
param annotationTombstoneTtlSeconds int = 15552000

@description('Seconds a notification survives in the notifications container after it left Open. Local ADR 0039 fixes this at 30 days.')
param notificationSettledTtlSeconds int = 2592000

@description('Seconds an open notification survives after its last push. Not a deadline: the owner desktop re-pushes an open notification well inside it; this is what lets an owner unpaired for good leave nothing behind (local ADR 0039).')
param notificationOpenTtlSeconds int = 7776000

@description('Seconds an unprocessed reply survives in the notificationReplies container. The owner instance deletes each reply once processed; this is the backstop for one that never comes back.')
param notificationReplyTtlSeconds int = 2592000

@description('Days Log Analytics keeps ingested telemetry. Application observability only — no domain data reaches this workspace.')
param logRetentionInDays int = 30

// An emergency stop, not a budget knob. In September 2026 a sibling project
// (spec-manager) paid ~$688 for one month of Log Analytics after stale container
// revisions logged a stack trace every five seconds with nothing capping the
// volume. Backlog cannot reach that state the same way — the sync app runs in
// Single revision mode and scales to zero — but the workspace should still refuse
// to bill an incident without limit. Once the quota is hit Azure drops everything
// for the rest of the day, exceptions included; that is intended: on such a day
// the volume is the incident, and the first lines already say what went wrong.
// 1 GB is far above a normal day for a scale-to-zero personal tool and bounds a
// repeat of that incident at roughly $3/day.
@minValue(1)
@description('Daily ingestion cap of the Log Analytics workspace, in GB. Emergency stop against runaway logging; Azure discards further ingestion for the rest of the day once it is reached.')
param logDailyQuotaGb int = 1

// The vault the sync service reads its device-token signing key from (local ADR 0058),
// through its managed identity. A fixed name rather than one derived from the resource
// token: it was created by hand once (docs/deployment/sync.md) and the rotation procedure
// and the GitHub OAuth client secret both name it. Key Vault names are global, and the
// plain kv-backlog-sync is taken outside this tenant, hence the region suffix.
@minLength(3)
@maxLength(24)
@description('Name of the Key Vault holding the secrets of the sync service: the device-token signing key and the GitHub OAuth client secret.')
param keyVaultName string = 'kv-backlog-sync-we'

// The owner's sign-in (local ADR 0058 §1). The sync service enrols a first device, and
// recovers a lost owner, only for the GitHub user whose numeric id this is, signed in
// through the "Backlog sync" OAuth App whose client id follows. Neither is a secret: a
// GitHub user id is public, and an OAuth client id is sent to every browser that signs
// in. The client secret is the vault's github-oauth-client-secret. Outside Development
// the service refuses to start without all three.
@description('Numeric GitHub user id of the owner; the only account that can enrol a device. `gh api user --jq .id`.')
param ownerGitHubUserId string = '7655166'

@description('Client id of the "Backlog sync" GitHub OAuth App the owner signs in through.')
param gitHubOAuthClientId string = 'Ov23liBu5KgGALI2x3F2'

// The owner id the owner's devices join, from the azd value SYNC_OWNER_ID
// (main.parameters.json). Empty derives it from ownerGitHubUserId; set it to an owner
// minted before sign-in existed to keep its data. Unset while another owner's devices are
// on record, the service refuses enrolment and recovery rather than orphan them.
@description('Existing owner id (GUID) the devices of the owner join; empty derives one from the GitHub user id.')
param ownerId string = ''

// The Foundry account the dictation relay calls (local ADR 0045). It is provisioned by
// infra/foundry/, not here: this template only grants the sync identity Cognitive Services
// OpenAI User on it and points the container at its endpoint. The group defaults to this
// one, which is where both templates are deployed.
//
// Off by default, on purpose. The relay needs the account to carry the transcription
// deployment, and infra/foundry/ deploys gpt-4o-transcribe only behind includeSpeechModel,
// which defaults to false. Pointed at an account without it, every call is a 404
// DeploymentNotFound that reads as a 502, and the phone shows a failed turn instead of
// falling back to on-device. An empty name grants nothing and sets no endpoint, so the route
// answers 503 and every phone dictates on the device. Set it — through the azd environment
// value SYNC_FOUNDRY_ACCOUNT_NAME (main.parameters.json), e.g. 'backlog-foundry' — only once
// that account's speech deployment exists (backlog-ai.bicepparam turns it on).
@description('Name of the existing Foundry account the dictation relay transcribes through; it must carry the transcriptionDeployment. Empty (the default) turns cloud dictation off.')
param foundryAccountName string = ''

@description('Resource group of the Foundry account. Defaults to this resource group.')
param foundryResourceGroupName string = resourceGroup().name

@description('Foundry transcription deployment the dictation relay calls (infra/foundry/ declares gpt-4o-transcribe behind includeSpeechModel).')
param transcriptionDeployment string = 'gpt-4o-transcribe'

@description('Azure OpenAI api-version of the transcription call.')
param transcriptionApiVersion string = '2025-03-01-preview'

@description('Tags applied to every resource.')
param tags object = {
  workload: 'Backlog'
  component: 'sync'
  managedBy: 'azd'
}

// azd matches a deployed resource to an environment through this tag, so it is
// merged into every resource rather than left to the caller's tags object.
var allTags = union(tags, {
  'azd-env-name': environmentName
})

// One token per (resource group, environment) pair keeps the globally unique
// names — Cosmos account, container registry — stable across re-runs.
var resourceToken = toLower(uniqueString(resourceGroup().id, environmentName))

var cosmosAccountName = 'cosmos-${resourceToken}'
var registryName = 'acr${resourceToken}'
var logAnalyticsName = 'log-${resourceToken}'
var appInsightsName = 'appi-${resourceToken}'
var identityName = 'id-sync-${resourceToken}'
var containerAppsEnvironmentName = 'cae-${resourceToken}'
var containerAppName = 'ca-sync-${resourceToken}'
// Storage account names are 3-24 lowercase letters and digits, no hyphen, and
// globally unique; 'st' plus the 13-character token fits.
var storageAccountName = 'st${resourceToken}'
var webPubSubName = 'wps-${resourceToken}'

// The one hub the desktops connect to (local ADR 0039 §4). The service reads the same
// name from Sync__WebPubSub__Hub, so the two are written down here once.
var notificationsHubName = 'notifications'

// The Android push (local ADR 0039 §4): a Notification Hubs namespace and the one hub the
// phones' installations live in. The service reads the hub's name from
// Sync__NotificationHubs__Hub, so it is written down here once.
var notificationHubsNamespaceName = 'ntfns-${resourceToken}'
var pushHubName = 'backlog'

// First provision has no built image yet. A public placeholder lets the container
// app and its ingress come up so the rest of the template can be validated; azd
// replaces it on the first `azd deploy`.
var placeholderImage = 'mcr.microsoft.com/k8se/quickstart:latest'
var effectiveImage = empty(containerImage) ? placeholderImage : containerImage

// Built-in role definition ids, by GUID because the names are not addressable in Bicep.
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'
var keyVaultSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'
// Cosmos DB Built-in Data Contributor. A *data-plane* role: it grants no control-plane
// rights over the account, which is the whole point of reaching Cosmos this way.
var cosmosDataContributorRoleId = '00000000-0000-0000-0000-000000000002'
// Storage Blob Data Contributor: read, write and delete blobs, and nothing on the
// account's control plane.
var storageBlobDataContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
// Web PubSub Service Owner: send to groups and mint client access tokens through the
// data-plane REST API. With local auth off, this role is the only way in.
var webPubSubServiceOwnerRoleId = '12cf5a90-567b-43ae-8102-96cf46c7d9b4'

// ---------------------------------------------------------------------------
// Identity
// ---------------------------------------------------------------------------

// User-assigned rather than system-assigned. A system-assigned identity does not
// exist until its container app does, so the AcrPull assignment the app needs in
// order to pull its own image cannot be made before the app is created. Splitting
// the identity out breaks that cycle and lets one deployment grant every role.
resource syncIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
  tags: allTags
}

// ---------------------------------------------------------------------------
// Observability
//
// Application observability only. No task content, no session content and no
// other domain data is written here: a telemetry pipeline samples and drops
// under load, and nothing a dashboard answers from may inherit that.
// ---------------------------------------------------------------------------

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsName
  location: location
  tags: allTags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: logRetentionInDays
    workspaceCapping: {
      dailyQuotaGb: logDailyQuotaGb
    }
    features: {
      enableLogAccessUsingOnlyResourcePermissions: true
    }
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  tags: allTags
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
    IngestionMode: 'LogAnalytics'
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
  }
}

// ---------------------------------------------------------------------------
// Key Vault
// ---------------------------------------------------------------------------

// The sync service's secrets (local ADR 0058), read with its managed identity:
//   sync-token-signing-key      the HMAC key device tokens and pull cursors are signed
//                               with (Modules:Sync:Tokens). Rotation adds a version; the
//                               service accepts the previous version for one token
//                               lifetime plus one refresh interval after the new one is
//                               created. See docs/deployment/sync.md, "Rotating the
//                               signing key".
//   github-oauth-client-secret  the GitHub OAuth App's client secret, stored by hand once
//                               the app is registered; the service reads it as
//                               GitHub:ClientSecret (GitHub__ClientSecret).
// Neither is written by this template: a secret value in a deployment would put it in
// the GitHub environment and in ARM's history, which is what moving it here removes.
//
// RBAC rather than access policies, so the sync identity's access is granted the
// same way every other permission in this template is. Purge protection is left
// off deliberately: this is a personal-scale deployment that has to be tearable
// down, and purge protection cannot be switched off once it is on.
resource keyVault 'Microsoft.KeyVault/vaults@2024-11-01' = {
  name: keyVaultName
  location: location
  tags: allTags
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
    publicNetworkAccess: 'Enabled'
  }
}

resource keyVaultSecretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: keyVault
  name: guid(keyVault.id, syncIdentity.id, keyVaultSecretsUserRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUserRoleId)
    principalId: syncIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// Cosmos DB — the replica store
// ---------------------------------------------------------------------------

// Serverless, and `disableLocalAuth` is what makes "no account keys" a property of
// the account rather than a convention the service is trusted to keep: with local
// auth off, Cosmos will not accept a key even if one leaked. Every caller must
// arrive as an Entra principal holding a data-plane role.
resource cosmosAccount 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' = {
  name: cosmosAccountName
  location: cosmosLocation
  kind: 'GlobalDocumentDB'
  tags: allTags
  properties: {
    databaseAccountOfferType: 'Standard'
    capabilities: [
      {
        name: 'EnableServerless'
      }
    ]
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
    locations: [
      {
        locationName: cosmosLocation
        failoverPriority: 0
        isZoneRedundant: false
      }
    ]
    disableLocalAuth: true
    disableKeyBasedMetadataWriteAccess: true
    minimalTlsVersion: 'Tls12'
    publicNetworkAccess: 'Enabled'
  }
}

resource cosmosDatabase 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-11-15' = {
  parent: cosmosAccount
  name: databaseName
  properties: {
    resource: {
      id: databaseName
    }
  }
}

// Three replica containers, not one — ADR 0005 "Two containers, not one", and
// local ADR 0011 adding the third on the same terms. Each carries its own change
// feed, its own indexing policy and its own TTL, and under serverless another
// container costs nothing. Two more beside them, `devices`
// and `pairingCodes`, hold the registry ADR 0005 Identity describes; they are not
// replicas — no change feed is ever read from them — and they are partitioned
// differently, for a reason given at each one.

// `tasks` — the default indexing policy, because a task is read by id and by owner
// and nothing here knows which other field a later query will want.
//
// defaultTtl is -1: TTL is *enabled* on the container but no document expires on
// its own. A container has one TTL, and a container-level 180 days would expire
// live tasks as readily as tombstones — which ADR 0005 explicitly does not want
// ("a live task document carries no expiry"). So the 180 days is stamped per
// document, on the write that sets `deleted_at`, from the value provisioned as
// Sync__Cosmos__TaskTombstoneTtlSeconds below. Cosmos still does the deleting;
// no reaper runs and no scheduled job can fail silently.
resource tasksContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'tasks'
  properties: {
    resource: {
      id: 'tasks'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `sessions` — a lean custom index. A session record is read by owner and recency
// and by nothing else, so only the owner, the machine, the repository alias and
// the two timestamps are indexed; everything else is excluded. That deliberately
// includes the two activity-interval arrays (`runs` and `waits`, up to 500
// entries each): nothing queries by an interval, and indexing every timestamp in
// them would be the largest index on the account for a lookup nobody makes.
// `/*` excludes them as it stands, so widening the record added no path here.
// The whole record expires at 12 months, so here the TTL genuinely is a container
// setting.
resource sessionsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'sessions'
  properties: {
    resource: {
      id: 'sessions'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: sessionRetentionSeconds
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/ownerId/?'
          }
          {
            path: '/machineId/?'
          }
          {
            path: '/repositoryAlias/?'
          }
          {
            path: '/startedAt/?'
          }
          {
            path: '/lastActivityAt/?'
          }
        ]
        excludedPaths: [
          {
            path: '/*'
          }
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `annotations` — the third replica container (local ADR 0011): a person's
// remarks on Devbook chapters, travelling between their desktops. The task
// container's arrangement rather than the session one's, because an annotation
// is edited and deleted like a task: default indexing, and defaultTtl -1 with
// the 180 days stamped per tombstone from Sync__Cosmos__AnnotationTombstoneTtlSeconds.
resource annotationsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'annotations'
  properties: {
    resource: {
      id: 'annotations'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `devbookSubjects` — the workflow state Backlog keeps for a repository's devbook
// subjects (a change proposal, a decision record, a debt record), travelling between
// a person's desktops on the annotations container's terms. No defaultTtl at all:
// a subject's state is set and never deleted, so there is no tombstone to expire.
resource devbookSubjectsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'devbookSubjects'
  properties: {
    resource: {
      id: 'devbookSubjects'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `factoryConfigurations` — each repository's factory configuration (local ADR 0081 §1),
// one document per repository and record kind, travelling between a person's desktops on the
// devbookSubjects container's terms: the strictly later write wins whole. No defaultTtl at
// all: a factory record is never deleted, so there is nothing to expire. The configurations
// are opaque JSON text the service never queries, so the versions are not indexed.
resource factoryConfigurationsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'factoryConfigurations'
  properties: {
    resource: {
      id: 'factoryConfigurations'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
          {
            path: '/configuration/versions/*'
          }
        ]
      }
    }
  }
}

// `knowledgeEvents` — the knowledge events and event series a person's desktops keep
// (local ADR 0050 §2), travelling between them and on to the phone on the devbookSubjects
// container's terms: the later write wins, and each event rides as an opaque document the
// service never reads. No defaultTtl at all: an event is never deleted on the feed, so there
// is no tombstone to expire.
resource knowledgeEventsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'knowledgeEvents'
  properties: {
    resource: {
      id: 'knowledgeEvents'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
          {
            path: '/document/*'
          }
        ]
      }
    }
  }
}

// `notifications` — the fourth replica container (local ADR 0039): the notifications
// a desktop owner instance publishes, one writer per document. defaultTtl -1 enables
// expiry without expiring anything by itself; the service stamps a notification with
// Sync__Cosmos__NotificationSettledTtlSeconds once it leaves Open, so it goes 30 days
// after it settled, and an open one with Sync__Cosmos__NotificationOpenTtlSeconds, which
// the owner's periodic re-push keeps moving.
resource notificationsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'notifications'
  properties: {
    resource: {
      id: 'notifications'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/notification/*'
          }
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `notificationReplies` — the replies viewers post to notifications, each written once
// and deleted by the owner instance it is addressed to once processed. Queried by
// `ownerInstanceId` within the owner's partition, in `_ts` order. Each reply carries
// Sync__Cosmos__NotificationReplyTtlSeconds as a backstop.
resource notificationRepliesContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'notificationReplies'
  properties: {
    resource: {
      id: 'notificationReplies'
      partitionKey: {
        paths: [
          '/ownerId'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/text/?'
          }
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `devices` — one document per registered device, partitioned on `/id` (the
// device id) rather than on the owner like the replicas above. The read that runs
// on every token mint has only the device id in hand — it is the read that finds
// out who the owner is — so on `/id` it is a point read, and on `/ownerId` it
// would be a cross-partition query on every sync. The two owner-scoped reads
// behind the Devices tab pay for that with a cross-partition count instead, which
// is bounded by how many machines one person owns. Default indexing, so `ownerId`
// is indexed for them. No TTL: a registration lasts until the device is forgotten.
resource devicesContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'devices'
  properties: {
    resource: {
      id: 'devices'
      partitionKey: {
        paths: [
          '/id'
        ]
        kind: 'Hash'
        version: 2
      }
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          {
            path: '/*'
          }
        ]
        excludedPaths: [
          {
            path: '/"_etag"/?'
          }
        ]
      }
    }
  }
}

// `pairingCodes` — one document per live code, partitioned on `/id`, which is the
// code's hash: a code is looked up by hash and by nothing else, so every operation
// is a point read or a conditional replace of one document.
//
// defaultTtl is -1 for the same reason `tasks` has it: the TTL is stamped per
// document, by the write that issues the code, as the code's ten-minute window
// plus a grace. Cosmos reaps the document afterwards; the service's own expiry
// check is what turns a stale code away in the meantime, because TTL reaping is
// lazy. Nothing is indexed but the key — no query ever runs against this
// container.
resource pairingCodesContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'pairingCodes'
  properties: {
    resource: {
      id: 'pairingCodes'
      partitionKey: {
        paths: [
          '/id'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: []
        excludedPaths: [
          {
            path: '/*'
          }
        ]
      }
    }
  }
}

// `connectorCredentials` — the remote connector's client, its refresh tokens and their
// family revocation markers (local ADR 0058 §8), partitioned on `/id`: `client:<client id>`,
// `refresh:<token hash>` (the only handle a refresh has) and `family:<family id>`. Every
// operation is a point read or a conditional write of one document; revoking a family is one
// marker that every token read checks, so no query ever runs and nothing is indexed but the key.
//
// defaultTtl is -1, as on `pairingCodes`: a refresh token carries its own ttl, its remaining
// days plus a grace, and a family marker one that outlives any token of the family; the
// client document carries none, because losing the secret hash disconnects the connector.
resource connectorCredentialsContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'connectorCredentials'
  properties: {
    resource: {
      id: 'connectorCredentials'
      partitionKey: {
        paths: [
          '/id'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: []
        excludedPaths: [
          {
            path: '/*'
          }
        ]
      }
    }
  }
}

// `assertionReplays` — one document per spent device assertion (local ADR 0058 §2),
// partitioned on `/id`: the hash of the device id and the assertion's `jti`. Spending is a
// create of that id, so a second spend is the store's own 409 on whichever instance of the
// service it lands; nothing is read back or queried, so nothing is indexed but the key.
//
// defaultTtl is -1, as on `pairingCodes`: each document carries its own ttl, the minutes
// until the assertion could no longer be taken plus a grace — at most the assertion's
// five-minute lifetime and a two-minute clock skew either side.
resource assertionReplaysContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: 'assertionReplays'
  properties: {
    resource: {
      id: 'assertionReplays'
      partitionKey: {
        paths: [
          '/id'
        ]
        kind: 'Hash'
        version: 2
      }
      defaultTtl: -1
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: []
        excludedPaths: [
          {
            path: '/*'
          }
        ]
      }
    }
  }
}

// The data-plane role the sync service reaches Cosmos with. Scoped to the account,
// which is as narrow as it goes: ADR 0005 Identity records that this grants sight
// of every partition, and that keeping a device inside its own partition is a check
// in the service, not a property of this assignment.
resource cosmosDataContributor 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = {
  parent: cosmosAccount
  name: guid(cosmosAccount.id, syncIdentity.id, cosmosDataContributorRoleId)
  properties: {
    roleDefinitionId: '${cosmosAccount.id}/sqlRoleDefinitions/${cosmosDataContributorRoleId}'
    principalId: syncIdentity.properties.principalId
    scope: cosmosAccount.id
  }
}

// ---------------------------------------------------------------------------
// Attachment store (local ADR 0014)
//
// Where a capture's files wait between the phone that uploaded them and the
// desktop that fetches them. Bytes only: the capture document in Cosmos carries
// their metadata. Every byte goes in and out through the sync service, so nothing
// here is public and no key is ever usable.
// ---------------------------------------------------------------------------

resource storageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageAccountName
  location: location
  tags: allTags
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    accessTier: 'Hot'
    // The Cosmos account's disableLocalAuth, for Storage: the account keys cannot
    // be used even by someone who obtained them. The service reaches the blobs
    // with its managed identity and nothing else does.
    allowSharedKeyAccess: false
    allowBlobPublicAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storageAccount
  name: 'default'
}

resource attachmentsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'attachments'
  properties: {
    publicAccess: 'None'
  }
}

// The backstop behind the acknowledgement's release: any attachment not modified
// for 30 days is deleted — the uploads whose capture never arrived, and the
// releases that failed. Thirty days is far longer than a conference trip and far
// shorter than the 180-day tombstone horizon; a desktop away longer loses a waiting
// capture's files but not the capture (ADR 0014 Consequences). Azurite runs no
// management policies, so this is deployed-only behaviour.
resource attachmentsLifecycle 'Microsoft.Storage/storageAccounts/managementPolicies@2023-05-01' = {
  parent: storageAccount
  name: 'default'
  properties: {
    policy: {
      rules: [
        {
          name: 'expire-attachments-after-30-days'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [
                'blockBlob'
              ]
              prefixMatch: [
                '${attachmentsContainer.name}/'
              ]
            }
            actions: {
              baseBlob: {
                delete: {
                  daysAfterModificationGreaterThan: 30
                }
              }
            }
          }
        }
      ]
    }
  }
}

// Scoped to the container rather than the account. Like the Cosmos role it spans
// every owner's prefix; the service's owner prefixing is what keeps a device
// inside its own.
resource attachmentsDataContributor 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(attachmentsContainer.id, syncIdentity.id, storageBlobDataContributorRoleId)
  scope: attachmentsContainer
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributorRoleId)
    principalId: syncIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// Web PubSub
//
// The realtime nudge to the desktops (local ADR 0039 §4). The sync service publishes
// "pull now" to an owner's group when a notification or a reply lands, and a desktop
// holds the WebSocket here instead of on the sync service, which therefore keeps
// scaling to zero. The hub carries no document: a missed nudge costs only time,
// because the desktop's two-minute poll is the fallback while its socket is down.
//
// Free tier: one unit, 20 concurrent connections, 20,000 messages a day — far above
// a personal setup. No access key is usable: local auth is off, so the service mints
// client tokens and publishes with its managed identity, and a desktop only ever
// holds the short-lived client access URL the negotiate endpoint hands it.
// ---------------------------------------------------------------------------

resource webPubSub 'Microsoft.SignalRService/webPubSub@2024-03-01' = {
  name: webPubSubName
  location: location
  tags: allTags
  sku: {
    name: 'Free_F1'
    tier: 'Free'
    capacity: 1
  }
  properties: {
    disableLocalAuth: true
    disableAadAuth: false
    publicNetworkAccess: 'Enabled'
    tls: {
      clientCertEnabled: false
    }
  }
}

// Declared rather than left to appear on first use, so anonymous connects are refused:
// a desktop connects only with the token negotiate minted for its owner's group.
resource notificationsHub 'Microsoft.SignalRService/webPubSub/hubs@2024-03-01' = {
  parent: webPubSub
  name: notificationsHubName
  properties: {
    anonymousConnectPolicy: 'deny'
    eventHandlers: []
  }
}

resource webPubSubServiceOwner 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(webPubSub.id, syncIdentity.id, webPubSubServiceOwnerRoleId)
  scope: webPubSub
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', webPubSubServiceOwnerRoleId)
    principalId: syncIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// Foundry transcription
//
// The dictation relay (local ADR 0045 §5). The sync service sends a phone's recording to
// the Foundry transcription deployment with its managed identity and keeps none of it, so
// the identity needs Cognitive Services OpenAI User on that one account — scoped to the
// account, never the group — and no key exists anywhere. The account is infra/foundry/'s;
// the grant is a module because the account's group may not be this one.
// ---------------------------------------------------------------------------

var transcriptionEnabled = !empty(foundryAccountName)

module foundryTranscriptionRole 'foundry-transcription-role.bicep' = if (transcriptionEnabled) {
  name: 'foundry-transcription-role-${resourceToken}'
  scope: resourceGroup(foundryResourceGroupName)
  params: {
    accountName: foundryAccountName
    principalId: syncIdentity.properties.principalId
  }
}

// The container's transcription settings, only where there is an account to call: with
// none, the endpoint stays unset and the route answers 503.
// The pinned owner id, only when one is given (see the ownerId parameter).
var ownerEnv = empty(ownerId)
  ? []
  : [
      {
        name: 'Owner__OwnerId'
        value: ownerId
      }
    ]

var transcriptionEnv = transcriptionEnabled
  ? [
      {
        name: 'Modules__Sync__Transcription__Endpoint'
        value: foundryTranscriptionRole!.outputs.endpoint
      }
      {
        name: 'Modules__Sync__Transcription__Deployment'
        value: transcriptionDeployment
      }
      {
        name: 'Modules__Sync__Transcription__ApiVersion'
        value: transcriptionApiVersion
      }
      {
        name: 'Modules__Sync__Transcription__Credential'
        value: 'ManagedIdentity'
      }
    ]
  : []

// ---------------------------------------------------------------------------
// Notification Hubs
//
// The Android push to the phones (local ADR 0039 §4). When a notification is published
// or changes state, the sync service sends a data-only FCM v1 message to the owner's tag,
// and the hub relays it to Firebase; the service never talks to Google. The message
// carries the tray text and nothing a phone could not pull, so a lost push costs a buzz
// and never data.
//
// Free tier: 1 million pushes and 500 active devices — far above a personal setup.
// The hub's FCM v1 credential (project id, client email, private key) is not declared
// here: it is entered on the hub by hand once Firebase is set up, and until it is the
// hub takes registrations and drops every send.
//
// Notification Hubs supports no managed identity, so the service reaches it with SAS
// connection strings, read here and passed straight into container app secrets — no
// person ever handles a key. Two rules, because a rule's rights are fixed and
// Notification Hubs needs Manage to create or delete an installation: `sync-send` can
// only send, and `sync-manage` keeps the phones' installations (ADR 0039 §5, amended).
// ---------------------------------------------------------------------------

resource notificationHubsNamespace 'Microsoft.NotificationHubs/namespaces@2023-09-01' = {
  name: notificationHubsNamespaceName
  location: location
  tags: allTags
  sku: {
    name: 'Free'
  }
  properties: {
    namespaceType: 'NotificationHub'
  }
}

resource pushHub 'Microsoft.NotificationHubs/namespaces/notificationHubs@2023-09-01' = {
  parent: notificationHubsNamespace
  name: pushHubName
  location: location
  tags: allTags
  properties: {}
}

// Send only: the rule the push itself goes out on.
resource pushHubSendRule 'Microsoft.NotificationHubs/namespaces/notificationHubs/authorizationRules@2023-09-01' = {
  parent: pushHub
  name: 'sync-send'
  properties: {
    rights: [
      'Send'
    ]
  }
}

// Manage, which Notification Hubs grants only together with Listen and Send: the rule a
// phone's installation is created, replaced and deleted on.
resource pushHubManageRule 'Microsoft.NotificationHubs/namespaces/notificationHubs/authorizationRules@2023-09-01' = {
  parent: pushHub
  name: 'sync-manage'
  properties: {
    rights: [
      'Listen'
      'Manage'
      'Send'
    ]
  }
}

// ---------------------------------------------------------------------------
// Container registry
//
// Not named in ADR 0005's resource list, but `azd` deploying a container app has
// to push the built image somewhere. Admin user is off, so the registry issues no
// credentials either; the container app pulls with the same managed identity.
// ---------------------------------------------------------------------------

resource containerRegistry 'Microsoft.ContainerRegistry/registries@2023-11-01-preview' = {
  name: registryName
  location: location
  tags: allTags
  sku: {
    name: 'Basic'
  }
  properties: {
    adminUserEnabled: false
    anonymousPullEnabled: false
    publicNetworkAccess: 'Enabled'
  }
}

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: containerRegistry
  name: guid(containerRegistry.id, syncIdentity.id, acrPullRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
    principalId: syncIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// Container Apps
// ---------------------------------------------------------------------------

// `azure-monitor` rather than `log-analytics` as the log destination: the
// log-analytics destination wants the workspace's shared key inline in the
// environment's configuration, and this deployment issues no keys beyond the two
// Notification Hubs SAS connection strings, which exist only because that service takes
// no managed identity (see Notification Hubs above). The diagnostic setting below routes
// the same console and system logs to the same workspace through the platform instead.
resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: containerAppsEnvironmentName
  location: location
  tags: allTags
  properties: {
    appLogsConfiguration: {
      destination: 'azure-monitor'
    }
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
    zoneRedundant: false
  }
}

resource containerAppsEnvironmentDiagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  scope: containerAppsEnvironment
  name: 'send-to-log-analytics'
  properties: {
    workspaceId: logAnalytics.id
    logs: [
      {
        category: 'ContainerAppConsoleLogs'
        enabled: true
      }
      {
        category: 'ContainerAppSystemLogs'
        enabled: true
      }
    ]
  }
}

// The service's public origin. An external container app's ingress fqdn is its name under
// the environment's default domain; it is spelled out here because the app's own
// `ingress.fqdn` cannot be read inside the resource that sets its environment.
var syncOrigin = 'https://${containerAppName}.${containerAppsEnvironment.properties.defaultDomain}'

// Consumption, scaling to zero. A personal tool costs nothing while nobody syncs.
resource syncApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: containerAppName
  // azd matches this container app to the `sync` service in azure.yaml by this tag.
  tags: union(allTags, {
    'azd-service-name': 'sync'
  })
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${syncIdentity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: containerAppsEnvironment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
        traffic: [
          {
            latestRevision: true
            weight: 100
          }
        ]
      }
      registries: [
        {
          server: containerRegistry.properties.loginServer
          identity: syncIdentity.id
        }
      ]
      // Three secrets, and they are not alike. The Application Insights connection
      // string is a telemetry ingestion endpoint, not a data credential — it opens
      // nothing, reads nothing, and reaches no replica — held as a secret rather
      // than a plain environment variable all the same. The token signing key is
      // not here: the service reads it from Key Vault (see the Key Vault section).
      // The two Notification Hubs connection strings are the only data credentials
      // this deployment hands the service, because the hub takes no managed
      // identity: read from their rules here and never echoed in an output.
      secrets: [
        {
          name: 'applicationinsights-connection-string'
          value: appInsights.properties.ConnectionString
        }
        {
          name: 'notification-hubs-send-connection-string'
          value: pushHubSendRule.listKeys().primaryConnectionString
        }
        {
          name: 'notification-hubs-manage-connection-string'
          value: pushHubManageRule.listKeys().primaryConnectionString
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'sync'
          image: effectiveImage
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          // The dictation relay's settings are appended, and only where there is a Foundry
          // account to call (see the Foundry transcription section).
          env: concat([
            // Tells DefaultAzureCredential which user-assigned identity to present.
            {
              name: 'AZURE_CLIENT_ID'
              value: syncIdentity.properties.clientId
            }
            {
              name: 'ASPNETCORE_HTTP_PORTS'
              value: '8080'
            }
            // The account endpoint, not a connection string: the credential comes
            // from the managed identity above.
            {
              name: 'Sync__Cosmos__AccountEndpoint'
              value: cosmosAccount.properties.documentEndpoint
            }
            {
              name: 'Sync__Cosmos__DatabaseName'
              value: databaseName
            }
            {
              name: 'Sync__Cosmos__TasksContainerName'
              value: tasksContainer.name
            }
            {
              name: 'Sync__Cosmos__SessionsContainerName'
              value: sessionsContainer.name
            }
            {
              name: 'Sync__Cosmos__AnnotationsContainerName'
              value: annotationsContainer.name
            }
            {
              name: 'Sync__Cosmos__DevbookSubjectsContainerName'
              value: devbookSubjectsContainer.name
            }
            {
              name: 'Sync__Cosmos__FactoryConfigurationsContainerName'
              value: factoryConfigurationsContainer.name
            }
            {
              name: 'Sync__Cosmos__KnowledgeEventsContainerName'
              value: knowledgeEventsContainer.name
            }
            {
              name: 'Sync__Cosmos__NotificationsContainerName'
              value: notificationsContainer.name
            }
            {
              name: 'Sync__Cosmos__NotificationRepliesContainerName'
              value: notificationRepliesContainer.name
            }
            {
              name: 'Sync__Cosmos__DevicesContainerName'
              value: devicesContainer.name
            }
            {
              name: 'Sync__Cosmos__PairingCodesContainerName'
              value: pairingCodesContainer.name
            }
            {
              name: 'Sync__Cosmos__ConnectorCredentialsContainerName'
              value: connectorCredentialsContainer.name
            }
            {
              name: 'Sync__Cosmos__AssertionReplaysContainerName'
              value: assertionReplaysContainer.name
            }
            {
              name: 'Sync__Cosmos__TaskTombstoneTtlSeconds'
              value: string(taskTombstoneTtlSeconds)
            }
            {
              name: 'Sync__Cosmos__AnnotationTombstoneTtlSeconds'
              value: string(annotationTombstoneTtlSeconds)
            }
            {
              name: 'Sync__Cosmos__NotificationSettledTtlSeconds'
              value: string(notificationSettledTtlSeconds)
            }
            {
              name: 'Sync__Cosmos__NotificationOpenTtlSeconds'
              value: string(notificationOpenTtlSeconds)
            }
            {
              name: 'Sync__Cosmos__NotificationReplyTtlSeconds'
              value: string(notificationReplyTtlSeconds)
            }
            // The attachment container, in the form Aspire's blob container
            // client reads: an endpoint and a container name, no key. The
            // credential is the managed identity, as it is for Cosmos.
            {
              name: 'ConnectionStrings__attachments'
              value: 'Endpoint=${storageAccount.properties.primaryEndpoints.blob};ContainerName=${attachmentsContainer.name}'
            }
            // The Web PubSub hub the nudge goes through: an endpoint and a hub
            // name, no key. The credential is the managed identity, as it is for
            // Cosmos and the attachments.
            {
              name: 'Sync__WebPubSub__Endpoint'
              value: 'https://${webPubSub.properties.hostName}'
            }
            {
              name: 'Sync__WebPubSub__Hub'
              value: notificationsHub.name
            }
            // The Notification Hubs hub the Android push goes through, and the two
            // rules' connection strings from their secrets: Send for the push, Manage
            // for the phones' installations.
            {
              name: 'Sync__NotificationHubs__Hub'
              value: pushHub.name
            }
            {
              name: 'Sync__NotificationHubs__SendConnectionString'
              secretRef: 'notification-hubs-send-connection-string'
            }
            {
              name: 'Sync__NotificationHubs__ManageConnectionString'
              secretRef: 'notification-hubs-manage-connection-string'
            }
            // Double underscore is how .NET reads a ':' configuration path from
            // an environment variable, so this lands on SyncTokenOptions as
            // Modules:Sync:Tokens:KeyVaultUri: the vault the signing key and the
            // GitHub client secret are read from, with the identity AZURE_CLIENT_ID
            // names. Outside Development the service refuses to start without it.
            {
              name: 'Modules__Sync__Tokens__KeyVaultUri'
              value: keyVault.properties.vaultUri
            }
            // The owner sign-in's two public halves (above). The client secret comes
            // from the vault, as GitHub:ClientSecret.
            {
              name: 'Owner__GitHubUserId'
              value: ownerGitHubUserId
            }
            {
              name: 'GitHub__ClientId'
              value: gitHubOAuthClientId
            }
            // The connector's authorization server (local ADR 0058 §8): its issuer is the
            // public origin and its tokens are for the /mcp resource there. Outside
            // Development the service refuses to start without both.
            {
              name: 'Modules__Sync__Connector__Issuer'
              value: syncOrigin
            }
            {
              name: 'Modules__Sync__Connector__Resource'
              value: '${syncOrigin}/mcp'
            }
            {
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              secretRef: 'applicationinsights-connection-string'
            }
          ], transcriptionEnv, ownerEnv)
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
  dependsOn: [
    acrPull
    attachmentsDataContributor
    cosmosDataContributor
    keyVaultSecretsUser
    webPubSubServiceOwner
  ]
}

// ---------------------------------------------------------------------------
// Outputs
//
// The AZURE_* names are azd's conventions; it writes them into the environment
// and reads them back on deploy.
// ---------------------------------------------------------------------------

output AZURE_CONTAINER_REGISTRY_ENDPOINT string = containerRegistry.properties.loginServer
output AZURE_CONTAINER_REGISTRY_NAME string = containerRegistry.name
output AZURE_CONTAINER_APPS_ENVIRONMENT_ID string = containerAppsEnvironment.id
output AZURE_CONTAINER_APPS_ENVIRONMENT_NAME string = containerAppsEnvironment.name
output AZURE_CONTAINER_APPS_ENVIRONMENT_DEFAULT_DOMAIN string = containerAppsEnvironment.properties.defaultDomain
output AZURE_KEY_VAULT_ENDPOINT string = keyVault.properties.vaultUri
output AZURE_KEY_VAULT_NAME string = keyVault.name

output SYNC_SERVICE_NAME string = syncApp.name
output SYNC_SERVICE_URI string = 'https://${syncApp.properties.configuration.ingress.fqdn}'
output SYNC_IDENTITY_CLIENT_ID string = syncIdentity.properties.clientId

output COSMOS_ACCOUNT_NAME string = cosmosAccount.name
output COSMOS_ACCOUNT_ENDPOINT string = cosmosAccount.properties.documentEndpoint
output COSMOS_DATABASE_NAME string = cosmosDatabase.name

output STORAGE_ACCOUNT_NAME string = storageAccount.name
output STORAGE_BLOB_ENDPOINT string = storageAccount.properties.primaryEndpoints.blob

output WEB_PUBSUB_NAME string = webPubSub.name
output WEB_PUBSUB_ENDPOINT string = 'https://${webPubSub.properties.hostName}'
output WEB_PUBSUB_HUB string = notificationsHub.name

// The namespace and the hub, so the FCM v1 credential can be entered on the right hub.
// Never a key or a connection string.
output NOTIFICATION_HUBS_NAMESPACE_NAME string = notificationHubsNamespace.name
output NOTIFICATION_HUBS_HUB string = pushHub.name

output APPLICATIONINSIGHTS_NAME string = appInsights.name
output LOG_ANALYTICS_WORKSPACE_NAME string = logAnalytics.name
