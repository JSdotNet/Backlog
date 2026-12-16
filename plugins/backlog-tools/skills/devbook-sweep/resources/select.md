---
name: devbook-sweep-select
description: The commands devbook-sweep runs to list the sync groups, take their directions from Backlog, and drop the ones in flight.
---

# Select the groups

`<run>` is a folder in the run's worktree outside the repository's tracked files; `<this skill>` is
the skill folder, one level up from this file.

1. List the groups with no direction — `units.mjs` groups, Backlog decides the direction:

   ```bash
   node .devbook/_tools/devbook-meta/units.mjs --groups --json [--max-group-chapters <n>] > <run>/groups.json
   node <this skill>/assets/select-groups.mjs --unit-ids <run>/groups.json
   ```

2. Call `list_sync_directions` with `repository` and `units`, the ids the second command printed,
   save the answer as `<run>/directions.json`, then select:

   ```bash
   node <this skill>/assets/select-groups.mjs --direction <direction> \
     --groups <run>/groups.json --directions <run>/directions.json
   ```

   Every unit then carries the map's `sync`, `syncFrom` and `syncLevel`, and each group its
   rolled-up direction. `setAside` and `orphans` go straight to the brief.
3. Gather the open-work surface — `gh pr list --state open --json number,title,headRefName,files`
   and `gh issue list --label devbook-drift --state open --json number,title,labels,url` — and
   drop each group in flight or off limits as a *skipped* row:
   - an open pull request under `schedule/devbook-pull-sweep/` or `schedule/devbook-push-sweep/`
     touching its chapters (the code side is the verify step's conflict scan);
   - its drift issue, titled `[Devbook drift] <group id>`, labelled `in-progress` or `sync-failed`;
   - an open change under `openspec/changes/` (never `archive/`) whose delta names one of its
     chapters.
