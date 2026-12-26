---
name: c4-containers
description: "Generate the C4 container level of this repository's arc42 workspace from whatever runs it — an orchestrator, a compose file, a deployment manifest — into .devbook/architecture/c4/generated/containers.dsl, and report what has no mapping or description. Use when: devbook:c4-update runs, refresh the container level, the generated containers are stale."
---

**Goal, fixed by devbook:** Write .devbook/architecture/c4/generated/containers.dsl from this repository's runtime source — one container per element, reopened under its hand-written system with !element, and one relationship per reference between two of them — or say the level was skipped and why; and report every resource with no mapping and every container with no description, inventing neither.

Read `.agents/skills/c4-containers.md` and follow it. It is this repository's own procedure; where it
and the goal above disagree, the procedure is what needs fixing.
