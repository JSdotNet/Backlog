# Repositories

```meta
type: features
```

> Features and sub-features this bounded context supports, described in
> business/ubiquitous language rather than implementation terms.

## Repository registration

```meta
type: feature
```

Register the repositories the product works with:

- record each one's metadata: name, clone path, language, team, GitHub URL and type;
- register a repository with a local clone, or remote-only;
- discover repositories automatically from configured folders;
- track when each was last scanned.

### Repository registry configuration

```meta
type: sub-feature
related: [.devbook/domain/work/features.task.md#multi-repo-targeting, .devbook/domain/devbook/features.md#repository-devbook-areas]
```

Maintain the [registry](domain.md#repository-registry) of repositories the app acts on. Each registered repository carries a short [alias](domain.md#repository-alias), its owner and name, and an optional local clone directory. The alias is the name the rest of the product uses: a task files itself against a repository by naming that alias.

The working set is read as one list, under a sentence counting the repositories and how many carry a devbook. A row per repository names:

- its alias, with its colour beside it;
- where it is cloned on this machine;
- where its devbook was found, or that it has none;
- the account it is worked as.


Everything decided about one repository is edited under its own row, one at a time. A repository just registered opens there, ready to be set up. An [archived](#archiving-a-repository) repository keeps its row, marked Archived.

### Following a repository rename

```meta
type: sub-feature
related: [.devbook/domain/repositories/domain.md#repository, .devbook/domain/repositories/domain.md#repository-alias, .devbook/domain/work/features.task.md#multi-repo-targeting, .devbook/domain/inbox/features.md#per-item-triage-actions, .devbook/arc42/adr/0060-a-renamed-repository-takes-its-new-name-as-its-alias-and-its-data-follows.md]
```

A registered repository is identified by its owner and name, and every entry and inbox item filed against it records that coordinate too. Without a rename, a change of name on GitHub would read as a second repository. Everything filed against the old name would then point at a coordinate nobody is configured for.

Seven edits to the registry look alike and do different things:

| Edit | How it is made | What follows it | What is kept |
|---|---|---|---|
| Rename | A new owner and name, given on the repository itself | Every entry and inbox item naming the old repository; a relabel too, when the alias is still the old name | Its settings under the new name, and a [Rename Record](domain.md#rename-record) of the old one |
| Merge | A rename to a name another registered repository already has | Everything filed against the old name or keyed by its alias, to the other repository | The other repository's settings and data; the renamed one goes |
| Removal | Removing the repository from the list | Nothing | A [Removal Record](domain.md#removal-record); entries keep the removed name and show no repository |
| Archive | Choosing Archive on the repository's row ([Archiving a repository](#archiving-a-repository)) | Nothing is re-pointed; the panes stop reading the repository as active work | Everything: the identity, the settings, the tasks filed against it, and its devbook |
| Unarchive | Choosing Unarchive on the archived row | Nothing; the repository is active work again | Everything, as it was when it was archived |
| Relabel | Changing the alias alone | Everything keyed by the old alias | Everything, and an [alias move](domain.md#repository-alias) |
| Alias swap | Swapping two aliases between two repositories | Two relabels, made together | Each repository's own settings and data |

- **Rename:** An entry's links to issues it created there follow it too. The settings kept are the clone directory, colour, account and devbook folder settings.
- **Relabel:** The roadmap bands and scopes, the pace, devbook states and remarks, and the last place each device showed move to the new alias. Text a person wrote, such as a Brain link or a plan's repository list, keeps the old alias and still resolves.

A rename relabels only a repository whose alias is still its old name, the alias it took when it was registered without one. The new alias is the new name, or the `owner-name` form when another repository holds that name. An alias the person chose stays. A rename made before this rule relabels once, at the next start. Local ADR 0060 records how the data follows on every device.

A rename is asked for on the repository itself and never inferred from the list, which cannot tell a rename from a replacement. For a repository registered without an alias, whose alias is its name, the two edits are the same edit. So a change of owner or name made in the list is a removed repository beside a new one. The list says so and points at the rename, the edit that keeps things.

An inbox item's record of where it was routed is left as written, because it records a decision already taken. The repository list reports what happened and how many entries and inbox items followed. A new name that is not a repository coordinate, or is the name the repository already has, is refused.

A merge is how a [placeholder](domain.md#repository-registry) is folded into the real repository it meant. The list says it merged rather than renamed, on the card of the repository that was kept.

The list and the entries reach another workspace of the same person by different routes and in no fixed order:

```mermaid
sequenceDiagram
    participant A as Workspace A
    participant Folder as Workspace folder (registry)
    participant Feed as Sync service (entries)
    participant B as Workspace B

    A->>A: rename me/old to me/new, re-point the entries
    A->>Folder: renamed registry, with its rename record
    A->>Feed: re-pointed entries
    Folder->>B: renamed registry arrives first
    B->>B: an entry still names me/old
    B->>B: the record resolves me/old to me/new
    B->>B: next start: re-point the entry itself
    Feed->>B: re-pointed entries arrive, already followed
```

An entry that still names the old repository must therefore not read as naming a repository nobody has. The [Rename Record](domain.md#rename-record) says how long the memory lasts and how a name given up twice is followed. A removal is remembered for the same reason, in a [Removal Record](domain.md#removal-record).

### Archiving a repository

```meta
type: sub-feature
related: [.devbook/domain/repositories/requirements.md#archiving-a-repository, .devbook/domain/repositories/domain.md#archived-repository, .devbook/arc42/adr/0029-an-archived-repository-stays-in-the-registry.md]
```

Quiet a repository that is no longer worked on, without forgetting it. An [archived repository](domain.md#archived-repository) stays in the registry with its identity, settings and the tasks filed against it. Backlog stops treating it as active work: it reads nothing from GitHub for it and leaves it out of the scope and the pickers. Unarchive brings all of it back.

Removal is the other way to quiet a repository, and it forgets:

| | Removal | Archive |
|---|---|---|
| Reversible | No | Yes, by Unarchive |
| Identity and settings | Gone, with a [Removal Record](domain.md#removal-record) of the name | Kept |
| Tasks filed against it | Keep the name and show no repository | Keep the repository and show it |
| Devbook | Unavailable | Readable, and read-only |
| GitHub reads | None | None |

A person [archives a repository from its row](requirements.md#requirement-archive-and-unarchive-are-offered-on-the-repositorys-row); [nothing archives one on its own](requirements.md#requirement-archiving-is-suggested-and-never-inferred). Archiving [asks what becomes of its open tasks](requirements.md#requirement-archiving-offers-to-move-or-drop-the-open-tasks).

[Its requirements](requirements.md#archiving-a-repository) say what each pane does with an archived repository. [Its invariants](domain.invariants.md#repository-registry) hold the registry's rules, such as the last active repository staying active. Local ADR 0029 records why the repository stays in the registry rather than being removed.

### Repository identity colour

```meta
type: sub-feature
related: [.devbook/design/color-scheme.md#band-identity-tokens, .devbook/domain/work/features.plan.md#telling-one-project-from-another-at-a-glance]
```

Give each registered repository one colour, so a workspace holding several can be read one project at a time. The colour belongs to the repository, not to any screen showing it, so the same project is the same colour:

- on the repository filter;
- on a plan;
- on a task filed against it and the agent sessions under that task;
- on a session's row in the Sessions area.

A screen that decided its own colour would be a second answer to which project is which.

The registry records *which* of the colours the design system sanctions, never a colour of its own; inventing one is a design decision. A repository nobody has chosen for is placed automatically by its position in the registry. The placement steps over the colours already claimed, so it never lands on one a neighbour was deliberately given. Past the end of the set the placement wraps, and two repositories may share a colour. That is acceptable, because the alias, not the colour, is the identifier, and it is written wherever the colour is shown.

The choice can be given back, which returns the repository to its automatic placement rather than leaving it colourless.

### Repository devbook folder settings

```meta
type: sub-feature
related: [.devbook/domain/devbook/features.md#repository-devbook-areas, .devbook/domain/devbook/features.md#review-folders, .devbook/domain/devbook/requirements.md#repository-devbook-areas, .devbook/arc42/adr/0077-review-folders-are-read-only-areas-beside-the-devbook-sections.md, .devbook/domain/repositories/requirements.md#evidence-source]
```

Decide, per repository, which devbook folders the product may read and where they live. Each folder can be switched off, and most can point at a non-standard location. A folder is readable when it is switched on and its location exists in the source the devbook is read from: the local clone, or a branch read from GitHub when there is no clone (local ADR 0008). Otherwise the product explains which condition is missing rather than silently showing nothing.

In a **Review folders** block after these sections, the person lists the repository's [review folders](../devbook/domain.md#review-folder), one row and status line each. A review folder is read for review and is not part of the repository's devbook. The sections stay on this device, because a section may point at an absolute path. The review folders follow the repository to every device, because each is a path inside the repository and means the same everywhere (local ADR 0021). A review folder is refused when it leaves the repository, is the repository itself, or lies inside the devbook or the backlog folder.

An **Evidence source** block names where the repository publishes its test runs and screenshots: a branch, `evidence/main` unless the person names another, and optionally the folder inside it the runs are read under. The Devbook viewer's journey runs and proof marks and the Sessions pane's stage screenshots read from it. That branch and folder are the default branch's: a pull request's Evidence chip reads its feature branch's own `evidence/<branch-slug>` branch, as `publish-evidence` writes it. An empty branch turns the source off for every branch, and those viewers read only the runs committed beside the chapters. Like the review folders, the source follows the repository to every device. [The requirements](requirements.md#evidence-source) say what is saved and what is refused.

## Package and dependency tracking

```meta
type: feature
depends-on: [.devbook/domain/repositories/features.md#repository-registration]
```

Keep track of each repository's dependencies:

- scan dependency files and parse package versions and constraints;
- track transitive dependencies;
- detect outdated packages against their registries, including custom feeds;
- alert on critical or security patches.

## Technology stack inventory

```meta
type: feature
depends-on: [.devbook/domain/repositories/features.md#repository-registration]
related: [.devbook/domain/repositories/features.md#portfolio-technology-adoption]
```

Detect for each repository:

- primary languages;
- framework versions;
- build tools;
- runtimes;
- use of Docker, Kubernetes and the cloud.

A person can also tag a repository with technologies of their own.

## GitHub integration

```meta
type: feature
```

Read each repository's GitHub side:

- metadata: stars, forks, last commit, branch protection;
- open issues and pull requests, and their age;
- whether the repository looks unmaintained;
- the status of its GitHub Actions CI/CD runs.

GitHub keeps an `archived` mark of its own on a repository, and an archived GitHub repository stays readable. Backlog never copies that mark into the registry; it [suggests archiving](requirements.md#requirement-archiving-is-suggested-and-never-inferred) the repository instead.

The open pull requests counted here for health are those whose [status](#pull-request-status) and [readiness](#pull-request-readiness) this context publishes. Health counts them per repository; readiness says what each is waiting on.

### GitHub access resolution

```meta
type: sub-feature
related: [.devbook/domain/work/features.task.md#projection]
```

Reach GitHub through whichever credential the machine already has. A signed-in GitHub CLI is preferred, so no credential has to be stored in the product. A per-repository personal access token is the fallback for machines without it. Access can be checked on demand, and the check says in plain language which route is in use and whether it works. Tokens are kept outside the backlog folder, so the backlog stays safe to sync or commit.

## Pull request status

```meta
type: feature
related: [.devbook/domain/repositories/requirements.md#pull-request-status, .devbook/domain/repositories/features.md#pull-request-readiness, .devbook/domain/work/features.goals.md#pull-request-status, .devbook/design/color-scheme.md, .devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md]
```

See whether a pull request can merge without opening it. Repositories publishes one [pull request status](domain.md#pull-request-status) for each pull request it reads, and every screen that shows a pull request draws from it:

- each row of the [pull requests pane](#pull-request-readiness);
- each pull request row of a goal in the [Goals view](../work/features.goals.md#pull-request-status);
- each open pull request card among a task's linked work in its side panel.


Each carries the pull request's number, two marks and, when [the pull request asks for your review](requirements.md#requirement-a-pull-request-asking-for-your-review-says-so), a "your review" label after them:

- **checks**: [passed over total](requirements.md#requirement-a-pull-request-row-shows-its-checks-as-passed-over-total), such as `14/14`;
- **approvals**: [approvals over required](requirements.md#requirement-a-pull-request-row-shows-approvals-over-required), such as `1/2`. A base branch whose rules GitHub will not show has no required total either.

The marks are [named for screen readers only](requirements.md#requirement-checks-and-approvals-are-named-for-screen-readers-only), so the row stays short. A merged pull request reads "merged" instead of both marks. Checks that have not run draw no checks mark. With no required total, the approvals read as the number received alone.

"your review" is muted, so the words carry it, and a screen reader hears "your review is requested".

The pull requests pane reads each base branch's rules once, beside its list, and keeps the answer for ten minutes. Its rows therefore carry the required total too. A branch whose rules cannot be read leaves its rows' approvals as the number received, with no verdict either way.

A task's linked pull request card draws the marks while the pull request is open. A pull request the open list did not hold may be merged or closed, or in a repository no longer configured. It draws its state alone, as the task list recorded it; only a row of the open list carries the marks.

The status itself carries more than the marks, and local ADR 0042 lists what ([§2](../../arc42/adr/0042-repository-management-owns-pull-request-state.md#2-one-published-contract-for-status-and-verdict)). Every screen reads it through one contract, `IPullRequests`, and one cache in this context's module. A pull request one screen read within the minute is not read again for another.

## Pull request readiness

```meta
type: feature
feature-flag: .devbook/domain/repositories/context.md#pull-requests
related: [.devbook/domain/repositories/features.md#pull-request-status, .devbook/domain/sessions/features.md#the-detail-of-one-session, .devbook/domain/sessions/features.md#the-work-a-run-is-linked-to, .devbook/arc42/adr/0020-external-items-arrive-as-linked-tasks.md, .devbook/domain/repositories/requirements.md#archiving-a-repository, .devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestVerdictTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestLabelFilterTests, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientHeadChecksTests, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubIntegrationPullRequestListTests]
```

The pull requests pane is where a reader follows each open pull request of the registered repositories to the point where it merges. Sessions and delivery runs produce many of them, and a person opens others by hand; the pane lists both. It is this context's screen (local [ADR 0042](../../arc42/adr/0042-repository-management-owns-pull-request-state.md#6-the-pull-requests-pane-and-the-session-card-read-the-contract)). The pane's rules live in this context's `.Abstractions` project: the verdict, the stacks, which merge a pull request is offered, and the label filter. Its markup, status lines and subjects stay in the desktop shell, `Backlog.Desktop.UI`, and read that contract.

The pane has two views, Open and Recently merged. A Mine / Everyone's choice narrows the rows: Mine is the reader's own pull requests and those related to one of their tasks. Refresh re-reads the list.

A repository's label filter, set in Settings, lets through only the pull requests carrying one of its labels. A pinned pull request ignores every filter. It sits in a Pinned group at the top of the list until it is unpinned, even after it merges or closes.

The pane is a triage list beside a detail panel. Lane tiles say how many pull requests need what, and the list below them is grouped by lane. The pull request the reader picks is laid out in full beside the list. Where the pane is narrow, the panel moves under the list. Each row says one thing: the verdict on whether it is ready, and if not, what it is waiting on. A reader scanning twenty pull requests need not open each to learn which needs them.

A row shows:

- the repository's [identity edge](../../design/color-scheme.md#the-identity-edge);
- the number, the verdict chip and the title;
- the head branch and how long ago it was updated;
- its [pull request status](#pull-request-status) marks: checks as passed over total once any ran, and the approvals it has.

A pull request stacked on another is indented and says which one it waits on, so the reader merges that one first. A pinned one keeps both in the Pinned group, so a pin never hides what has to merge first.

The pane has no storybook page, because the storybook references only `Backlog.UI.Components` and the pane lives in `Backlog.Desktop.UI`, which it cannot render. The bUnit tests named above prove its states.

### Lanes that filter the list

```meta
type: sub-feature
related: [.devbook/domain/repositories/features.md#one-verdict-per-pull-request]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests]
```

Four lane tiles sit under the header: Needs you, Ready to merge, Waiting and Drafts. Each shows how many pull requests are in its lane, and a line under the count says what put them there, such as "conflicts · failing checks". Pressing a tile narrows the list to that lane, and pressing it again lets the lane go. One lane is pressed at a time.

The counts are taken over the rows the other filters leave, so a tile never promises a pull request the list will not show. A pinned pull request still shows under a pressed lane, as it ignores every other filter. Recently merged has no tiles, because a merged pull request is in no lane.

The Mine / Everyone's choice stays, because it answers a different question. Mine says whose pull requests to look at, a lane which of them to look at first. The two combine, so Mine and Needs you is the reader's own work that is waiting on them.

### One verdict per pull request

```meta
type: sub-feature
tests: [unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestVerdictTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestStacksTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestMergesTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.SessionPullRequestStatusesTests]
```

Each pull request that is still open gets exactly one readiness verdict. Where several
apply, the first in this table wins:

| Precedence | Verdict | Lane | Tone | Act | Second act |
| --- | --- | --- | --- | --- | --- |
| 1 | Conflicts | Needs you | fault | Open on GitHub | — |
| 2 | Failing checks | Needs you | fault | Re-run failed, when a failed check is a GitHub Actions run; else Open on GitHub | Open on GitHub, after Re-run failed |
| 3 | Changes requested | Needs you | fault | Open review on GitHub | — |
| 4 | Behind | Needs you | alert | Update branch | Merge when ready |
| 5 | Draft | Drafts | quiet | Ready for review | — |
| 6 | Checks running | Waiting | live | Merge when ready | — |
| 7 | Review required | Waiting | live | Merge when ready | — |
| 8 | Ready | Ready to merge | settled | Merge | Update branch, when the branch is behind a base that does not require it |

The pane gives one verdict rather than a row of badges, because a reader acts on one thing at a time. The order puts first what blocks the most. A conflict has to be resolved before checks or review mean anything, and a failing check before a review is worth asking for. Behind is in Needs you because it waits on nobody else. The reader brings the branch up to date with the act the banner offers, and it can merge. The tones are the badge tone scale of `.devbook/design/color-scheme.md`, so the verdict chip reads like every other badge.

Each verdict carries a chip label, a headline and a one-sentence reason for the banner, and the acts above. A few rules sit beside the table:

- A failed check decides even while others still run. A reviewer who asked for changes
  counts even where the repository asks for no review.
- Ready offers Merge when ready instead of Merge when GitHub still reports the pull
  request not mergeable, because a merge now would be refused.
- A stacked pull request's reason names the pull request it waits on. It is offered no
  merge act, because merged now it would land on its parent's branch rather than where
  the stack is going. Its other acts stay.
- Behind is GitHub's own `BEHIND` state, which GitHub sets only where the repository requires an up-to-date branch. A pull request behind a base that does not require it is still Ready. Its reason says how many commits behind it is and that the repository does not require it. So it never contradicts the up to date line of the detail panel. Update branch is offered as Ready's second act.
- Whether Re-run failed is offered is read off the pull request's own checks, never told to the verdict by whoever asks.
- The session list's pull request card gives the same verdict as the pane, stack included. It places an open pull request among its repository's open pull requests and names the one it waits on.
- A merged pull request reads as Merged, in the settled tone, with no act. A pull request
  closed without merging has no verdict, since there is nothing left to get ready.

### The detail panel of a pull request

```meta
type: sub-feature
related: [.devbook/domain/sessions/features.md#the-detail-of-one-session]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientHeadChecksTests]
```

Picking a pull request opens a detail panel. The first row the list shows is picked until the reader picks another, and a pick the filters hide falls back to the first row shown. From the top, the panel holds:

- the pull request's repository, number, author, title and branches, a link to it on GitHub, and its pin;
- a banner with the verdict and the act that fits it, such as Update branch for Behind, with the verdict's second act beside it where it has one;
- a merge-readiness list of four lines: checks, review, up to date and mergeable;
- the checks, failures first, then the ones still running; six are shown and the rest are counted;
- the frames of the branch's latest published run, failures first and at most six, where its row wears the Evidence chip;
- the stack the pull request is part of, bottom first;
- the task card and the session card for the work behind it.

The banner leads with one act because the verdict already names the one thing in the way. GitHub may already hold an auto-merge that the verdict's acts do not touch; the banner then also offers to cancel it, because that undoes a request rather than making one. The mergeable line says only whether the pull request has conflicts. It does not count the conflicted files, because GitHub reports no such count and a number this product made up could not be checked. The failures come first so the reader sees the reason before the long list of passing checks.

The list already reads what the panel needs. Each check on the head commit is a check run or a commit status. It carries its name, whether it passed, failed or is still running, and, for a finished check run, how long it took. The first fifty are listed and the counts cover the rest. Where the counts report a failed check past those fifty, every check of the head commit is paged in, so no failed run is missing.

Each open pull request from the same repository also carries how many commits its base has that its branch does not. GitHub cannot compare a fork's branch from the base repository, so a pull request from a fork has no such count.

### Re-run failed

```meta
type: sub-feature
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientHeadChecksTests, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubIntegrationPullRequestListTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestVerdictTests, unit:dotnet:Backlog.Modules.Repositories.UnitTests.PullRequestCommandTests.Each_command_acts_once_reads_its_repository_again_once_and_says_what_changed]
```

```mermaid
flowchart TD
    Failed["A failed check is a GitHub Actions run"] --> Offer["Failing checks offers Re-run failed"]
    Offer --> Ask["Each workflow run behind a failed check is asked once"]
    Ask --> Jobs["Its failed jobs and the jobs that depend on them start again"]
    Ask --> Read["The pane reads that one repository again"]
    Read --> Row["The row shows the checks running instead of failed"]
```

Re-run failed covers the most common way a check goes red without anyone's code being wrong: a runner that flaked.

A workflow run is asked once however many of its jobs failed. That includes a failed run past the first fifty checks, which the list pages in when the counts say one failed there. Every run is asked even when GitHub refuses one, because the runs are independent. The refusal then says how many of the others did start again. The pane reads the repository again after every other act too.

It is offered only for GitHub Actions because that is the only kind of check this product can ask GitHub to run again. A check from another service has to be re-run there. The act sits in the detail panel's banner.

There is no act that hands a pull request off to an agent. Starting a session is something a person does in their agent, with the context they choose. A button here would start work on the reader's behalf that the pane could neither show nor stop.

## Repository health scoring

```meta
type: feature
depends-on: [.devbook/domain/repositories/features.md#package-and-dependency-tracking, .devbook/domain/repositories/features.md#github-integration]
related: []
```

**Health scoring flow**

```mermaid
flowchart TD
    Scan["Repository Scan"] --> Packages["Package freshness"]
    Scan --> GitHub["GitHub metrics"]
    Scan --> Coverage["Test coverage"]
    Scan --> Security["Security alerts"]
    Packages --> Score["HealthScore (0-100)"]
    GitHub --> Score
    Coverage --> Score
    Security --> Score
    Score --> Action["Recommendations to Tasks"]
```

Compute a health score from package freshness, the GitHub issue and pull request backlog, test coverage and security alerts. Low-health repositories surface on their own, each with actionable recommendations.

## Technology trend analysis

```meta
type: feature
related: [.devbook/domain/repositories/features.md#portfolio-technology-adoption]
```

Aggregate package versions across repositories to see platform-wide adoption. The analysis surfaces deprecated technology still in use, recommends upgrades, and tracks how new libraries and frameworks are adopted.

## Portfolio technology adoption

```meta
type: feature
depends-on: [.devbook/domain/repositories/features.md#repository-registration]
related: [.devbook/domain/devbook/features.md#technology-view, .devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md]
```

Read the technology graph of every registered repository's devbook through
Devbook's reader, read-only, the way the Brain's Lobes atlas reads it. Across the
portfolio, see:

- which repositories use each technology, and at which version;
- a technology rated differently, or pinned to another version, from one
  repository to the next;
- each repository still on a technology its own `tech/` rates `hold` or `retired`.

Each repository's ratings and versions stay in its own `tech/` folder: this
feature writes none and keeps no baseline of its own (local ADR 0073 §5). It is
planned and not built.

## Environment quick access

```meta
type: feature
related: [.devbook/domain/repositories/domain.md#environment, .devbook/domain/repositories/domain.md#environment-launch, .devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md#3-repositories]
```

Open the places a repository runs from the repository itself, without digging through portals, terminal history or documentation. They are its local harness, development, staging and production, and its cloud dashboards. Environment folded into this context, so these are a registered repository's own [environments](domain.md#environment) (local ADR 0073 §3). It is built on the repository's card in Settings → Repositories.

### A repository's environments

```meta
type: sub-feature
```

Each registered repository lists its named environments, each with its launch link. Pinned ones come first, hidden ones stay out of the list until asked for.

### The no-repository group

```meta
type: sub-feature
```

A destination no repository owns, such as a cloud portal, sits in the [no-repository group](domain.md#no-repository-group) and is launched the same way.

### Safe access hints

```meta
type: sub-feature
```

An environment shows non-secret reminders of how to reach it, such as a tenant, a VPN, a profile or the credential store. It never stores a password or token.

## Bulk operations

```meta
type: feature
depends-on: [.devbook/domain/repositories/features.md#repository-health-scoring]
related: [.devbook/domain/work/features.task.md#task-creation]
```

Act on many repositories at once:

- queue package updates;
- coordinate synchronized upgrades;
- run custom workflows through GitHub Actions;
- generate migration guides for major versions.
