# Features

```meta
type: features
```

## Pairing a device

```meta
type: feature
feature-flag: .devbook/domain/sync/context.md#taking-part-in-sync
related: [.devbook/arc42/adr/guidelines/0012-authentication-external-identity-providers.md, .devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md, .devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md, .devbook/domain/sync/domain.md#device, .devbook/domain/sync/domain.md#pairing-code, .devbook/domain/sync/requirements.md#pairing-a-device, .devbook/domain/work/domain.md#device, .devbook/domain/notifications/context.md, .devbook/domain/capture/scenarios.md#capture-on-the-phone-and-find-it-on-the-desktop, .devbook/domain/sync/scenarios.md#keep-one-backlog-on-the-desktop-and-the-phone]
```

```mermaid
sequenceDiagram
    participant First as First device
    participant Second as Second device
    participant Sync as Sync service
    First->>Sync: Sign in with GitHub, then register with its public key
    Sync-->>First: Its device id, under the owner
    First->>Sync: Ask for a pairing code
    Sync-->>First: Pairing code
    Note over First,Second: The person enters the code on the second device
    Second->>Sync: Redeem the code with its own public key
    Sync-->>Second: Its device id, same owner
    Second->>Sync: Assertion signed with its device key
    Sync-->>Second: Short-lived device token
```


Join a second machine to the same backlog by entering, once, a short
[Pairing Code](domain.md#pairing-code) shown on the first. The first device enrols
through the owner's GitHub sign-in, and signing in again recovers a lost one and revokes the owner's other devices. The
Devices settings page shows the code, takes it on the second machine, and
[lists every paired device](requirements.md#requirement-a-refused-device-is-revoked)
so the person can revoke one.

Each device proves itself with its own [Device key](domain.md#device-key), so a
[copied app folder is of no use](requirements.md#requirement-a-key-bound-device-is-taken-only-on-an-assertion-its-key-signed),
and it reaches only
[its owner's data](requirements.md#requirement-every-sync-call-is-scoped-to-the-tokens-owner).

Once the code is redeemed, the desktop that showed it asks its person "Pair
*device name*?". Allow keeps the device, and turning it down
[revokes it](requirements.md#requirement-a-refused-device-is-revoked).

## Syncing between devices

```meta
type: feature
feature-flag: .devbook/domain/sync/context.md#taking-part-in-sync
related: [.devbook/domain/sync/requirements.md#syncing-between-devices, .devbook/domain/work/features.task.md#multi-device-sync, .devbook/domain/sessions/features.md#sessions-from-another-machine, .devbook/domain/sync/context.md, .devbook/domain/capture/scenarios.md#capture-on-the-phone-and-find-it-on-the-desktop, .devbook/domain/sync/scenarios.md#keep-one-backlog-on-the-desktop-and-the-phone]
depends-on: [.devbook/domain/sync/features.md#pairing-a-device]
```


Work started on one machine is there on the next: each paired device pushes what
changed on it and pulls what changed elsewhere, in the background. That covers
tasks and the kinds riding with them, session records, Devbook remarks and subject
states, and each repository's autonomy record.

Each device keeps its own store as the canonical copy, so working offline only
delays when the others find out. Each kind's owner says what syncing means for it,
as [Multi-device sync](../work/features.task.md#multi-device-sync) does for tasks.
A push does not move a document backwards
([Change Precedence](domain.md#change-precedence)).

When the service is newer than an installed app, that app
[stops syncing](requirements.md#requirement-a-device-sends-nothing-to-a-newer-sync-service),
asks the person to update Backlog, and keeps everything it had waiting.

## Carrying captures to the Inbox

```meta
type: feature
feature-flag: .devbook/domain/sync/context.md#taking-part-in-sync
related: [.devbook/domain/sync/requirements.md#syncing-between-devices, .devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md, .devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md, .devbook/domain/inbox/dependencies.md, .devbook/domain/capture/domain.invariants.md#invariant-a-captures-tombstone-is-final]
depends-on: [.devbook/domain/sync/features.md#pairing-a-device]
```


A capture made on the phone or in the IDE reaches the desktop's
[Inbox](../inbox/domain.md#inbox-item) with its attachments, so a thought jotted
away from the desk is waiting there. Until the desktop deals with it, the person
can reword or withdraw it from the phone. Once the desktop routes or archives the
item, the phone learns it was dealt with, and
[that decision stands](../capture/domain.invariants.md#invariant-a-captures-tombstone-is-final)
against a late edit.

A capture needs
[a title and a source](requirements.md#requirement-a-capture-has-a-title-and-a-source), and
[a time near the service's clock](requirements.md#requirement-a-captures-time-is-near-the-services-clock).

A capture made while the service is newer than the phone's app waits in the outbox
until the app is updated or the service rolled back
([A phone holds its outbox for a newer sync service](requirements.md#requirement-a-phone-holds-its-outbox-for-a-newer-sync-service)).

## Capturing from claude.ai

```meta
type: feature
related: [.devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md#8-a-remote-agent-reaches-backlog-through-oauth-21-on-the-sync-service, .devbook/domain/sync/requirements.md#capturing-from-claudeai, .devbook/domain/sync/domain.md#connector-client, .devbook/domain/sync/domain.md#connector-authorization, .devbook/domain/sync/domain.md#connector-refresh-token, .devbook/domain/sync/domain.md#connector-token]
depends-on: [.devbook/domain/sync/features.md#carrying-captures-to-the-inbox]
```

```mermaid
sequenceDiagram
    participant Claude as claude.ai connector
    participant Auth as Sync service, authorization server
    participant GitHub
    participant Mcp as Sync service, /mcp
    Claude->>Auth: Authorize, with an S256 challenge
    Auth->>GitHub: The owner signs in
    GitHub-->>Auth: The owner's account
    Auth-->>Claude: After consent, a one-time code
    Claude->>Auth: Code, verifier and client secret
    Auth-->>Claude: Connector token for /mcp, and a refresh token
    Claude->>Mcp: capture_to_inbox, with the connector token
    Mcp-->>Claude: Filed on the owner's replica
```


Capture into the owner's Inbox from the Claude mobile app, through a claude.ai
custom connector, without opening the desktop to the internet. The sync service
signs the owner in and takes the captures, so nothing reaches the desktop but the
replica.

The owner sets it up from the desktop's MCP server page: the Remote connector card
makes the [Connector Client](domain.md#connector-client)'s secret and
[shows it once](requirements.md#requirement-the-connector-secret-is-shown-once-to-the-owner),
with the client id and redirect to enter in claude.ai.
[Revoking it there cuts claude.ai off at once](requirements.md#requirement-revoking-the-connector-secret-cuts-claudeai-off-at-once).
The connector holds one permission, and its
[one tool files a capture](requirements.md#requirement-a-capture-from-claudeai-lands-on-the-replica)
the way the phone does ([Carrying captures to the Inbox](#carrying-captures-to-the-inbox)).
