---
name: c4-containers
description: "Generate the C4 container level of this repository's arc42 workspace from whatever runs it — an orchestrator, a compose file, a deployment manifest — into .devbook/architecture/c4/generated/containers.dsl, and report what has no mapping or description. Use when: devbook:c4-update runs, refresh the container level, the generated containers are stale."
goal: "Write .devbook/architecture/c4/generated/containers.dsl from this repository's runtime source — one container per element, reopened under its hand-written system with !element, and one relationship per reference between two of them — or say the level was skipped and why; and report every resource with no mapping and every container with no description, inventing neither."
---

# C4 Containers

Generate level 2 from the code. **Edit this file** — the source and the command are this
repository's; what the file must hold and what is reported are fixed by the wrapper's goal.

## Source

Invoke `app-defaults:c4-containers`, which starts its own isolated instance of the Aspire
AppHost, reads its resources and references, and stops it. The mapping it reads is
`.devbook/architecture/c4/aspire-map.json`. When that skill is not in the skill list, skip this level
and say `app-defaults` is not installed.

## Writes

`.devbook/architecture/c4/generated/containers.dsl`, opening with a comment that names its generator
and says no person edits it. Each container sits inside `!element <system> { … }`, a system
`workspace.dsl` already declares, and its identifier is the one the rest of the workspace
knows it by. Nothing else under `generated/` is this level's.

What a person writes for the generator to read, such as a mapping file, sits in
`.devbook/architecture/c4/`, never in `generated/`.

## Report

Each resource the source has that the mapping neither keeps nor drops, and each container
with no description, one line each. A person decides every one: never invent an identifier, a
mapping entry, or a description to silence it.
