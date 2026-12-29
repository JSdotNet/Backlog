# Dev PC Management

```meta
type: features
```

> Features and sub-features this bounded context supports, described in
> business/ubiquitous language rather than implementation terms.

## PC registration

```meta
type: feature
```

The desktop app registers its machine with the cloud on startup. It reports the
machine's:

- name and OS;
- local and public IP;
- MAC address and status.

A heartbeat tracks whether the machine is online, sleeping or offline, and the
registration is removed after a period of inactivity.

Not built. The Dev PCs app needs no machine identity, and the machine list is
[Sessions'](../sessions/domain.md#machine-registry), which session records fill.

## Wake-on-LAN

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#pc-registration]
```

Send a magic packet to wake a registered PC that is sleeping or powered off.

```mermaid
sequenceDiagram
    actor Person
    participant App as Desktop app
    participant Cloud as Cloud service (relay and registry)
    participant PC as Target PC

    Person->>App: Wake the PC
    alt the PC is on the same local network
        App->>PC: magic packet
    else the PC is elsewhere
        App->>Cloud: wake request
        Cloud->>Cloud: queue the request
        Cloud->>PC: magic packet, through the relay
    end
    PC->>Cloud: heartbeat resumes
    Cloud-->>App: the PC is online
    App->>Person: wake verified
```

A wake counts as done only when the PC's heartbeat resumes. A request that needs
the relay waits in the cloud's queue until it can be sent.

Not built, and left out of the Dev PCs app: waking another PC needs more than an
app on one PC.

## Remote desktop session

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#pc-registration]
```

Start a remote desktop session to any online PC, over RDP with VNC as the
fallback. The cloud brokers the connection details, and a relay can tunnel the
session to a machine behind NAT or a firewall.

Not built, and left out of the Dev PCs app.

## Machine status dashboard

```meta
type: feature
related: [.devbook/domain/insights/features.md#personal-productivity-dashboard]
```

List all registered PCs, each with:

- its current state and last-seen time;
- its uptime;
- the desktop app version it runs.

Each row offers quick actions: wake, connect, and optionally shut down.

## Configuration and tool version tracking

```meta
type: feature
```

Report installed tool versions on startup and on demand, store version snapshots,
compare them against the team tool baseline the
[tool catalog](#copilot-tool-catalog) declares, and alert when a tool is outdated
or incompatible.

### Copilot tool catalog

```meta
type: sub-feature
related: [.devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md, .devbook/domain/dev-pc-management/domain.md#team-tools-baseline]
```

Track the plugins, marketplaces, MCP servers, applications and command-line tools
a development machine should run, in a catalog the repository declares and each machine
layers its own choices over. Each tool reads up to
date, behind or not installed, and a manual check takes this machine's
acknowledgement instead. The catalog is the
[team tool baseline](domain.md#team-tools-baseline).

### Catalog authoring

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
related: [.devbook/domain/dev-pc-management/requirements.md#catalog-authoring]
```

Author the catalog without editing a file. A person can create one, empty or
[from this machine](domain.md#team-tools-baseline), on
[the start screen](requirements.md#requirement-the-start-screen-creates-a-list) or on the Tool list page of
[a checkout without one](requirements.md#requirement-a-checkout-without-a-list-can-be-given-one).
They can also add an entry with its download page, remove one, or
[import a whole catalog](requirements.md#requirement-an-import-replaces-the-whole-catalog-or-nothing)
from a file or pasted text.

### Tool list format

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
related: [.devbook/domain/dev-pc-management/requirements.md#tool-list-format]
```

Keep one tool list for every machine, in install order, older catalogs readable. A row
is [on for the hosts it names](requirements.md#requirement-a-row-is-on-for-the-hosts-its-list-names),
herdr among them, says whether it
[sets up the PC](requirements.md#requirement-a-row-that-sets-up-the-pc-is-not-an-application),
and carries its needs, script and check for a [setup run](#setup-run), and
[other ids it installs as](requirements.md#requirement-a-program-installed-another-way-is-not-missing).
The list also holds Claude's rules and a marketplace's earlier names.

## Remote tool updates

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#configuration-and-tool-version-tracking]
```

Trigger single, targeted, or bulk tool updates from the dashboard. Updates queue
for offline PCs.

Not built, and left out of the Dev PCs app, which updates only the PC it runs on, through
[local tool enablement and updates](#local-tool-enablement-and-updates).

**Tool update lifecycle**

```mermaid
stateDiagram-v2
    [*] --> Queued : update requested and authorized
    Queued --> InProgress : machine online, package manager runs
    InProgress --> Succeeded : update completed
    InProgress --> Failed : update failed
    Failed --> RolledBack : previous version restored
    Succeeded --> [*] : archived as an Update Record
    Failed --> [*] : archived as an Update Record
    RolledBack --> [*] : archived as an Update Record
```

A queued update is a [Pending Update](domain.md#pending-update) and waits while
its machine is offline. [Remote Update](domain.md#remote-update) runs it through
the machine's native package manager. Once it completes or fails, it is kept as an
[Update Record](domain.md#update-record). Updates report progress with rollback on failure, and an update can require explicit confirmation.

### Local tool enablement and updates

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
related: [.devbook/domain/dev-pc-management/requirements.md#local-tool-enablement-and-updates, .devbook/domain/dev-pc-management/domain.invariants.md#invariant-the-only-missing-tools-update-all-takes-are-marketplaces-and-installable-applications]
```

Act on the machine the person is sitting at: re-check the catalog for newer
versions, update one tool or every updatable one at once, and switch a tool on
or off for this machine alone. While every tool updates, the other
[update buttons wait](requirements.md#requirement-a-running-update-all-locks-update-all-and-the-row-buttons).

### Last run record

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates]
related: [.devbook/domain/dev-pc-management/domain.md#last-tool-run, .devbook/domain/dev-pc-management/requirements.md#requirement-a-read-only-hosts-update-all-is-kept-as-a-failed-run]
```

Keep the last run this machine finished, whether an Update all, Update, Install
or Clear stale cache, so its outcome, each tool's step and the whole transcript
survive an app restart. Only the latest is kept: a new run replaces it once it
finishes.

## Setup run

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
related: [.devbook/domain/dev-pc-management/requirements.md#setup-run, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

```mermaid
flowchart LR
    Check[Check the PC] --> Groups[Group: app installs, administrator, by hand]
    Groups --> Run[Run in the order the needs give]
    Run --> Admin[Administrator step: own elevated process]
    Run --> Restart[Restart needed: save the place]
    Restart --> Resume[Continue after sign-in]
    Admin --> Run
    Resume --> Run
    Run --> Done[Done, failed, and the checklist by hand]
```

Set up a new PC from start to finish, once Backlog is installed, which opens without a sign-in.
Each row names the rows it needs, and the run follows that order; a failed step
holds back only the steps that need it. Windows asks once per administrator step while Backlog
itself runs without those rights. After a restart and sign-in, Windows opens Backlog on the Dev
PCs window and the run continues. The person can restart later; only the steps that need it wait.

While the old Dev PCs app is installed, the window is read-only. It says why and offers to
uninstall that app.

> **Not built yet:** today the Dev PCs app does the run, without Backlog.

### Script steps

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#setup-run]
related: [.devbook/domain/dev-pc-management/requirements.md#script-steps]
```

Run a script from the list's scripts folder as a step, read before its first run and after
it changes. A script asks nothing, can run again, and ends done, failed or restart needed.
A check says whether a step is done; without one, the person ticks it. Plugin rows stay
read-only while the AI tools script is a step.

### AI tools steps

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#setup-run]
related: [.devbook/domain/dev-pc-management/requirements.md#setup-run]
```

Install the list's marketplaces, plugins, MCP servers and command-line tools in the same run, once
the programs they need are there. The Review shows them as a few steps: one per plugin repository,
one for the servers, one for the command-line tools. Each says what it installs and takes off.

### Claude steps

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#script-steps]
related: [.devbook/domain/dev-pc-management/requirements.md#claude-steps]
```

Do for Claude and the herdr accounts what a plugin row does not, each a script step: close the
programs that lock plugin files, follow a renamed or moved marketplace, install herdr's plugins
and [MCP servers](requirements.md#requirement-herdrs-accounts-hold-the-mcp-servers-that-are-on-for-herdr), add the list's allow and deny rules, and remove a project's second plugin install. The
rules wait for the [step that brings their plugin](#ai-tools-steps).

### Setup guide in the app

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#setup-run]
related: [.devbook/domain/dev-pc-management/requirements.md#setup-guide-in-the-app]
```

Read the setup guide where a step needs it: how to do a step by hand, and what to try when a
step fails, else its output. A Guide page shows the whole guide, split into what the person does
and what the app does. A heading the guide lost opens the whole guide.

## Tool list page

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#tool-list-format]
related: [.devbook/domain/dev-pc-management/requirements.md#tool-list-page, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

```mermaid
flowchart LR
    List[Tool list page] --> Entries[Add, import, remove entries]
    List --> Switch[Switch an entry on or off here]
    Overview[Overview] --> Check[Check again, Update all, Update, Install]
    Overview --> Repo[Update a repository's plugins]
    Overview --> Hand[Done here, Undo]
    Overview --> Cache[Clear the stale cache]
    Overview --> Output[Last run output]
    Setup[Set up this PC] --> Run[Review, Install, Finish by hand]
```

Keep the list in Dev PCs on [a page of its Settings](requirements.md#requirement-settings-holds-the-tool-list-page):
one tab per kind, a name filter,
[a host filter where entries name hosts](requirements.md#requirement-the-tool-list-page-filters-by-host-only-where-entries-name-hosts), and per entry its hosts, notes and setup fields, its on-or-off switch for this PC and, where the list
can be edited, Remove; [Add and Import](requirements.md#requirement-the-tool-list-page-offers-add-tool-and-import-only-where-the-host-can-write)
sit beside it. It reopens on
[the tab and host it was left on](requirements.md#requirement-the-tab-and-the-host-filter-are-remembered-on-this-machine).
A machine with no list yet is offered
[three ways to start](requirements.md#requirement-a-machine-with-no-catalog-is-offered-three-ways-to-start).
Nothing on it checks, installs or updates this PC.

### Overview list

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#tool-list-format]
related: [.devbook/domain/dev-pc-management/requirements.md#overview-list, .devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates, .devbook/domain/dev-pc-management/features.md#last-run-record]
```

See [what needs the person or the whole list](requirements.md#requirement-the-overview-shows-what-needs-the-person-or-the-whole-list),
[one type at a time](requirements.md#requirement-the-overview-filters-on-type) if they want, each row with
[what to do about it](requirements.md#requirement-every-row-on-the-overview-says-what-to-do), and
[when this PC was last checked](requirements.md#requirement-the-overview-says-when-this-pc-was-last-checked).
[A type's count](requirements.md#requirement-the-overviews-count-of-a-type-opens-its-tab) opens its tab. Plugins show
[by repository](requirements.md#requirement-plugins-show-by-repository-with-what-is-on-and-off), with
[one Update each](requirements.md#requirement-a-repositorys-update-leaves-its-plugins-as-the-list-has-them) to match the list.

## Settings

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#tool-list-format]
related: [.devbook/domain/dev-pc-management/requirements.md#settings, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

Set what is this PC's own, beside where the list comes from and the disk limits.

[Different on this PC](requirements.md#requirement-settings-lists-what-this-pc-switched-itself)
lists each entry this PC switched on or off itself. A switch on the tool list page keeps this
PC's choice whatever the list says later. Switching on an entry with named hosts
[follows the list](requirements.md#requirement-a-row-is-on-for-the-hosts-its-list-names).
[Follow the list](requirements.md#requirement-follow-the-list-takes-this-pcs-choice-out) gives
the entry back to the list; what is then missing or left over shows on the Overview.

> **Not built yet:** today Settings also holds the [MCP server](#mcp-server),
> [App updates](requirements.md#requirement-settings-says-whether-dev-pcs-is-up-to-date) for the
> Dev PCs app, and a [Backlog section](requirements.md#requirement-settings-opens-backlog-when-it-is-installed)
> that opens Backlog. Backlog's header
> [links to that app](requirements.md#requirement-backlogs-header-links-to-dev-pcs).

## Disk space

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#setup-run]
related: [.devbook/domain/dev-pc-management/requirements.md#disk-space, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

Notice a drive running full and free space without losing work. Dev PCs checks each drive when
its window opens and hourly until it closes. It warns under Needs you below a limit per drive:
15% free by default. The warning opens the worktrees that can go, with their
sizes, beside those that stay and why. The person confirms a choice, then sees the space freed and
what to retry. Nothing is deleted by itself, and branches stay. A worktree can go with no open
changes and its branch merged or gone on the remote, unless
[another repository](requirements.md#requirement-a-worktree-with-another-repository-inside-it-is-kept) or, with an older
Git, [a folder link](requirements.md#requirement-a-worktree-with-a-folder-link-is-kept-while-git-may-follow-the-link)
is inside it.

> **Not built yet:** today the Dev PCs app checks at start.

### Worktrees in use

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#disk-space]
related: [.devbook/domain/dev-pc-management/requirements.md#worktrees-in-use]
```

Leave a worktree somebody is working in off the list: one where a file, or a Claude or
Copilot session log for that folder, changed in the last 24 hours. It shows under what stays,
as used in the last 24 hours, and is asked again just before a removal. Caches come later.

### Docker data

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#disk-space]
```

See what Docker holds beside the worktrees: images, containers, volumes and build cache, each
with its size. Clean up stopped containers, untagged images and the build cache after
confirming the list. When Docker is missing or silent, the card says so and the worktrees
still work.

### Containers by repository

```meta
type: sub-feature
depends-on: [.devbook/domain/dev-pc-management/features.md#docker-data]
```

Clean up one project's stopped containers and keep another's. They are listed per repository that
created them, with their number, size and when the last one stopped. Where only a Compose project or
an Aspire application is known, that is the group. The rest are a group of their own. Nothing is
ticked at first.

## MCP server

```meta
type: feature
depends-on: [.devbook/domain/dev-pc-management/features.md#tool-list-format]
related: [.devbook/domain/dev-pc-management/requirements.md#mcp-server, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

Let an AI session on this PC work with the tool list through Backlog's MCP server. The session can
read:

- the list's entries, by kind and by host, each with its state here;
- this PC's status;
- the output of the last run.

It can also add, change or remove an entry when the list is read from a checkout, under the rules
the screens follow. While the window is [read-only](#setup-run), such a change is turned down with
that reason. Installing, updating and running a setup step stay a click in the window.

> **Not built yet:** today Dev PCs has a server of its own, which answers while the app is open. The
> person [registers it with Claude](requirements.md#requirement-registering-with-claude-changes-only-dev-pcs-own-entry)
> from Settings.

## Security

```meta
type: feature
```

Require authentication for registration and connections. Wake, connect and update
also need explicit authorization. Communication is encrypted, and the
cloud stores no target-machine credentials.
