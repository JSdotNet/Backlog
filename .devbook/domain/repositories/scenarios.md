# Scenarios

```meta
type: scenarios
related: [.devbook/domain/repositories/requirements.md, .devbook/domain/repositories/features.md]
```

The end-to-end journeys of the repositories context.

## Retire a repository and bring it back

```meta
type: scenario
related: [.devbook/domain/repositories/features.md#archiving-a-repository, .devbook/domain/repositories/features.md#repository-registration]
```

A person retires a repository nobody works on any more by archiving it in Settings, so it leaves
the scope while its settings and devbook stay, then brings it back with Unarchive. Archiving is
how the registry stays honest without forgetting anything, so a repository that cannot be
retired and restored leaves every list cluttered or loses its history.

### The repository reads archived

- **Given** a registered repository with a local clone holding a devbook
- **When** the person opens its row in Settings › Repositories and chooses Archive
- **Then** the row stays in the list, marked Archived
- **And** its card offers Unarchive

![The repository's row marked Archived with Unarchive on its card](shot:row-archived)

### Its chip leaves the scope

- **Given** show archived is off
- **When** the desktop shell opens
- **Then** the scope offers no chip for the repository

![The scope without the archived repository's chip](shot:chip-gone)

### Show archived offers it marked Archived

- **When** the person turns show archived on
- **Then** the scope offers the repository's chip, marked archived

![The scope offering the archived repository's chip, marked archived](shot:chip-archived)

### Its devbook reads without remarks

- **When** the person scopes to the repository and opens a chapter of its devbook
- **Then** the chapter reads
- **And** no remark control is offered

![An archived repository's chapter read with no remark controls](shot:devbook-read-only)

### Unarchived, its devbook takes remarks again

- **When** the person chooses Unarchive on the repository's row
- **And** opens the same chapter of its devbook
- **Then** the chapter offers a remark control on each passage

![The chapter offering its remark controls again](shot:devbook-remarks-back)
