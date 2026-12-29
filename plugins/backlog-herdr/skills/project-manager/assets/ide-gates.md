# Decide a gate herdr-ide holds

Read at step 3 for each gate `pm-call.mjs ide-gates <repo>` lists. herdr-ide holds these in place of
Backlog, for a repository whose sequencer it is. The person hands Personal Validation over on herdr's
Factory tab, for **every** session of the repository: queued work, fixers and sessions they started. Each
command wraps herdr-ide's own `gates.mjs`, which makes the checks and records the decision. Give each call
a shell timeout of ten minutes. One that fails → report its line and go on with the next gate.

- **`decided` set, or `route` `person`** → report it with `decided.note` or `why`, and decide nothing.
- **`kind` `personal-validation`**:
  1. `pm-call.mjs ide-facts <repo> <run>`, with `--protected <globs>`, `--gate-provider` and
     `--gate-model` for the arguments that were given. Keep its answer in a file. The Factory tab's
     protected paths hold here as well, whatever `--protected` names.
  2. `pending: true` → its checks still run, or the run is still handing over: look again next round.
  3. `judge: false` → `pm-call.mjs ide-decide <repo> <run>`, no judge, which leaves it to the person.
  4. `judge: true` → have it judged in a **fresh context** as `gates.md` says, by the file `brief`, handed
     that answer, on `gateProvider` and `gateModel`. Write its JSON answer to a file, unchanged, and run
     `pm-call.mjs ide-decide <repo> <run> @<file>`. No judge can start, or its answer is no JSON object →
     the same with no file. Never ask a second judge after one that did not approve.
  5. `decision: person` → `notify` them, `title` `<repository> · <title> · Gate`, `severity` `warning`,
     with its `reasons`.
- **`kind` `pr-checks`** → `pm-call.mjs ide-fact <repo> <run>`, which reads the checks itself.
- **`kind` `dependencies`, `no-impediment` or `in-iteration`** → `pm-call.mjs ide-fact <repo> <run>`, which
  clears it from what Backlog says of the run's entry.
  - `needs: iterations` → call `read_iterations` on the `backlog` server, write `{"iterations":<its answer>}`
    to a file and run it again with `@<file>`.
  - `needs: entries` → on the `backlog` server `read_item` each of `ids`, and find each of `items` by its
    `planItemId` in `get_plan_items` of `plan`. Write
    `{"entries":[{"id":"…","title":"…","status":"…","planId":"…","planItemId":"…"}]}` as they read, leaving
    out one that is not found, and run it again.
  - `to: person` → the run names no entry Backlog knows. `notify` them with `reasons`, as above, unless
    `already` is true.
  - Any other `cleared: false` → report its `reasons`; the next round looks again.

After a judged gate run `pm-call.mjs ide-gates <repo>` again without taking its gates: a run stops waiting
for you once your last look is too old.
