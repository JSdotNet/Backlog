# Sync service deployment

Backlog deploys the cloud sync tier through Bicep in `infra/sync/` and the Azure
Developer CLI (`azd`), driven by the `Deploy Sync` GitHub Actions workflow. The
decision this implements is local ADR 0087,
[`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`](../../.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md);
read that first for *why* the containers are split, why the TTLs are what they are,
and why nothing domain-shaped is allowed into the telemetry.

Sync is the product's own cloud tier, deployed by `azd` from a GitHub-hosted runner
authenticating with an OIDC federated credential.

`Deploy Sync` is callable as a reusable workflow, which is how `Deploy All` runs it beside
the release — see [`all.md`](all.md). That changes nothing about how sync deploys on its own.

## Deployment target

One environment. A personal tool does not earn a staging ring.

| Setting | Value |
| --- | --- |
| Runner | `ubuntu-latest` (GitHub-hosted), all steps in `pwsh` |
| GitHub environment | `backlog-sync` |
| azd environment | `backlog-sync` (same name) |
| Authentication | OIDC federated credential — no stored secret |
| Resource group | `rg-backlog-sync`, created by hand (see below) |
| Region | West Europe; the Cosmos account is in Sweden Central |
| Infrastructure | `infra/sync/main.bicep`, resource-group scoped |
| Service definition | `azure.yaml` at the repository root |

## Manual prerequisites

These things are done by hand, once. They are manual on purpose: each one either costs
money, grants trust, holds a secret, or cannot be undone by re-running a template.

### 1. Create the resource group

`infra/sync/main.bicep` is resource-group scoped and does **not** create the group, so
a mis-typed environment name cannot quietly spawn a second one.

```powershell
az group create --name <resource-group> --location <region> --subscription <subscription-id>
```

### 2. Configure the OIDC federated credential

Create an app registration, give its service principal **Contributor** and **User
Access Administrator** on the resource group — the second is needed because the
template creates role assignments — and add a federated credential for this
repository.

```powershell
az ad app create --display-name backlog-sync-deploy
```

The subject must be the **environment** form, not the branch form:

```powershell
az ad app federated-credential create --id <app-object-id> --parameters '{\"name\":\"backlog-sync-environment\",\"issuer\":\"https://token.actions.githubusercontent.com\",\"subject\":\"repo:JSdotNet@7655166/Backlog@1316560452:environment:backlog-sync\",\"audiences\":[\"api://AzureADTokenExchange\"]}'
```

GitHub derives the subject from the job: when a job declares an `environment`, the token's
subject is the environment form **on every trigger**, a manual run and a call from
`Deploy All` alike, and the `sync` job always declares one. A
`…:ref:refs/heads/main` credential on its own never authenticates anything.

The subject carries the ids of the owner and the repository after their names,
`repo:<org>@<owner id>/<repo>@<repository id>:environment:<name>`. A credential with the
names alone fails at `Sign in to Azure` with `AADSTS700213`, as run 51524250663 did on
2026-12-24. That error quotes the subject GitHub presented; the ids also come from:

```powershell
gh api repos/JSdotNet/Backlog --jq '"\(.owner.id) \(.id)"'
```

The environment subject is not scoped to a branch, so the environment's protection rules
are the only branch restriction there can be; the credential carries none. **Today
`backlog-sync` has none** — no deployment branch policy and no protection rules (checked
2026-10-20) — so any ref able to start a workflow that declares the environment can mint a
token that holds Contributor and User Access Administrator on the resource group.

A deployment branch policy is recommended, but it has to admit what deploys: `main`, for
the nightly and for Deploy All, **and the `v*` tags**, because a pushed `v*` tag runs
Release All on `refs/tags/v…` and that run deploys the sync service. A `main`-only policy
would fail every tag-push release at its sync job, and so publish nothing.

### 3. Set the GitHub environment variables

On the `backlog-sync` environment. All five are required; the workflow's first step
fails and names the missing one rather than letting `azd` fail halfway.

| Variable | What it is |
| --- | --- |
| `AZURE_CLIENT_ID` | Application (client) id of the app registration above |
| `AZURE_TENANT_ID` | Directory (tenant) id |
| `AZURE_SUBSCRIPTION_ID` | Subscription holding the resource group (must be a GUID) |
| `AZURE_RESOURCE_GROUP` | The group created in step 1 |
| `AZURE_LOCATION` | Azure region, `westeurope` today |

The Cosmos account's region is separate. The template reads it from the azd value
`AZURE_COSMOS_LOCATION` and defaults to `swedencentral`, because West Europe and North
Europe both refused to create new Cosmos accounts on the previous subscription ("high
demand in <region>", `ServiceUnavailable`, verified 2026-09-14; the error points at a
region-access request, `aka.ms/cosmosdbquota`). To choose another region, set the optional
variable `AZURE_COSMOS_LOCATION` on the GitHub environment, which `deploy-sync.yml` passes to
azd. It is not set today. A local run does not read that variable: give its azd environment
the same value with `azd env set AZURE_COSMOS_LOCATION <region>`.

One optional variable: `SYNC_OWNER_ID` pins the existing owner id the owner's devices
join; see [*The owner and the OAuth App's client id*](#6-the-owner-and-the-oauth-apps-client-id).

One more, on the **repository** rather than the environment: `BACKLOG_SYNC_SERVICE_URL`,
read by `Release All` (`.github/workflows/release-all.yml`). The sideloaded APK has
no Settings field for the address, so the workflow compiles this value into it through the
`BacklogSyncServiceUrl` MSBuild property. Set it once, after the first deploy, to the
`SYNC_SERVICE_URI` that `Deploy Sync` prints under "Service endpoint" in its step summary;
it only changes if the Container Apps environment is recreated, and then it has to be set
before the next Release All: an APK built earlier keeps calling the old address. It is a
variable rather than a secret because the address is public. A tag or manual release
fails when it is unset, and the nightly skips — desktop included, so the two apps keep one number — with a
note in its summary. `build/Install-AndroidApp.ps1`
passes the same property from `-SyncServiceUrl`, or from the address the desktop app's
Devices page saved in `%LOCALAPPDATA%\Backlog\sync-service.json`.

### 4. Set a budget alert

ADR 0087 puts the expected cost well under €5/month, and the point of a budget alert
is to be told when that stops being true — Cosmos serverless bills per request, so a
sync bug that loops is a cost bug before it is anything else.

```powershell
az consumption budget create --budget-name backlog-sync --amount 10 --time-grain Monthly --category Cost --resource-group <resource-group>
```

> **Still outstanding:** current Cosmos serverless pricing has not been re-verified
> against the numbers ADR 0087 quotes.

### 5. Create the Key Vault and seed the device-token signing key

The service signs the device tokens it issues with an HMAC key, and outside Development it
refuses to start without one. The key lives in Key Vault **`kv-backlog-sync-we`** (the plain
`kv-backlog-sync` is taken globally by a vault outside this tenant; RBAC mode,
same resource group and region as the container app) as the secret
**`sync-token-signing-key`**, and the service reads it with its managed identity
(local ADR 0093 §16). Nothing in GitHub carries it.

The vault and the identity's *Key Vault Secrets User* role are declared in
`infra/sync/main.bicep`, so a `provision` creates or keeps them; that is how the current
vault was made. Creating them by hand first is only needed to seed the key before the
template's first run:

```powershell
az keyvault create --name kv-backlog-sync-we --resource-group rg-backlog-sync --location <sync region> `
  --enable-rbac-authorization true --retention-days 7 `
  --tags workload=Backlog component=sync managedBy=azd azd-env-name=backlog-sync
az role assignment create --assignee-object-id <id-sync principal id> --assignee-principal-type ServicePrincipal `
  --role "Key Vault Secrets User" --scope <vault resource id> --name <the guid() the template derives>
```

Pass the template's own assignment name, `guid(vault id, identity id, role id)`: a hand-made
assignment under any other name makes the next `provision` fail with `RoleAssignmentExists`.

Seeding the key needs a role that may *write* secrets, which the service never holds:
give yourself *Key Vault Secrets Officer* on the vault, then store the first version the
way [*Rotating the signing key*](#rotating-the-signing-key) does.

The GitHub OAuth App's client secret goes into the same vault as
**`github-oauth-client-secret`** once the app is registered; the service reads it as
`GitHub:ClientSecret` (`GitHub__ClientSecret`) and leaves the setting empty until then.

### 6. The owner and the OAuth App's client id

Only the owner enrols a device (local ADR 0093 §15): a first device, and a recovery that
re-enrols a new device and revokes every other one, both start with a GitHub sign-in
through the "Backlog sync" OAuth App, whose callback is `/oauth/github/callback`. The
template sets the two public halves on the container app from its parameters:
`Owner__GitHubUserId` (`ownerGitHubUserId`, the numeric id `gh api user --jq .id`
prints, never the login) and `GitHub__ClientId` (`gitHubOAuthClientId`). Outside
Development the service refuses to start without both and the vault's client secret.

The owner's devices join the owner id derived from the GitHub user id. An owner minted
before sign-in existed keeps its data only if its id is pinned: the template's `ownerId`
parameter, which sets `Owner__OwnerId`, comes from the azd value `SYNC_OWNER_ID`
(`infra/sync/main.parameters.json`). A pinned owner's sign-in enrols into that owner, and a
recovery revokes that owner's other devices.

Without a pin the deployed service will not orphan the existing owner. It logs a warning
at startup naming `Owner__OwnerId`, and while any device of an owner other than the derived
one is on record it refuses a signed-in enrolment or recovery with `409
enrolment.owner_unpinned`, logged at Error, adding and revoking nothing. Existing devices
keep syncing meanwhile.

To pin it, read the existing owner id first. Settings → Devices on any paired desktop
prints `Owner <guid>`; or run this read-only query in the Cosmos Data Explorer, on
database `backlog`, container `devices` (more than one row means a derived owner already
exists beside the old one):

```sql
SELECT c.ownerId, COUNT(1) AS devices, MIN(c.registeredAt) AS first FROM c GROUP BY c.ownerId
```

When it shows two owners, pin the one whose data must be kept. Devices under the other
owner do not move with the pin: re-pair each one, or delete its document from the
`devices` container.

Then set it where deploys read it, and provision:

```powershell
azd env set SYNC_OWNER_ID <owner guid>
```

For the workflow, add `SYNC_OWNER_ID` as a variable on the `backlog-sync` GitHub
environment; `.github/workflows/deploy-sync.yml` refuses a value that is not a GUID. Check
what the running app carries with
`az containerapp show -n <app> -g <group> --query "properties.template.containers[0].env[?starts_with(name,'Owner__')]"`.

### 7. The claude.ai remote connector

The sync service is also the authorization server of the claude.ai custom connector
(local ADR 0093 §19). The template sets its two settings on the container app from the
ingress fqdn, so there is nothing to enter at deploy time:

| Setting | Value |
| --- | --- |
| `Modules__Sync__Connector__Issuer` | `https://<ingress fqdn>` — the service's public origin, with no path |
| `Modules__Sync__Connector__Resource` | `https://<ingress fqdn>/mcp` — the resource every access token is for |

Outside Development the service refuses to start without both. The fqdn is the
`SYNC_SERVICE_URI` output. The client id (`claude-connector`), the redirect URI
(`https://claude.ai/api/mcp/auth_callback`) and the token lifetimes (15 minutes, 30 days)
have defaults in `appsettings.json` under `Modules:Sync:Connector` and need no setting.

The client secret is not a deployment secret. The service mints it and keeps only its
hash, in the `connectorCredentials` container. To connect claude.ai:

1. In the desktop app, open **Settings > MCP server**, find the **Remote connector** card,
   and choose **Create secret**. The secret is shown once; copy it.
2. In claude.ai, open **Settings > Connectors**, choose **Add custom connector**, and enter:
   - **URL**: `<SYNC_SERVICE_URI>/mcp`;
   - under **Advanced settings**, **OAuth Client ID** `claude-connector` and
     **OAuth Client Secret** the secret from step 1.
3. Connect. claude.ai sends you through the owner's GitHub sign-in and a consent page on
   the sync service; only the owner's GitHub account can allow it.

Revoking the secret on the same card disconnects claude.ai at once: every code, refresh
token and access token issued under it stops working, the access tokens on their next call
to `/mcp`. **Replace secret** on the card swaps in a new one with the same effect on the old.

`/mcp` is the resource server those tokens are for. It serves one tool, `capture_to_inbox`,
under the `inbox:capture` scope; a capture lands on the replica and reaches the desktop's
Inbox, under the channel Claude, at its next sync. A call without a valid token is answered
401 with `WWW-Authenticate: Bearer resource_metadata="<SYNC_SERVICE_URI>/.well-known/oauth-protected-resource/mcp"`,
and that metadata (RFC 9728) names the service itself as the authorization server. A token
for another audience is refused, as is a device token; one without `inbox:capture` is
answered 403 `insufficient_scope`.

## Current state

The sync tier was deployed fresh on 2026-12-24 into `rg-backlog-sync`, on a different
subscription and Entra tenant from the one before it. Deploy Sync's `provision` run
51525127695 created the resources, its `service` run 51527101442 deployed the service, and
Release All has redeployed it since (0.1.180).

| Prerequisite | State on 2026-12-24 |
| --- | --- |
| 1. Resource group | `rg-backlog-sync`, West Europe. It holds the sync tier and nothing else. |
| 2. Federated credential | On `backlog-sync-deploy`, with the id form of the subject. |
| 3. Environment variables | All five set, and `SYNC_OWNER_ID`. `BACKLOG_SYNC_SERVICE_URL` holds the new address. |
| 4. Budget alert | Not created. |
| 5. Signing key secret | Set, a new key. `github-oauth-client-secret` is set too. |
| 6. Owner and OAuth App | Owner id pinned; the app's callback points at the new address. |
| Android push credential | FCM v1 entered on the `backlog` hub. |

The previous resources are still in `JS-AI` on the old subscription, with the container
app's ingress disabled and its vault purged. They wait to be deleted by hand.

### Moving to another subscription

The move above copied no cloud data. It worked because the desktop holds its own copy of
the tasks and uploads it when it registers as a new device. What was only in the cloud
stays behind: session records of machines no longer in use, and attachments no desktop has
taken in. Sync is down from step 2 until each device is registered again.

1. Do prerequisites 1 to 3 in the new subscription and run Deploy Sync in `preview` mode.
   From here every Release All, the nightly included, deploys to the new subscription and
   fails until step 4 is done, so finish step 5 before the next nightly.
2. Sync every phone, then the desktop, and check that each capture reached the Inbox.
   Then stop the old service with `az containerapp ingress disable`.
3. Delete **and purge** the old `kv-backlog-sync-we`. The template fixes that name and
   vault names are unique across Azure, so the new vault cannot be created while the old
   one exists, soft-deleted included. Purging cannot be undone, so first have the OAuth App's
   client secret at hand, or generate a new one on the app.
4. Run Deploy Sync in `provision` mode, then seed both secrets (prerequisite 5) and enter
   the [Android push credential](#the-android-push-credential).
5. Run Deploy Sync in `service` mode and take the new `SYNC_SERVICE_URI`.
6. Set the OAuth App's callback to `<SYNC_SERVICE_URI>/oauth/github/callback` and
   `BACKLOG_SYNC_SERVICE_URL` to the new address, then run Release All.
7. On the desktop, under **Settings > Devices**, set the Service URL, choose **Forget this
   device** and register again. Then install the new APK on each phone, choose **Forget and
   pair again** and pair it with a code from the desktop.
8. Connect claude.ai again with the new URL (prerequisite 7).

## Resources

`infra/sync/main.bicep` creates the following in the target resource group.

| Resource | Notes |
| --- | --- |
| Cosmos DB account | Serverless, session consistency, `disableLocalAuth: true` |
| Cosmos database `backlog` | One database; the containers below |
| Container `tasks` | Partition `/ownerId`, default indexing policy |
| Container `sessions` | Partition `/ownerId`, lean custom index |
| Container `devices` | Partition `/id` (the device id), default indexing policy |
| Container `pairingCodes` | Partition `/id` (the code hash), nothing indexed |
| Container `connectorCredentials` | Partition `/id` (`client:<client id>`, `refresh:<token hash>`, `family:<family id>`), nothing indexed |
| Container `assertionReplays` | Partition `/id` (the hash of the device id and the assertion's `jti`), nothing indexed |
| User-assigned managed identity | The only principal the service runs as |
| Container Apps environment | Consumption workload profile, logs via Azure Monitor |
| Container app | Scale-to-zero (`minReplicas: 0`), external ingress on 8080 |
| Container registry | Basic, admin user off |
| Key Vault `kv-backlog-sync-we` | RBAC authorization, soft delete (7 days), purge protection off. Holds `sync-token-signing-key` and `github-oauth-client-secret`; the identity reads it as *Key Vault Secrets User* |
| Log Analytics workspace | 30-day retention, 1 GB/day ingestion cap |
| Application Insights | Workspace-based, ingesting into that workspace |
| Notification Hubs namespace `ntfns-<token>` | Free tier; the Android push (local ADR 0039 §4) |
| Notification hub `backlog` | Rules `sync-send` (Send) and `sync-manage` (Listen, Manage, Send). The template declares no FCM credential; it is entered by hand |

The container registry is there because `azd`
deploying a container app has to push the built image somewhere; it issues no
credentials of its own, and the container app pulls from it with the same managed
identity it uses for everything else.

### Retention

| Container | Setting | Effect |
| --- | --- | --- |
| `tasks` | `defaultTtl: -1` | TTL enabled, nothing expires by default |
| `sessions` | `defaultTtl: 31536000` | Every record expires at 12 months |
| `devices` | none | A registration lasts until the device is forgotten |
| `pairingCodes` | `defaultTtl: -1` | TTL enabled; every code carries its own |
| `connectorCredentials` | `defaultTtl: -1` | TTL enabled; refresh tokens and family markers carry their own, the client none |
| `assertionReplays` | `defaultTtl: -1` | TTL enabled; every spent assertion id carries its own |

`sessions` is straightforward: the whole record is history, and the retention is a
container setting exactly as ADR 0087 describes.

`tasks` is not, and the difference matters. A Cosmos container has **one** TTL, and
ADR 0087 wants two behaviours out of it — tombstones expiring at 180 days while a
live document never expires. A container-level 180 days would delete live
tasks. So the container enables TTL without a default, and the 180 days is stamped on
the individual document by the write that sets `deleted_at`. Cosmos still performs the
deletion — no reaper runs, and no scheduled job can fail silently, which is the
property ADR 0087 was buying — but the value comes from the writer.

That value is provisioned, not hard-coded: the container app receives it as
`Sync__Cosmos__TaskTombstoneTtlSeconds` (15552000), from the `taskTombstoneTtlSeconds`
parameter. Changing the retention is a parameter change, not a code change.

`pairingCodes` works the same way as `tasks` but with nothing to configure: every
code is written with a `ttl` of its own ten-minute window plus a ten-minute grace,
so Cosmos reaps it shortly after it could last have been used. The grace is what
lets the service keep answering "that code has expired" rather than "not one this
service issued" for a while after the window closes. Reaping is lazy and the
emulator does not do it at all, so the service's own expiry check — not the TTL —
is what turns a stale code away.

`connectorCredentials` holds the remote connector's credentials (local ADR 0093 §19).
The client document — the secret hash, its generation and when it was last used — carries
no `ttl`: losing it disconnects claude.ai. A refresh token is written with its remaining
life plus a day, recomputed on every write. Revoking a family after a replayed refresh
token writes one marker, `family:<family id>`, which every read, rotation and add checks;
it lives 92 days, past the longest a token of the family can (the `RefreshTokenDays`
range tops out at 90). The service's own expiry checks decide; the TTLs only tidy up. The
connector's short-lived authorization steps (sign-in state, consent ticket, code) are kept
in memory, like the enrolment tickets: a restart mid-authorization costs one more attempt.

`assertionReplays` holds the ids of the device assertions already traded for a token
(local ADR 0093 §16), so a restart or a second revision during a deploy does not forget
them. Spending an id is one create; a second spend is a conflict, and refused. Each
document lives until the assertion could no longer be taken, at most its five-minute
lifetime plus a two-minute clock skew on either end, and a one-minute grace. When the
container cannot be reached, the token exchange answers `503 sync.replica_unavailable`
rather than mint on an assertion it could not check.

The service does not create the container; `infra/sync/main.bicep` does, so it is
provisioned before the first release that carries it — see
[Run from GitHub Actions](#run-from-github-actions).

### The `sessions` index

Excluded by default (`/*`), with only these paths indexed:

`/ownerId/?`, `/machineId/?`, `/repositoryAlias/?`, `/startedAt/?`, `/lastActivityAt/?`

A session record is read by owner and by recency and by nothing else. Branch, turn
count and duration are carried but not indexed, because nothing queries on them.

### The Android push credential

The hub relays the push to Firebase Cloud Messaging (FCM v1), and it needs the Firebase
project's credential for that: the project id, the service account's client email and its
private key. The template does not declare it. It is entered by hand on the `backlog` hub
(Azure portal, the hub, **Settings > Google (FCM v1)**), once per hub: a hub in a new
resource group starts without it. Until then the hub keeps the phones'
installations and drops every send, and the service carries on: a push is best effort, and
a phone finds every notification on its next pull. The namespace and hub names are in the
`NOTIFICATION_HUBS_NAMESPACE_NAME` and `NOTIFICATION_HUBS_HUB` outputs.

## Identity, and why there are no keys but two

The service reaches Cosmos as a **user-assigned managed identity** holding the
built-in **Cosmos DB Data Contributor** data-plane role. Three things follow:

- **No account keys.** `disableLocalAuth: true` on the account means Cosmos will not
  accept a key even if one existed. This is a property of the account, not a
  convention the service is trusted to keep.
- **No connection strings for data.** The container app gets
  `Sync__Cosmos__AccountEndpoint` — an endpoint, not a credential — and
  `AZURE_CLIENT_ID` so `DefaultAzureCredential` presents the right identity.
- **No registry credentials.** The registry has `adminUserEnabled: false`; the same
  identity holds `AcrPull`.

The identity is user-assigned rather than system-assigned, which is a deviation from
what `.devbook/architecture/07-deployment-view.md` used to say. A system-assigned identity does not
exist until its container app does, so the `AcrPull` assignment the app needs in order
to pull its own image cannot be granted before the app is created. Splitting the
identity out breaks that cycle and lets one deployment grant every role.

**The one telemetry connection string** is `APPLICATIONINSIGHTS_CONNECTION_STRING`. It is
a telemetry ingestion endpoint, not a data credential — it opens nothing and reaches no
replica — and it is held as a container app secret rather than a plain environment variable.

**The two keys that remain** are the Notification Hubs connection strings, because
Notification Hubs supports no managed identity. Bicep reads them from the hub's two rules
with `listKeys()` and passes them straight into container app secrets
(`notification-hubs-send-connection-string`, `notification-hubs-manage-connection-string`),
so no person handles either, and no output echoes them. The service sends with the
Send-only rule; it keeps the phones' installations with the Manage rule, because Notification
Hubs requires Manage to create or delete one.

**The data-plane role is account-scoped**, and ADR 0087 says plainly why that is not
per-partition isolation: Cosmos cannot authorize device-session JWTs it has never
heard of, so keeping a device inside its own partition is a check in the service code,
in front of a credential that can see everything. Nothing in this template changes
that, and nothing in it can.

## The device-token signing key

The identity model above is about how the service reaches Cosmos; it says nothing
about how the service signs the device tokens it issues. That key — at least 32 bytes,
base64 — is the Key Vault secret `sync-token-signing-key` (local ADR 0093 §16). Deployed,
it travels like this:

| Step | Where | What |
| --- | --- | --- |
| 1 | Key Vault `kv-backlog-sync-we` | Secret `sync-token-signing-key`, every version kept |
| 2 | `infra/sync/main.bicep` | The vault, the identity's *Key Vault Secrets User* role on it, and `Modules__Sync__Tokens__KeyVaultUri` on the container |
| 3 | `SigningKeyRefresher` | Reads the current and previous versions with the managed identity `AZURE_CLIENT_ID` names, before the first request and every `KeyRefreshMinutes` (5) after |
| 4 | `SigningKeyRing` | Signs with the current key; validates tokens and cursors under the current key and, inside its window, the previous one |

`SyncTokenOptions` refuses to start outside Development without `KeyVaultUri`, and a
vault the identity cannot read fails the start too: a misconfigured deployment is
found by the deploy, not by the first device that syncs. Only a Development run takes
the key from configuration (`Modules:Sync:Tokens:SigningKey`, user-secrets) and mints
an ephemeral one, with a warning, when none is set.

The value is never in GitHub, an `azd` environment, a Bicep parameter or ARM's
deployment history: the template names the vault and nothing else, and the service
reads the secret at run time. Only a principal holding a Key Vault data role on the
vault can read it, and only the service's identity holds one by default.

### Rotating the signing key

Rotate once a quarter. The `Sync signing-key rotation reminder` workflow
(`.github/workflows/sync-key-rotation-reminder.yml`) opens a `sync-key-rotation` issue on
the first of January, April, July and October, or comments on the one still open; close it
once the new version is stored. It only reminds: it holds no Azure credential, so CI never
gets write access to the vault. Run it from the Actions tab to plan an extra rotation.

A rotation is a new **version** of the same secret, never a second secret. The newest
enabled version is the current key; the newest enabled version before it is the
previous key, accepted until the new version's creation time plus one token lifetime
(`LifetimeMinutes`, 30) plus one refresh interval (`KeyRefreshMinutes`, 5) — 35 minutes
by default. The refresh interval is in the window because an instance keeps signing
with the old key until its next refresh, and a token it mints then lives one lifetime
more. No restart is needed.

1. Give yourself *Key Vault Secrets Officer* on `kv-backlog-sync-we`, if you do not hold it.
2. Mint 32 random bytes and store them as the new version, without the value touching
   disk or the console:

   ```powershell
   $bytes = [byte[]]::new(32)
   [System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
   az keyvault secret set --vault-name kv-backlog-sync-we --name sync-token-signing-key `
     --value ([Convert]::ToBase64String($bytes)) --content-type 'base64 HMAC-SHA256 key' --output none
   ```

3. Wait one refresh interval (5 minutes). Every instance now signs with the new key;
   tokens and cursors under the old one keep working until the window closes.
4. After the window (35 minutes), nothing is accepted under the old key. Leave the old
   version enabled — it is what a later read finds as "previous", and the window has
   already closed — or disable it
   (`az keyvault secret set-attributes --vault-name kv-backlog-sync-we --name sync-token-signing-key --version <old> --enabled false`).
5. Remove your *Key Vault Secrets Officer* assignment again.

A compromised key is the one case to end the window at once: store the new version,
disable the old one straight away, and restart the revision
(`az containerapp revision restart`) so no instance waits for its refresh. Every device
then re-mints its token on its next call.

What a rotation costs each device, once the window has closed:

- **Device tokens** (`LifetimeMinutes`, 30 minutes) signed under the old key are refused
  with a 401. The desktop's `SyncAuthenticationHandler` drops a token that earns a 401
  and the next call re-mints from the device's registration credential, so even an
  early-ended window costs each device one failed request. The registration credential
  itself is hashed (`Sha256CredentialHasher`), not signed, and the registration lives in
  the `devices` container (`CosmosDeviceRegistry`), so a rotation never touches a pairing.
- **Pull cursors** are signed with a key *derived* from the same secret
  (`HmacSyncCursorCodec`: `HMACSHA256(key, "backlog.sync.cursor.v1")`) and verified
  under the same keys a token is. A cursor older than the window answers 400
  `sync.cursor_malformed`, which the desktop treats as "pull from the beginning"
  (`TaskSyncSession`, `SessionSyncSession`).

## Observability carries no domain data

Log Analytics and Application Insights carry application observability only —
requests, dependencies, traces, exceptions, metrics. No task content, no session
content, no owner-identifying payload.

This is a rule about what the service logs, not something a Bicep template can
enforce, and the reason is worth keeping in view: a telemetry pipeline samples and
drops under load. Anything a dashboard answers from would inherit that sampling and
quietly answer wrongly, precisely when the system is busiest.

OpenTelemetry already flows through `AddServiceDefaults()`, so this is wiring rather
than design.

### The daily ingestion cap

The workspace carries a daily ingestion cap — `workspaceCapping.dailyQuotaGb`, from the
`logDailyQuotaGb` parameter, default 1 GB. It is an emergency stop, not a budget knob.

In September 2026 a sibling project (spec-manager) paid about $688 for one month of Log
Analytics: 23 stale container revisions each logged a full stack trace every five seconds
after a schema change, and nothing bounded the volume. Backlog cannot reach that state
the same way — the container app runs in `Single` revision mode, so Azure retires the
previous revision itself, and `minReplicas: 0` keeps no replica alive without traffic —
but the workspace should still refuse to bill an incident without limit.

Once the cap is reached Azure discards everything for the rest of the day, exceptions
included. That is intended: on such a day the volume *is* the incident, and the first
lines already say what went wrong. 1 GB is far above a normal day for a scale-to-zero
personal tool and bounds a repeat of that incident at roughly $3/day. There is no alert
on reaching it; Azure records the event in the `_LogOperation` table, and an Action
Group plus alert rule can be added if a silent day ever turns out to matter.

After a provision, confirm the cap is in place:

```powershell
az monitor log-analytics workspace show --name <workspace> --resource-group <group> --query workspaceCapping
```

`dailyQuotaGb` should read `1.0`; `-1.0` means no cap.

### Exception triage

`.github/workflows/app-insights-exceptions.yml` reads the component's `exceptions` table
and files one GitHub issue per distinct `problemId`, labelled
`app-insights-exception`; a problem that keeps occurring gets a comment on its open
issue rather than a second issue. It signs in with the same federated credential and the
same `backlog-sync` environment variables as `Deploy Sync`, so prerequisites 2 and 3
above are its prerequisites too. Reading telemetry through the query API needs
**Monitoring Reader** on the component; the Contributor role prerequisite 2 grants on
the resource group already includes it. The component is found by listing the group;
set `APPLICATIONINSIGHTS_NAME` on the environment only if the group ever holds a second
one. `workflow_dispatch` takes a `dry_run` input that reports without filing.

The nightly schedule is off, and the workflow runs by hand only. It was turned off while the
`backlog-sync` environment held no Azure variables: its preflight failed, and the schedule
filed a failed run every day. The variables are set now. To turn it back on:

1. Run the workflow once from the Actions tab with `dry_run` ticked, and see it succeed.
2. Restore the `schedule:` block under `on:`, beside `workflow_dispatch`:

   ```yaml
   schedule:
     # 04:23 UTC, a quiet hour; scheduled jobs are best-effort, so leave slack.
     - cron: '23 4 * * *'
   ```

Verified 2026-09-15 on the previous deployment: the query API answers, and the component's
`exceptions` table is empty over thirty days — not because nothing failed, but because
nothing exports to it. `AddServiceDefaults()` wires only the OTLP exporter, which is the
Aspire dashboard's, and no `Azure.Monitor.OpenTelemetry` package is referenced, so
`APPLICATIONINSIGHTS_CONNECTION_STRING` reaches the container and is never read. Until
the sync service exports to Azure Monitor, every run of the workflow reports "no
exceptions" and is telling the truth about the table, not about the service.

## Local development

No Azure account is needed to build or run the sync path. The Aspire AppHost starts
the **Cosmos DB preview (vNext) emulator** as a container, declares the `backlog`
database and all of its containers, and hands `sync` a reference to it. It also sets
`Modules__Sync__Connector__Issuer` and `__Resource` on `sync` from the service's own
`http` endpoint (`<endpoint>` and `<endpoint>/mcp`), so the connector's metadata names the
dynamic port the service actually answers on.

```powershell
aspire start --isolated --non-interactive --apphost src\Aspire\Backlog.Aspire.AppHost\Backlog.Aspire.AppHost.csproj
```

Two things about the local resource are deliberate:

- **The TTLs and the `sessions` indexing policy are not declared in the AppHost.** The
  emulator honours neither, and declaring them there would create a second place for
  them to drift from `infra/sync/main.bicep`, which is where ADR 0087 puts them.
- **Nothing waits on the emulator.** `sync` references it but does not `WaitFor` it,
  because `mobile-web-harness` waits on `sync` — a wait here would put the emulator's
  startup in front of an unrelated harness on every run.

The emulator container is `Persistent`, so it survives between AppHost runs rather
than paying its cold start each time. Docker must be running.

Locally the service receives `ConnectionStrings__backlog` — and, because it is an
emulator, the emulator's well-known account key with it. That is a local-only
artifact of how the emulator authenticates; the deployed template issues no Cosmos key at
all, and the account it provisions would refuse one. Its only keys are the two
Notification Hubs SAS connection strings described above.

### The `azure-environment` resource

Declaring an Azure resource makes Aspire add an `azure-environment` entry to the
dashboard, carrying **Reprovision all**, **Delete Azure resources** and **Change
Azure context** commands. It sits `NotStarted`, which is correct and expected —
local runs use the emulator and provision nothing.

**Those commands are not how this repository provisions anything.** They would act
on whatever Azure context the AppHost is pointed at, bypassing `infra/sync/` and
`azd` entirely, and **Delete Azure resources** deletes a resource group. Provision
through the `Deploy Sync` workflow or `azd` as described above, and leave that
resource alone.

## The service version stops older clients

The anonymous root (`GET /`) says which build is running in three fields, each with its
own job:

| Field | Comes from | What reads it |
| --- | --- | --- |
| `version` | `<Version>` in `Backlog.Sync.Api.csproj` (`0.1.0`) | every desktop and phone: the compatibility check below |
| `release` | the release number Release All deployed the build under (`0.1.123`), `null` when none did | Release All's post-deploy check, and anyone asking which release is live |
| `commit` | the sha the build was cut from | `build/Get-SyncServiceVersion.ps1` and the Dev PCs row: is a deploy due |

`version` is the compatibility number, not the SDK default and not the release number. Every desktop and phone compares it with its own app version, numerically, a
missing part counting as zero. When the service's is higher, the app stops syncing:
it sends no sync request, the desktop footer and Devices settings and the phone's
shell say "The sync service is newer than this version of Backlog. Update Backlog to
keep syncing.", and each offers the update window. Nothing waiting is lost — desktop
watermarks do not move and the phone outbox holds its captures — and the app asks the
service again every ten minutes, so rolling the service back lets it sync again. A
root that does not answer, or reports a version the app cannot read, stops nothing.

So bump `<Version>` deliberately, and only in the change that breaks older clients: a
version above what the released clients carry (desktop `0.1.x`, phone `0.1.x`)
stops all of them the moment it is deployed. An ordinary deploy leaves it as it is — and
so does every release. Release All deploys the service under each release number, but it
stamps that number as `release` (the MSBuild property `BacklogRelease`, written into the
assembly's metadata) and never sets `Version`. Were the release number the service's
`version`, every release would raise it past the apps phones and desktops still have
installed, and stop them all until they updated.

**Deploy the service before the first client that carries the check ships.** A
service built before `<Version>` was set reports the SDK default `1.0.0`, which is
higher than every released desktop (`0.1.N.0`) and phone (`0.1.N`). So the first
desktop or phone release that carries this check pauses sync on every device that
installs it, until the service is redeployed. Deploy the service at `0.1.0` first,
or later at any version no higher than every released client, and only then release
the desktop and the phone. After that, deploy order does not matter until
`<Version>` is raised. Release All keeps the order anyway: it deploys the service before it
publishes the apps of the same release.

## Run from GitHub Actions

**The infrastructure is manual; the service is not.** Nothing triggers this workflow on its
own, and every infrastructure run — `preview`, `provision`, `deploy` — is started by a person,
here or through `Deploy All`. The service, though, is deployed unattended: every
**Release All** run that publishes a release, the nightly included, calls this workflow in
`service` mode with the release number, so the production service is redeployed whenever a
release goes out. The push-to-`main` trigger this workflow used to carry stays parked.

A `service` run:

1. verifies the target as every mode does, and checks `release` is `MAJOR.MINOR.PATCH`;
   when Release All passes its `release_tag` and that tag already exists at another commit,
   it stops there — a re-run of an older run never puts older service code into production
   under a number a newer run released;
2. signs in and recreates the azd environment;
3. reads the last provision's outputs back with `azd env refresh` — no preview, no
   provision;
4. runs `azd deploy sync` with the MSBuild property `BacklogRelease` set to the release
   number in that step's environment. azd builds the image with
   `dotnet publish /t:PublishContainer` in its own process environment, and MSBuild reads
   environment variables as properties, so the project writes the number into the
   assembly's `BacklogRelease` metadata. `Version`, and so `GET /`'s `version`, stays the
   project's compatibility number (see *The service version stops older clients*);
5. reads `GET /` back until its `release` is that number and its `commit` the run's, and
   fails after ten minutes otherwise. Release All publishes nothing until this passes.

The image tag stays azd's own (`azd-deploy-<timestamp>`); the release number is what
`GET /` reports as `release`.

Open **Actions -> Deploy Sync -> Run workflow**:

| Input | Default | Notes |
| --- | --- | --- |
| `mode` | `preview` | `preview` runs `azd provision --preview` and stops. `provision` applies infrastructure. `deploy` applies infrastructure and then deploys the service. `service` deploys the service alone, provisioning nothing. |
| `environment_name` | `backlog-sync` | Selects the GitHub environment and names the azd environment. |

Every infrastructure mode runs the preview first, so a `deploy` run still shows what it is
about to change before it changes it. A dispatched run carries no release number, so a
`deploy` or `service` run from here reports `"release": null` on `GET /` — visibly not a
release; the number comes only through Release All's call (`release` input). Its `version`
is the project's `<Version>` either way.

**A `service` run provisions nothing**, so a release whose code needs a new resource must
follow a `provision` or `deploy` run. The `assertionReplays` container is one: it must
exist before an image that keeps spent assertion ids in Cosmos runs. Run **Deploy Sync** in
`provision` (or `deploy`) mode before merging the change that carries it — at the latest
before the next nightly Release All, which `.github/workflows/release-all.yml` starts on a
schedule at 02:00 Amsterdam time and which deploys in `service` mode. Otherwise every
key-bound device's token request answers `503 sync.replica_unavailable` until it is
provisioned, and step 5 of a `service` run — Release All's post-deploy check — still passes,
because `GET /` reads no container.

## Run locally

`build/Deploy-Azure.ps1` wraps this. A local run uses your own sign-in, so of the
prerequisites only 1 and 5 apply. The script needs no secret in the shell: it only warns when
`kv-backlog-sync-we` does not list `sync-token-signing-key` (or cannot be listed), because the
service then refuses to start.

**Pass the subscription.** `-SubscriptionId` has no default, and the script stops without it.
`-SyncResourceGroup` defaults to `rg-backlog-sync`. Sign in to the current tenant with
`az login --tenant <tenant-id>` first; the script then signs azd in to the tenant of that
subscription.

**Pass the owner id on the first deploy** from a machine, with `-OwnerId`. The script keeps it
in the azd environment as `SYNC_OWNER_ID`, and later runs without `-OwnerId` use it from there.
A deploy that finds no owner id fails before it changes anything, because a
provision without one removes the pin from the running service, which then refuses to enrol a
device ([prerequisite 6](#6-the-owner-and-the-oauth-apps-client-id)). A preview only warns.

The script refuses an azd environment that belongs to another subscription, such as one from
before the move. Remove its folder under `.azure/` and run again with `-OwnerId`.

Sync is its only component:

```powershell
./build/Deploy-Azure.ps1 -Mode deploy -SubscriptionId <subscription-id> -OwnerId <owner guid>
```

It selects an existing azd environment rather than recreating it, so it is safe to re-run. The steps
below are what it does.

**Never run `azd down`** on the `backlog-sync` environment. With `AZURE_RESOURCE_GROUP`
set, `azd down` deletes that whole resource group: the live sync tier and its data.

Install the Azure Developer CLI (it is a separate download from the Azure CLI):

```powershell
winget install Microsoft.Azd
```

Sign in and create the environment:

```powershell
azd auth login --tenant-id <tenant-id>
```

```powershell
azd env new backlog-sync --subscription <subscription-id> --location <region>
```

```powershell
azd env set AZURE_RESOURCE_GROUP rg-backlog-sync
```

```powershell
azd env set SYNC_OWNER_ID <owner guid>
```

Preview, then apply:

```powershell
azd provision --preview
```

```powershell
azd provision
```

```powershell
azd deploy sync
```

The template alone can be compiled without any Azure access at all, which is the
fastest way to check a change to it:

```powershell
az bicep build --file infra\sync\main.bicep --stdout
```

## Run from Dev PCs

Dev PCs can carry the sync service as a row on its Overview: whether the deployed build is
behind the repository, and an **Update** that runs the local deploy above. It is a `command`
application in the tool list, with the one property that only this row uses — `available`,
the command that answers which build the service *should* be running. `detect` and
`available` each print one short commit sha; Dev PCs compares the two and offers Update
when they differ.

Dev PCs edits the list only in a local checkout: point it at one in its Settings, and add the
row to `.tools/ai-tools.json` there. The repository is public, so keep the row, which holds
your subscription and owner ids, out of every commit.

```json
{
  "id": "backlog-sync-service",
  "name": "Backlog sync service (Azure)",
  "provider": "command",
  "group": "Backlog cloud",
  "enabled": true,
  "note": "Update deploys the sync tier from this machine with your own Azure sign-in.",
  "detect":    { "command": "pwsh", "args": ["-NoProfile", "-File", "D:\\Repos\\Backlog\\build\\Get-SyncServiceVersion.ps1", "-Side", "deployed", "-Endpoint", "<SYNC_SERVICE_URI>"] },
  "available": { "command": "pwsh", "args": ["-NoProfile", "-File", "D:\\Repos\\Backlog\\build\\Get-SyncServiceVersion.ps1", "-Side", "wanted", "-Endpoint", "<SYNC_SERVICE_URI>"] },
  "install":   { "command": "pwsh", "args": ["-NoProfile", "-File", "D:\\Repos\\Backlog\\build\\Deploy-Azure.ps1", "-Component", "sync", "-Mode", "deploy", "-SubscriptionId", "<subscription-id>", "-OwnerId", "<owner guid>"] }
}
```

Replace the path with your clone's, and the three placeholders with the current deployment's
values. The scripts have no default for any of them.
`build/Get-SyncServiceVersion.ps1` does the two lookups:

- **`-Side deployed`** asks the service. Its anonymous root (`GET /`) reports the commit
  the running container was built from — the SDK stamps `HEAD` into the assembly's
  informational version on every build, so `azd deploy` needs no extra step. The
  entry above passes `-Endpoint` to both sides, because `wanted` compares with the
  deployed build too. Without it the container app is found through `az` by its azd tags, and then `-SubscriptionId` has
  to be passed instead.
- **`-Side wanted`** asks the repository: the newest `origin/main` commit touching what
  the image is built from. The projects are not listed by hand: `build/Get-ReleasePaths.ps1`
  follows the project references from `src/App/Backlog.Sync.Api` in your checkout, as the
  Release All gate does, so a project the service starts to reference counts from then on.
  `infra/sync`, `azure.yaml`, `Directory.Build.props`, `Directory.Packages.props`,
  `global.json` (the SDK that builds the image) and `nuget.config` are added to them. When that commit is already in the deployed build's
  history it prints the deployed sha back, so a merge that touched nothing the service
  ships does not read as an update due.

A service deployed before the root endpoint reported its commit answers without one, and
the row reads as not installed. One
deploy by hand — or pressing Install, which runs the same thing — brings it onto a build
that reports.

## Cost

Indicative, at single-user volume, per ADR 0087: Cosmos serverless a few cents per
month, Container Apps nothing while scaled to zero, Key Vault and Log Analytics inside
the free grants. Well under €5/month. The daily ingestion cap bounds the one line that
could run away: even a day of runaway logging costs about $3, not hundreds.

The container registry is the one line item that is not usage-based — Basic is a
small fixed monthly charge rather than a consumption one, so it is the only thing here
that costs money while nobody is syncing.
