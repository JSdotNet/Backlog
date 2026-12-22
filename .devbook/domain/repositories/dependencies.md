# Repositories

```meta
type: dependencies
related: [.devbook/arc42/05-building-block-view.md, .devbook/arc42/08-crosscutting-concepts.md#published-languages, .devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Devbook](../devbook/context.md) | Customer/Supplier (Repositories = customer) | Shared database read, read-only ([Published languages](../../arc42/08-crosscutting-concepts.md#published-languages)); not built | `.devbook/domain/devbook/features.md#technology-view` | Each repository's `tech/` ratings and versions. |
| GitHub (external) | ACL | REST API | `.devbook/domain/repositories/domain.md#repository-scan` | Repository metadata, issues, pull requests, branch protection and security alerts. |
| GitHub (external), for pull request state | ACL | Infrastructure adapter ([ADR 0102](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md)) | `.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#merge-command` | Each open pull request with its checks, reviews and base branch rules, and a merge command. |
| Package registries (NuGet, npm, PyPI, etc.) | ACL | Polling | `.devbook/domain/repositories/domain.md#repository-scan` | Latest package versions. |
| [Devbook](../devbook/context.md) | Customer/Supplier (Repositories = customer) | Id-based cross-link | `.devbook/domain/devbook/context.md` | The decisions repository metadata links to. |
| [Devbook](../devbook/context.md), for a repository's devbook folder | Customer/Supplier (Repositories = customer) | Project references from `Backlog.Modules.Repositories.UI` to `Devbook.Contracts` and `Devbook.UI` ([ADR 0085 §5](../../arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects)); not built | `IDevbookFolderSource`, `DevbookSourceSelection` | The repository card's devbook part: where the folder is and which source it reads. |
| [Sync](../sync/context.md) | Published language (Sync = publisher) | Repositories' `Sync/` folder answers Sync's replication port (local [ADR 0088 §6 and §7](../../arc42/adr/0088-what-rides-the-task-feed.md), [ADR 0085 §8](../../arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#8-storage-and-adapters-sit-in-their-module)) | `IGitHubSettingsReplication` | The registry and the account identities travel between the person's desktops. `GitHubSettingsReplication` in `Backlog.Modules.Repositories.Adapters/GitHub/` forwards to the settings store. |

- **GitHub (external), for pull request state:** Each repository is read under the account it resolves to (local ADR 0102). GitHub's answer is translated into the one status and kept in one cache with the freshness rules of local [ADR 0102 §10](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#10-one-set-of-commands-and-one-cache). No GitHub shape reaches a consumer, and no module screen calls a pull request member of the GitHub adapter itself. Archived repositories are skipped here, once, for every reader. The GitHub pull request adapter (local [ADR 0102](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md)) answers this context's `IPullRequestSource`, and `GitHubRegisteredRepositories` its `IRegisteredRepositories`.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | Customer/Supplier (Repositories = supplier) | Id reference | `.devbook/domain/repositories/domain.md#repository-registry` | Low-health repositories, to file update or cleanup tasks. |
| [Dev PC Management](../dev-pc-management/domain.md#machine-registry) | Customer/Supplier (Repositories = supplier) | Shared registry read | `.devbook/domain/repositories/domain.md#repository` | Registered repositories and their local clone paths. |
| [Work](../work/features.task.md#search-filter-and-organize) | Customer/Supplier (Repositories = supplier) | Registry read | `.devbook/domain/repositories/domain.md#archived-repository` | The archived flag ([what each pane does with it](requirements.md#archiving-a-repository)). |
| [Work, the roadmap](../work/features.plan.md#reading-the-plan-by-repository) | Customer/Supplier (Repositories = supplier) | Registry read | `.devbook/domain/repositories/domain.md#archived-repository` | The archived flag ([what each pane does with it](requirements.md#archiving-a-repository)). |
| [Devbook](../devbook/features.md#area-selection-and-scope) | Customer/Supplier (Repositories = supplier) | Registry read | `.devbook/domain/repositories/domain.md#archived-repository` | The archived flag ([what each pane does with it](requirements.md#archiving-a-repository)). |
| [Sessions](../sessions/features.md#the-detail-of-one-session) | Customer/Supplier (Repositories = supplier) | Composed by the desktop shell ([ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)) | `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#pull-request-status` | The pull request's status and readiness verdict. |
| [Work](../work/dependencies.md) | Customer/Supplier (Repositories = supplier) | Consumer's own port, answered by an adapter ([ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)) | `.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#merge-command` | A linked pull request's state and verdict, and the merge commands. |
| [Work](../work/dependencies.md) and the [Inbox](../inbox/context.md), as followers of a repository | Customer/Supplier (Repositories = supplier) | Repositories' own port, answered by the desktop shell ([ADR 0085 §5](../../arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects), [ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)); not built | `IRepositoryFollowers` | A renamed alias carried onto their tasks and notes, the open-task count before an archive, and the refile to another repository. |
| [Insights](../insights/features.md#personal-productivity-dashboard) | Customer/Supplier (Repositories = supplier) | Registry read | `.devbook/domain/repositories/domain.md#archived-repository` | The archived flag ([what each pane does with it](requirements.md#archiving-a-repository)). |
| [Work, for its goals](../work/features.goals.md#pull-request-status) | Customer/Supplier (Repositories = supplier) | Consumer's own port, answered by an adapter ([ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)) | `.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#archived-repository` | The published pull request status, merged included. |

- **Sessions:** The session card is the session list's pull request card. A task's side panel reads its linked pull requests through the same cache, one read per pull request (local [ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)). `SessionPullRequestStatuses` draws the card and `WorkInProgressReader` reads the side panel, both in the shell and through `IPullRequests`. Sessions references nothing of this context.
- **Tasks, for linked pull requests:** A task row's badge, its merge offer and a prompt entry's auto-Done read the state and verdict (local [ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)). The adapter is `LinkedPullRequestStates`. Tasks keeps its own small record and never references this context.
- **Work and the Inbox, as followers:** The settings page asks `IRepositoryFollowers`, and the shell answers it by sending Work's `RenameRepository`, `ListTasks` and `RefileRepositoryTasks` and the Inbox's `RenameRepository`. Repositories.UI references neither context, so their edge to this one stays one-way.
- **Work, for its goals:** Every pull request row on a goal shows the status this context publishes (local [ADR 0102 §11](../../arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)). An archived repository's pull requests are not read.

## Notes

- The repository registry aligns with the workspace `config/repos.json` registry so `repo_id` resolves consistently across Tasks, Dev PC Management and Repositories.
- GitHub and package-registry access sit behind anti-corruption adapters, so external schemas never leak into the `Repository` model.
- No context owns a technology baseline (local ADR 0085 §1). A repository's ratings and approved versions are its own devbook `tech/` folder; this context reads them and writes none.
- Pull request state has one owner, this context, and one contract every reader goes through (local ADR 0102). Work never references it: an adapter under `src/Infrastructure/` answers each one's own port, as `ILinkedSessionStates` does for Sessions.
- This context depends on no other context for pull request state. The pane's Mine view and the task card in its detail panel need the task a pull request belongs to. The desktop shell asks Tasks' lookup for it and composes the card, so Tasks' edge to this context stays one-way.
- The history of pull request activity the dashboard and Insights read answers what merged and when, not whether an open pull request is ready. ADR 0102 leaves it there.
