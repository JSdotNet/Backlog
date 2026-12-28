# Scenarios

```meta
type: scenarios
```

The end-to-end journeys of the brain context.

## Set up a Brain and file into it

```meta
type: scenario
related: [.devbook/domain/brain/features.md#brain-scope, .devbook/domain/brain/features.md#brain-folder-setup, .devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane, .devbook/domain/brain/features.md#repo-links-and-backlinks, .devbook/domain/inbox/features.md#route-to-brain]
```

A person with no Brain yet sets one up from the Brain chip, files an Inbox capture into it as a
note, and follows a note's link into a repository's devbook and back. If this breaks, nothing
the person keeps outside a repository has a home.

### The Brain asks for a folder on first use

- **Given** no Brain folder is set
- **When** the person presses the chip reading Set up your Brain
- **Then** only the tasks with no repository are listed
- **And** the Brain window asks for a folder

![The Brain window asking for a folder](shot:brain-asks-for-folder)

### Create conventions scaffolds the folder

- **Given** the person set an empty folder as the Brain
- **When** they press Create conventions
- **Then** the folder holds `README.md`, `CONVENTIONS.md` and the folders `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive`
- **And** `_templates/` holds `meeting-note.md`, `book.md` and `journal.md`
- **And** the chip reads Brain
- **And** the Brain window shows a tab per area

![The Brain window after Create conventions, one tab per area](shot:conventions-created)

### A capture filed To Brain is a note in the inbox area

- **Given** the Inbox holds a captured article titled "Event sourcing in practice"
- **When** the person routes it To Brain
- **Then** the item leaves the queue as routed
- **And** the `_inbox` area of the Brain window lists a note with that title

![The Brain's inbox area holding the filed note](shot:filed-to-brain)

### A repo link opens the repository chapter

- **Given** a Brain note linking `repo:backlog/.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md`
- **When** the person follows the link's chip
- **Then** a new Devbook window shows that chapter of `backlog`

![The repository chapter the note's link opened](shot:repo-link-opened)

### The Brain window stays on its note

- **Given** the person followed the note's link into `backlog`
- **When** they go back to the Brain window
- **Then** it still shows the note they left

![The Brain window on the note the link was followed from](shot:brain-stayed)
