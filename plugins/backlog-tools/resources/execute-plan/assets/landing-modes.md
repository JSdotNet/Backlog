# Landing modes

How `execute-plan` lands each entry. One choice, taken from the request when the run starts —
*branch* unless it says *stacked* or the integration branch is **Retired** — and nobody present while it
runs. `<slug>` is the plan tag without its `+`; every branch below uses it, never the tag.

## Names

| Thing | Name |
| --- | --- |
| Entry branch, `<entry-branch>` | `entryBranch` below, `<id>` the entry's Backlog id |
| Integration branch (branch mode), `<integration>` | `integrationBranch` below |
| A stack parent's branch, `<parent-branch>` | That entry's `<entry-branch>` |
| Entry worktree | The entry session's own, made by the host when `start_session` starts it |
| App worktree (**Manual entries**) | A short root the orchestrator picks, `<drive>:/<slug-initials>/<first 8 of id>`, confirmed absent — long paths break the MAUI heads and test executables |

## Repository conventions

The keys, their defaults, the placeholders and the ticket rule are `backlog-tools/resources/repository-conventions.md`;
read them once at the start of the run. This run adds:

- **Resume reads what exists.** A branch already in use is kept, whatever the configuration says
  now. An entry's branch is the first found: the `headRefName` of a pull request on the
  configured name; on the old default `<slug>/<id>`; a pull request from
  `gh pr list --state all --search "<id>" --json number,headRefName` whose head holds the id; a
  remote or local branch of either name. None → the configured name. The integration branch is
  the configured name when it exists, else `plan/<slug>` when that exists, else the configured
  name. A name also counts as existing when a merged pull request into `<base>` has it as its head,
  so a deleted branch is still found. Report any old name kept.
- **Build check (branch mode).** At the start of the run, warn in the graph when
  `integrationBuilds` is `false`, or when it is unset and neither `.github/workflows/` nor an
  `azure-pipelines*.yml` shows a pull request trigger with no branch filter or with a filter
  matching `<integration>`. Say entries would merge with no build, and name the key. A warning
  only; the run goes on, and the closing pull request's body repeats it.

Before the first dispatch, `git ls-remote --heads origin`, checking every name this run will
create: an existing branch equal to a leading path of the name blocks it (`<slug>` blocks
`<slug>/<id>`), as does a name that is itself a leading path of an existing branch; a plan tagged
`+plan` collides this way with the default `plan/<slug>`. Stop and say so, unless the branch is
the one Resume above kept. A `<entry-branch>` that `ls-remote` or
`git branch --list <entry-branch>` finds is that entry's earlier work, and its brief switches
without `-c`. When `git worktree list --porcelain` shows a worktree on it, an earlier entry
session holds it — resume that session rather than start a new one, finding it as the
`list_sessions` row whose `branch` is `<entry-branch>`, else whose `cwd` is that worktree. None
found — an earlier run's fallback sub-agent, gone with that run — and the worktree is clean with
its branch pushed → `git worktree remove` it and start the entry again; otherwise report the
entry waiting on the person.

An entry's later passes on its own pull request — `delivery:update-pr-branch`,
`delivery:fix-pr-checks` — are messages to its own session, per **Talking to an entry session** in
`item-brief.md`. Refresh and Restack run git in an entry's worktree, its session's `cwd`, and only while that session is idle — it
has returned its line and has had no message since.

## Landing

| Mode | Entry branch cut from | Entry pull request targets | Who merges it | A dependent starts when |
| --- | --- | --- | --- | --- |
| **Branch** | `origin/<integration>` | `<integration>` | This skill | Every `after:` has merged into `<integration>` |
| **Stacked** | `origin/<parent-branch>`, else `origin/<base>` | That parent's branch, else `<base>` | The person, bottom-up, except per **Leaving draft** | Every `after:` has merged, or has an open pull request and the rule below holds |

There is no mode that lands each entry straight on `<base>`: that merge is the person's
approval, and nobody is present to give it, so only the first frontier would ever run. The one
exception is an entry a project manager approved, per **Leaving draft**.

**A repository may auto-merge every non-draft pull request** (the Backlog repository does,
`.github/workflows/auto-merge.yml`). Into `<base>` that means on green required checks; into
`<integration>` or a stack parent, with no required checks, the moment it leaves draft. Hence
every entry pull request opens as a **draft**, and leaves draft only when this skill says so
below. Whether pull requests into `<integration>` get a build is the repository's:
**Build check** above. Into a stack parent, assume none until restacked onto `<base>`.

**Every check watch runs in the foreground**, on the turn that needs it: one
`gh pr checks <n> --watch` call after another, each under the shell's 10-minute limit, until it
ends. A watch in the background wakes this session on a turn the host lets start no session, so
the dependents it unblocks would wait on the person.

### Retired

`<integration>` is *retired* once a pull request from it into `<base>` has merged, whether or not the
branch still exists or another one is open:
`gh pr list --head <integration> --base <base> --state merged --json number,headRefOid,mergeCommit`.
A lookup that fails stops the run. Check when the graph is built, at Resume,
right before each dispatch, and right before each merge into `<integration>`, after its check watch.

- **The run is stacked from then on**, whatever the request said. Never create `<integration>`, cut
  from it, or merge an entry into it. Another repository of the plan keeps its own landing.
- **On `<base>`.** After `git fetch origin`, an entry merged into `<integration>` is on `<base>` when
  its merge commit is an ancestor of `origin/<base>` or of a merged closing pull request's
  `headRefOid` (missing → `git fetch origin refs/pull/<n>/head`). In the second
  case, use that closing pull request's merge commit where **Stacked** tests the entry's: a squash
  leaves no other.
- **Leftover work** was merged into the branch after its closing pull request:
  `git rev-list --no-merges origin/<integration> --not origin/<base> <every such headRefOid>` lists it.
  It gets a closing pull request of its own, per **Branch** and **Upkeep**, listing only the entries
  not on `<base>`. Those entries are never run again, and their dependents wait until it merges. When
  the branch is gone, test each merged entry per **On `<base>`** instead: Stop lists those not on it
  as waiting on the person.
- **An unmerged entry cut from `<integration>`** moves to `<base>` once, and stays a draft for the person.
  - At once, even while its session works: `gh pr ready <n> --undo` if it has left draft. With no
    pull request yet, message its session: target `<base>`, keep the `Landed by its caller:` line, and
    stay a draft whatever a gate answered.
  - Move it once its session is idle and its pull request open, but not while an `after:` of it is
    leftover work not yet on `<base>`. In its worktree, or one added for this, after `git fetch origin`:
    1. `git branch --show-current` must be `<entry-branch>`, and HEAD must equal `origin/<entry-branch>`.
    2. The fork point is its merge base with `origin/<integration>`, or with the latest `headRefOid`
       when the branch is gone. `git rev-list --ignore-missing --no-merges HEAD --not <fork point>` must
       list the same commits with `origin/<base>` and the `mergeCommit` of every pull request merged
       into `<integration>` added
       (`gh pr list --base <integration> --state merged --limit 200 --json mergeCommit`). Any other
       commit is someone else's.
    3. `git rebase --onto origin/<base> <fork point>`,
       `git push --force-with-lease origin <entry-branch>`,
       `git config branch.<entry-branch>.gh-merge-base <base>`.

    A failed check or a conflict → `git rebase --abort` if one is open, `set_blocked`, naming the
    commits or files, and nothing is pushed.
  - Then `gh pr edit <n> --base <base>`. In its body the `Landed by its caller:` line goes, and
    `Carried for a person:` becomes the first line, `Held for a person:`, naming the Personal
    Validation when it said `none`. Restack its children, per **Restack**.
  - It has moved when its pull request targets `<base>` and has no `Landed by its caller:` line: never
    move it again.
  - An entry branch with neither a pull request nor a session is neither moved nor started: Stop
    lists it as waiting on the person until the branch is deleted.

### Branch

- Create `<integration>` only when `ls-remote` finds none and it is not retired:
  `git push origin origin/<base>:refs/heads/<integration>`. An existing one is resumed; never
  force it. Suits a graph with diamonds.
- **Merge an entry** once its session has returned `pr <url>` and its checks are green: `gh pr checks <n> --watch`, in the foreground. No check
  reported yet is not red: retry for 10 minutes before reading it as failed. Then
  check **Retired** again, then `gh pr ready <n>`; the workflow merges it, and `gh pr merge <n>`
  with the method
  `gh repo view --json mergeCommitAllowed,squashMergeAllowed` allows covers a slow workflow —
  "already merged" is success. Not mergeable → one `delivery:update-pr-branch` pass, then
  block.
- **The closing pull request** `<integration>` → `<base>` opens at Stop whenever `<integration>`
  is ahead of `<base>` — once retired, only when it holds leftover work — even with entries still
  blocked or waiting: its body lists them. One
  already open (`gh pr list --head <integration> --base <base> --state open`) gets its body
  updated instead.
- **It carries what no person has accepted.** Its body has a **For you to accept** section, rebuilt
  at every open and update from the entries' own pull requests,
  `gh pr list --base <integration> --state merged --limit 200 --json number,url,body`:
  - every `Carried for a person:` line but `none`, and every criterion under a `Held for a person:`
    line, with a link to its pull request;
  - every entry whose Personal Validation was skipped or is pending, by link;
  - every review finding an entry's body leaves open, with its link;
  - every fix **Upkeep** pushed, by commit, with what it changed: no entry's pull request holds it, so
    carry these over from the body this one replaces;
  - every entry whose body has neither a decision nor such a line, as *not stated*: never drop one.

  Merging the closing pull request accepts them, and the section says so. The body's first line is
  `Held for a person: marking this ready accepts everything under "For you to accept".` No agent
  ever marks it ready or merges it. Before merging a further entry into `<integration>`, turn a
  closing pull request already marked ready back into a draft (`gh pr ready <n> --undo`), rebuild
  the section after the merge, and say so.
- **How it opens.** Through the repository's own pull-request rules, titled by `prTitle` with the plan's
  ticket, as a draft. An entry
  is Done once merged into `<integration>`; the sign-off below is what waits on `<base>`.
- **The sign-off carries it.** Merging the closing pull request is the plan's sign-off, so the
  `sign-off-plan` entry is where the task list shows it. Once its pull request is open or
  found open, `read_item` the sign-off: unless its notes already carry the pull request's URL,
  `link_change` it there and `comment` the URL with one line — merge it to sign the plan off,
  after reading the review. `link_change` is not idempotent and `read_item` does not show
  links, so that comment is the record that the link exists. One per repository the plan
  touched. Resume moves the sign-off to Done, per **Resume** in `plan-checks.md`. A plan
  without a sign-off entry (a feature-level plan) links nothing.

### Upkeep

Keeping `<integration>` level with `<base>`, resolving its conflicts and making the closing pull
request's checks pass is this session's own work, also when the person asks for it: never an
entry session, a sub-agent, a new plan entry or a pull request into `<integration>`. An open
entry that asks for nothing else is never *ready*: it is done here too, and is Done once its
result is pushed.

- **When.** The closing pull request is behind `<base>`, in conflict with it or settled red: at
  Resume, on any wake with no entry running, after opening it at Stop, or when the person asks.
  Go back over it once per Stop, never on a timer.
- **Where.** Never in the main checkout. A linked worktree already on `<integration>` is used when
  it is clean and no session works in it; one that is not stops the upkeep, listed at Stop, never
  forced past. With none, `git switch <integration>` in this session's own worktree, or, when this
  session runs in the main checkout, add a worktree on it. Do this as soon as the closing pull
  request is open, level or not, and stay on it: the branch checked out here is how a dispatcher
  sees this session keeps the pull request level. First `git pull --ff-only origin <integration>`.
- **How.** Behind or in conflict: `delivery:update-pr-branch`, always by merge. Red checks:
  `delivery:fix-pr-checks`. Where the repository's instructions send a change through its delivery
  gate, run that flow in this session for a check's fix; the closing pull request stands in for
  the one it would open, and the flow's gate parks on it as `pending`, per **Gates**, never waited
  on. A closing pull request already out of draft goes back to draft (`gh pr ready --undo`) before
  such a fix is pushed, unless the person asked for that fix. Validate, then
  `git push origin <integration>`, never forced; this rule is the confirmation either skill asks for.
  Then list the fix under **For you to accept**.
- **Not solved here.** A conflict that needs a decision, a refused push, or checks still red after
  `delivery:fix-pr-checks` gives up: Stop lists it as waiting on the person, with the reason.

### Stacked

Suits a chain.

- **Parent.** An entry's stack parent is its `after:` latest in plan order that is not merged.
  Every other `after:` must be reachable from the parent's branch
  (`git merge-base --is-ancestor <its merge or head commit> origin/<parent-branch>`). A
  merged one that is not yet reachable is made so by refreshing the parent first. Otherwise
  the entry waits, and Stop names it.
- **Record the cut.** The first line of every stacked pull request's body is
  `Stacked on <parent-branch>@<sha>`, the parent head it was cut from, and the second
  `Do not mark ready until the base is <base>; re-run execute-plan after merging the parent.`
  A resumed run reads the first, because a merged parent's branch is deleted.
- **Refresh** a parent still open that has to pick up `<base>`: in its worktree
  `git rebase origin/<base>`, `git push --force-with-lease origin <entry-branch>`, then restack its
  children as below.
- **Restack** when a parent merges into `<base>` or is refreshed, before anything else,
  transitively up the chain, parent before child. For each child, in its worktree:
  `git rebase --onto <new parent tip> <sha from its Stacked on line>`,
  `git push --force-with-lease origin <entry-branch>`, update the `Stacked on` line, and `gh pr edit <child> --base
  <new target>` — a no-op when GitHub has already retargeted it. A conflict → `set_blocked`
  on the child with the files, and the chain above it waits.
- **Leaving draft.** A stacked pull request leaves draft only once its base is `<base>`, and the
  person takes it out. One cut from `<base>` whose Personal Validation a project manager approved
  leaves draft by its own session, and a repository that auto-merges may then merge it (local
  ADR 0094 §17). One restacked onto `<base>` stays the person's: the approval judged an earlier head.

## Gates

A Personal Validation the sequencer skips is no gate: the entry runs its flow to the end, with or
without a project manager, unless its ready check parks it as blocked. Everything below is about a gate that applies.

Where no project manager answers — always in Claude Desktop's `execute-plan`, and in herdr's with
none checked in for the entry's repository — nobody answers a gate, so the entry *parks* at its
first one with `approval: pending`, never self-approved, and lands as a draft pull request whose
body is the review handoff — the draft stands in for every gate, as the delivery engine's own
`draft-pr-contract.md` has it. Personal Validation moves onto the drafts.

- **Branch**: entries merge into `<integration>` per above; the closing draft is the person's one
  gate. A repository whose `.devbook/factory.json` limits Personal Validation to the default branch
  skips it for an entry, which then runs its flow to the end instead of parking. It lands the same
  way, still a draft until **Merge an entry** takes it out, project manager or not.
- **Stacked**: nothing merges; dependents stack on open drafts, so the chain runs end to end.
  The person validates and merges bottom-up; invoking this skill again restacks. An entry cut from a
  parent's branch skips a Personal Validation limited to the default branch, so its draft is held
  for the person, and a restack onto `<base>` keeps it held.
- **A failure stops only its dependents.** An entry that returns `blocked`, or whose checks are
  red after one `delivery:fix-pr-checks` pass, gets
  `set_blocked` with the reason and a `comment`; nothing outside its downstream waits on it. A
  resumed run re-checks every blocked entry and clears the block when the cause is gone.

**With a project manager checked in** (local ADR 0094 §17; `backlog-herdr`'s `execute-plan` only,
read at each dispatch — Claude Desktop's parks every entry as above). An entry of a repository
whose project manager is checked in when it starts gets the brief's step 3 from **Gates with a
project manager** in `item-brief.md`: at each gate it calls `wait_gate` and waits, instead of
parking. Backlog holds Personal Validation for that project manager first; it approves inside the
work the person queued, or passes the gate to the person. Any other gate is the person's. The session waits on whichever answers. Once
the gate is decided the session carries on through its flow and returns `pr <url>` like any other
entry, so it lands as above — merged into `<integration>` in branch mode, stacked on in stacked
mode — and its dependents start as soon as it has. A `decline` returns `blocked` and stops only
its dependents. A gate may reach the person directly — the project manager's heartbeat is local,
and Backlog holds a gate only for one it saw check in — and an entry whose project manager stops
while it waits keeps waiting, its `wait_gate` relayed to Backlog whatever the heartbeat: either way the gate reaches the person as ADR 0094 §8 routes it, in
`list_needs_you` and the bell, and `hc wait` reads the child as working, not blocked, until it
is answered. A run Backlog holds no gate for parks as above. The closing draft is still the
person's gate in branch mode, and in stacked mode the person still merges bottom-up what
**Leaving draft** does not let the project manager's approval land.

## Manual entries

At Stop — and at every Stop a resumed run reaches — the run starts the application for the
person's next manual entry, so there is something to validate against. This is setup.
None qualifying → nothing starts.

- **Which.** The `task` and `test` entries that are not done and whose `after:` edges have
  all landed: every `test`, and a `task` whose `after:` chain includes a `prompt` — the
  sign-off shape. A `task` that waits only on tasks or decisions needs no app; Stop lists it
  as before. All that qualify at one Stop share one app, keyed by the first in plan order.
- **Where.** One worktree, its path per **Names** with that first entry's id, detached at the
  branch holding the landed work — `git worktree add --detach <path> origin/<branch>`,
  detached because an entry worktree or this checkout may hold the branch: `<integration>` in
  branch mode or while an `after:` is leftover work (**Retired**); otherwise, in stacked mode,
  `<base>` once every `after:` is on it, else `<entry-branch>` of the latest `after:` prompt in plan
  order, whose branch carries the others. The path is confirmed absent unless an earlier Stop left it
  for this app.
- **Start** it there with the repository's `run` skill and leave it running. An app an
  earlier Stop left is reused; when its branch has moved since, stop it,
  `git fetch origin <branch>`, `git checkout --detach origin/<branch>`, and start it again.
- **Hand over** a review shaped like Personal Validation: each qualifying entry's
  `<n> - <Title>` with its `- [ ]` checks; the app's URLs as the run reported them, never
  hard-coded; the "What could not be proved" sections of the landed entries' pull request
  bodies; in branch mode or with leftover work, the closing pull request's link. The app stays up, and
  the end-of-run push notification carries the app's URL and that link.
- **Tear down.** Once every entry sharing the app is Done, a resumed run stops it the way
  `run` says, scoped to that worktree's own `--apphost` path, `git worktree remove`s it, and
  the next Stop picks the next entry.
