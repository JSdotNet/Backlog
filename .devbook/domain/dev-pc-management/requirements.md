# Requirements

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

## System tools pane

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#system-tools-pane]
```

> The requirements of the system tools pane's header and kind tabs. The feature
> chapter says what the pane offers; this says what it promises.

### Requirement: The host filter narrows every tab and every count

```meta
type: requirement
```

The system tools pane SHALL show only Claude Code and Claude Desktop entries under Claude, only Copilot entries under Copilot, and entries for no host only under All hosts, with every tab count following it.

#### Scenario: Claude

- **Given** a catalog with plugins for Copilot, for Claude and for both, an MCP server for Claude Desktop, an application and a checklist item
- **When** the reader chooses the Claude filter
- **Then** the plugins for Claude and for both and the Claude Desktop server show, and the Copilot plugin, the application and the checklist item do not

#### Scenario: Counts follow the filter

- **Given** two plugins that are behind, one for Copilot and one for Claude
- **When** the reader chooses the Copilot filter
- **Then** the Plugins tab counts one entry needing action

### Requirement: Each kind tab counts the entries that need action

```meta
type: requirement
```

The system tools pane SHALL mark each kind tab with its count of entries behind, missing or unconfirmed: error tone if any is missing, warning if any is behind, else neutral, and none at zero.

#### Scenario: A missing server

- **Given** one MCP server that is missing and one that is behind
- **When** the pane opens
- **Then** the MCP servers tab reads two in the error tone

#### Scenario: Nothing outstanding

- **Given** applications that are all up to date
- **When** the pane opens
- **Then** the Applications tab carries no count

### Requirement: Entries confirmed by hand are the checklist

```meta
type: requirement
```

The system tools pane SHALL list the applications confirmed by hand under the Checklist tab and every other application under the Applications tab.

#### Scenario: Split

- **Given** an installed application and an item nothing can check
- **When** the reader opens each tab
- **Then** the application is under Applications only and the item is under Checklist only

### Requirement: A group with nothing outstanding starts folded

```meta
type: requirement
```

The system tools pane SHALL draw a catalog group with no entry needing action folded, saying all up to date, and a group with one open, its fold naming its title, how many entries of the tab's kind it holds and, when any do, how many need action.

#### Scenario: Two groups

- **Given** a Baseline group that is up to date and a Team tools group with a missing application
- **When** the pane opens on Applications
- **Then** Baseline is folded and reads All up to date with no count needing action, and Team tools is open and its fold says one needs action

### Requirement: The headline counts each kind of outstanding in order

```meta
type: requirement
```

With several kinds outstanding on the open tab, the system tools pane SHALL count those behind, missing and to confirm, separately and in that order, and with one kind keep "n of m are behind".

#### Scenario: Mixed Overview

- **Given** three plugins behind, two applications missing and one unconfirmed checklist item
- **When** the pane opens on the Overview
- **Then** the headline reads "Three updates waiting, two tools missing and one item to confirm"

#### Scenario: Kind tab

- **Given** two plugins behind and one missing
- **When** the reader opens Plugins
- **Then** the headline reads "Two plugins behind and one missing"

### Requirement: An open group shows its work before what matches

```meta
type: requirement
```

Under All, the system tools pane SHALL list an open group's entries needing action first, with its matching entries behind one counting control, shown once pressed, across re-checks; under Needs action it holds nothing back.

#### Scenario: Reveal

- **Given** a Plugins group with two plugins behind and three that match
- **When** the reader opens Plugins
- **Then** the two behind show with "3 more up to date — show", and pressing it adds the three under them

### Requirement: The tab and the host filter are remembered on this machine

```meta
type: requirement
```

The system tools pane SHALL reopen on the tab and the host filter it was last left on, on the same machine.

#### Scenario: Reopen

- **Given** the reader left the pane on the Checklist tab with the Copilot filter
- **When** the pane is opened again on this machine
- **Then** it opens on the Checklist tab with the Copilot filter

### Requirement: The check line says when the catalog was last checked

```meta
type: requirement
```

Under the headline the system tools pane SHALL say how long ago the catalog was checked and how many of the tab's entries match, changing only when the pane redraws.

#### Scenario: Minutes ago

- **Given** a catalog checked twelve minutes ago with five of eight plugins matching
- **When** the reader opens Plugins
- **Then** the line says twelve minutes ago with five of eight matching

#### Scenario: No timer

- **Given** the pane open on a catalog checked just now
- **When** ten minutes pass without a redraw
- **Then** the line still says just now

### Requirement: The pane does not scroll sideways at phone width

```meta
type: requirement
```

At phone width the system tools pane SHALL fit its width, scrolling the tab strip on its own row and wrapping group labels, row actions and long notes inside their cards.

#### Scenario: Tab strip

- **Given** a phone-width window
- **When** the pane opens
- **Then** the tab strip scrolls on its own row

#### Scenario: Long note

- **Given** a row whose note holds a long registry path
- **When** the pane opens at phone width
- **Then** the path breaks inside the card

### Requirement: The keyboard reaches every control

```meta
type: requirement
```

The system tools pane SHALL reach every control from the keyboard in reading order, with the arrow keys moving along the host filter and the tab strip.

#### Scenario: Along the strip

- **Given** the keyboard focus on the Plugins tab
- **When** the reader presses the right arrow
- **Then** the focus moves to the Marketplaces tab

### Requirement: Escape closes a dialog before the pane

```meta
type: requirement
```

Escape in one of the system tools pane's dialogs SHALL close that dialog and leave the pane open, so that only the next Escape closes the pane.

#### Scenario: Dialog open

- **Given** the Add tool dialog open over the pane
- **When** the reader presses Escape
- **Then** the dialog closes with the pane still open

#### Scenario: No dialog

- **Given** the pane with no dialog open
- **When** the reader presses Escape
- **Then** the pane closes

## Overview tab

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#overview-tab]
```

> The requirements of the system tools pane's Overview tab.

### Requirement: Overview is where a new machine opens

```meta
type: requirement
```

The system tools pane SHALL open on the Overview tab on a machine that has no remembered tab.

#### Scenario: First open

- **Given** a machine that has never been on a tab of the pane
- **When** the pane opens
- **Then** the Overview tab is on show

### Requirement: The headline figures count the entries this machine wants

```meta
type: requirement
```

The Overview SHALL show how many entries match the catalog out of the entries this machine wants and whose version was looked up, with the matching, behind, missing and unconfirmed shares said in words, the entries behind split by host, the missing entries split into those installable from here and those installed by hand, and the count of cached versions nothing loads.

#### Scenario: Mixed machine

- **Given** three matching entries, a plugin behind on Claude, an application behind, an application missing that is installed by hand, an unconfirmed checklist item and a switched-off plugin
- **When** the pane opens
- **Then** Matches the catalog reads 3 of 7, and Updates reads 2 with Claude 1 and Machine 1

### Requirement: The Updates split adds up to the Updates figure

```meta
type: requirement
```

The Overview SHALL count every entry behind on exactly one line of the Updates split: under the one host it is for or the one host that reports it behind, under Both
when it is for both hosts and both or neither report it, under Machine when it has
no host, so the lines always sum to the Updates figure, under every host filter.

#### Scenario: Behind on both hosts

- **Given** a plugin for both hosts behind on both, a plugin for both hosts behind on Copilot only, a Claude plugin behind and an application behind
- **When** the pane opens
- **Then** Updates reads 4 with Copilot 1, Claude 1, Both 1 and Machine 1

#### Scenario: Claude filter

- **Given** the same machine
- **When** the reader chooses the Claude filter
- **Then** the plugin behind on Copilot only still counts once, under Copilot, and the lines sum to the Updates figure

### Requirement: Needs you lists every action in a fixed order

```meta
type: requirement
```

The Overview SHALL list one card per entry needing action, updates first, then missing entries, then unconfirmed checklist items, then the stale cache, each carrying exactly one control — Update, Install, a link to the download page for an entry installed by hand, Done here for a checklist item, or Clear for the stale cache, and SHALL say under the detail of a card whose step failed in the last Update all why it failed, until the next run starts.

#### Scenario: Order

- **Given** an unconfirmed checklist item, an application missing that is installed by hand, a missing plugin, a plugin behind and a stale cached version, in that catalog order
- **When** the pane opens
- **Then** Needs you reads Update, Install by hand, Install, Confirm, Clear the stale cache, in that order

#### Scenario: Nothing to do

- **Given** a catalog whose every entry matches
- **When** the pane opens
- **Then** Needs you says everything matches the catalog and lists nothing

#### Scenario: A failed step

- **Given** an Update all whose step for one plugin failed with "network unreachable"
- **When** the run ends
- **Then** that plugin's card reads "Update all failed here: network unreachable" and still carries one control

### Requirement: The host filter narrows every Overview figure

```meta
type: requirement
```

The Overview SHALL count only the entries the host filter shows, in every tile, in Needs you and in every kind bar.

#### Scenario: Copilot

- **Given** a mixed machine whose only Copilot entry is a matching plugin
- **When** the reader chooses the Copilot filter
- **Then** Matches the catalog reads 1 of 1 and Needs you says everything matches the catalog

### Requirement: Last run shows the last finished run

```meta
type: requirement
```

The Overview SHALL show this machine's last finished run with its outcome, kind, finish time, steps succeeded, duration and last transcript lines, and its whole transcript a click away, and no card without one.

#### Scenario: Partly failed Update all

- **Given** an Update all that updated one of two tools in 72 seconds
- **When** the pane opens
- **Then** Last run reads Partly failed, Update all, 1 of 2 steps succeeded and 1 min 12 s

#### Scenario: No run yet

- **Given** a machine that has never finished a run
- **When** the pane opens
- **Then** there is no Last run card

### Requirement: The strip's transcript link opens the last run

```meta
type: requirement
```

The tab strip SHALL offer "Last run transcript" whenever this machine has a last finished run, opening that run's whole transcript as the Last run card does, and while the pane has command output but no last run, SHALL open that output instead.

#### Scenario: After a restart

- **Given** a machine with a last finished run, and an app just restarted with no command run since
- **When** the reader presses Last run transcript
- **Then** that run's whole transcript opens

### Requirement: The footer names where the setup comes from

```meta
type: requirement
```

At its foot the Overview SHALL name the catalog this machine reads and, where named, the file of its own choices, and offer Add tool and Import only where the host can write the catalog.

#### Scenario: Read-only host

- **Given** a host that only reads the catalog
- **When** the pane opens
- **Then** the footer names the catalog and offers neither Add tool nor Import

### Requirement: A machine with no catalog is offered three ways to start

```meta
type: requirement
```

On a machine with no catalog, the Overview SHALL say where the catalog would be written and offer to create it from this machine, import a team catalog or create an empty one.

#### Scenario: Where it would go

- **Given** a machine with no catalog
- **When** the pane opens
- **Then** the Overview names the path the catalog would be written to

#### Scenario: Three choices

- **Given** a machine with no catalog
- **When** the pane opens
- **Then** it offers Create from this machine, Import a team catalog and an empty catalog

### Requirement: An empty catalog offers to add or import only where the host can write

```meta
type: requirement
```

On a catalog with nothing in it, the Overview SHALL offer to add a tool or import a team catalog where the host can write the catalog and say it is read-only elsewhere.

#### Scenario: Writable host

- **Given** an empty catalog on a host that can write it
- **When** the pane opens
- **Then** the Overview offers Add tool and Import

#### Scenario: Read-only host

- **Given** an empty catalog on a host that only reads it
- **When** the pane opens
- **Then** the Overview says the catalog is read-only here

### Requirement: A hand-installed entry links to its download page

```meta
type: requirement
```

The Overview SHALL link a hand-installed entry to its catalog's http or https download page, else to its winget id's winstall.app page or its VS Code extension's Marketplace page, else to its kind's tab.

#### Scenario: Catalog page

- **Given** a missing application installed by hand whose entry names https://example.com/tool
- **When** the pane opens
- **Then** its Needs you card links to https://example.com/tool

#### Scenario: Winget id

- **Given** a missing application installed by hand with the winget id Contoso.Tool and no download page
- **When** the pane opens
- **Then** its card links to the winstall.app page for Contoso.Tool

#### Scenario: Neither

- **Given** a missing entry installed by hand with no download page and no winget id or extension
- **When** the pane opens
- **Then** its card links to its kind's tab

### Requirement: A kind bar opens its tab

```meta
type: requirement
```

The Overview SHALL show one bar per kind counting the entries that match, which when pressed opens that kind's tab with the keyboard focus on that tab in the strip.

#### Scenario: Press a bar

- **Given** the Overview with a Plugins bar reading four of five
- **When** the reader presses that bar
- **Then** the Plugins tab opens with the focus on it in the strip

## Catalog authoring

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#catalog-authoring]
```

> The requirements of authoring the tool catalog from the machine.

### Requirement: An import replaces the whole catalog or nothing

```meta
type: requirement
```

The system tools pane SHALL replace the whole catalog with a valid imported one, keeping the prior catalog as a backup, and leave the catalog untouched when the import is invalid.

#### Scenario: Valid import

- **Given** a catalog with three entries
- **When** the reader imports a valid catalog of two entries
- **Then** the catalog holds those two entries with the prior one kept as a backup

#### Scenario: Invalid import

- **Given** a catalog with three entries
- **When** the reader pastes text that is not a valid catalog
- **Then** the import is rejected with the three entries still declared

### Requirement: Removing an entry clears this machine's overrides for it

```meta
type: requirement
```

The system tools pane SHALL clear every override this machine recorded against an entry when that entry is removed from the catalog.

#### Scenario: Switched-off plugin

- **Given** a plugin this machine has switched off
- **When** the reader removes the plugin from the catalog
- **Then** this machine's choices hold no override for that plugin

### Requirement: Creating a catalog leaves an existing one alone

```meta
type: requirement
```

The system tools pane SHALL create a catalog only where none exists, writing over no existing catalog.

#### Scenario: A catalog appears meanwhile

- **Given** a machine offered the choice to create a catalog
- **When** a catalog appears at that path before the reader chooses
- **Then** creating leaves the existing catalog as it was

### Requirement: A catalog created from this machine carries no secret

```meta
type: requirement
```

The system tools pane SHALL leave every header and environment value out of a catalog created from this machine and say after the write what it left out.

#### Scenario: A server with a token

- **Given** an MCP server registered with Claude with an Authorization header and an API key in its environment
- **When** the reader creates the catalog from this machine
- **Then** the server's entry carries neither value

#### Scenario: What was left out

- **Given** a plugin installed for one project only
- **When** the reader creates the catalog from this machine
- **Then** the pane says the project plugin was left out

## Local tool enablement and updates

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates, .devbook/domain/dev-pc-management/features.md#last-run-record]
```

> The requirements of acting on the tools of the machine the person is at.

### Requirement: Each tool action reports its outcome

```meta
type: requirement
```

The system tools pane SHALL report whether each check, update, install and switch on or off succeeded.

#### Scenario: A failed update

- **Given** a plugin whose update fails
- **When** the reader presses Update on its row
- **Then** the pane says the update failed

### Requirement: A running Update all shows its progress

```meta
type: requirement
```

While an Update all runs, the system tools pane SHALL show how many tools it takes, how many are done and how many are running, and offer no check or update until it ends.

#### Scenario: Progress

- **Given** an Update all of three tools with one done and one running
- **When** the pane redraws
- **Then** the header reads Updating with three tools, one done and one running

#### Scenario: Locked

- **Given** an Update all still running
- **When** the reader looks at the toolbar
- **Then** Check and Update are unavailable

### Requirement: This run lists every tool the run takes

```meta
type: requirement
```

While an Update all runs, the system tools pane SHALL list every tool it takes in order, each with its state, the versions it goes from and to and, once finished, its duration, beside the run's transcript.

#### Scenario: Mid-run

- **Given** an Update all of two plugins whose first finished in eight seconds
- **When** the pane redraws
- **Then** This run reads the first done in 8 s with the second running

### Requirement: A failed step returns its tool to needing action

```meta
type: requirement
```

The system tools pane SHALL show a tool whose step failed in the last run as needing action, with the reason under its row, until the next run starts.

#### Scenario: Failed step

- **Given** an Update all whose step for one plugin failed with "network unreachable"
- **When** the run ends
- **Then** the plugin's row needs action with "network unreachable" under it

#### Scenario: Next run

- **Given** that failed plugin
- **When** the next run starts
- **Then** the reason leaves its row

### Requirement: A read-only host's Update all is kept as a failed run

```meta
type: requirement
```

On a host that only reads the catalog, the system tools pane SHALL refuse an Update all before any tool is touched and keep it as a failed last run with no tool steps, the refusal as its transcript.

#### Scenario: Read-only host

- **Given** a host that only reads the catalog
- **When** the reader starts Update all
- **Then** Last run reads Failed with no tool steps
