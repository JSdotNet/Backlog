# Repositories

```meta
index: root
type: context
c4: [backlog.desktop.repositories]
related: [.devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
code: [src/Modules/Repositories]
```

Repositories maintains a [registry](domain.md#repository-registry) of development repositories and tracks their health across the portfolio, so outdated or at-risk repositories surface without manual investigation. Health covers:

- package versions and dependencies;
- the technology stack;
- GitHub issues and pull requests;
- a computed health score.

It also owns the state of the registered repositories' pull requests:

- each one's [status](domain.md#pull-request-status);
- its [readiness verdict](domain.md#readiness-verdict);
- the stack it sits in;
- the [merge commands](domain.md#merge-command) that act on it.

A pull request is a fact about a registered repository. This context already decides which repositories are read from GitHub, and with which account. Health counts the open pull requests of a repository; readiness says what each one waits on. Both come from the same reads. Local [ADR 0102](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#9-repositories-owns-pull-request-state-and-publishes-one-contract) widens the subject this way.

It reads each registered repository's technologies, their ratings and approved versions from that repository's devbook `tech/` folder, through [Devbook](../devbook/context.md)'s reader, for [portfolio technology adoption](features.md#portfolio-technology-adoption) (local ADR 0085 §1). The registry is built; scanning, health scoring and that read are planned.

It holds each repository's named [environments](domain.md#environment), such as its local harness, development, staging, production and dashboards, each with a launch link. It also holds a [no-repository group](domain.md#no-repository-group) for a destination no repository owns ([Environment quick access](features.md#environment-quick-access)). Environment folded into this context, which was renamed Repositories from Repository Management (local [ADR 0085 §1](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#1-the-bounded-contexts)). Environments are built: the module keeps their rules, `environments.json` keeps them per device beside `github.json`, and Settings → Repositories shows each repository's on its card and the no-repository group's on a card of its own. This context stores no credential for one, only where it is kept.

Pull request state is built in this context's module, `Backlog.Modules.Repositories` (local ADR 0085 §1). Its `.Contracts` project holds the contract every reader uses, and the rules every screen shares:

- the readiness verdict;
- the stacks;
- which merge a pull request is offered;
- the label filter.

The module holds the one cache and the merge commands. Every screen reads pull request state through one contract, `IPullRequests`; a pull request one screen read within the minute is not read again for another. The pane reads each base branch's rules once, beside its list, and keeps the answer for ten minutes, so its rows carry the required approvals too.

The pull requests pane's markup and status lines are in `Backlog.Modules.Repositories.UI` and read that contract. The pane has no storybook page, because it is a screen and the storybook shows only the library and the modules' own parts; the bUnit tests on [Pull request readiness](features.md#pull-request-readiness) prove its states.

No feature flag gates [archiving a repository](features.md#archiving-a-repository): it is a registry edit like a rename, so it is there wherever the repository list is.

Outside it:

| Concern | Answered by |
| --- | --- |
| A technology's rating and its approved version | The repository's own devbook `tech/` folder, read through [Devbook](../devbook/context.md) |
| The work items a finding turns into, and which task a session or pull request belongs to | [Work](../work/domain.task.md#task) |
| Which session opened a pull request | [Sessions](../sessions/context.md) |
| Where an agent session ran, which Sessions also calls an [Environment](../sessions/domain.md#environment) | [Sessions](../sessions/context.md) |
| An environment's credential | The credential store an [Access Hint](domain.md#access-hint) names |
| The goal a pull request counts toward | [Work](../work/domain.goal.md#goal) |
| The history of merged work the dashboard counts | [Insights](../insights/features.md#personal-productivity-dashboard), which reads it on its own |

## Pull requests

```meta
type: feature-flag
key: pull-requests
related: [".devbook/domain/repositories/features.md#pull-request-readiness", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md"]
tests: [unit:dotnet:Backlog.Modules.Repositories.UnitTests.RepositoriesFeaturesTests.The_pull_requests_key_keeps_the_value_it_was_stored_under]
```

With the `pull-requests` flag on, the shell offers the pull requests pane, with its lanes, detail panel and acts. Off, the pane is not offered, and a task's side panel names only sessions under its linked work.

The flag is marked `DEV` in the feature catalog in `AppFeatures.cs`, the settings screen's mark for a feature still under construction ([Feature Enablement](../../architecture/08-crosscutting-concepts.md#feature-enablement)). A person's choice is kept in `features.json` beside the app's other per-device choices. The key is declared as `RepositoriesFeatures.PullRequests` in this context's `.Contracts` project. Local [ADR 0102](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#9-repositories-owns-pull-request-state-and-publishes-one-contract) moved the declaration here from `SessionFeatures` and kept the key, so a stored choice still applies. It is retired when the pane leaves `DEV`.

## Over MCP

Agents reach this context through the [MCP channel](../../architecture/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0093 §1, 0085 §2).

- `ListRepositories`, one use-case file with its nested `Tool`: `list_repositories`, always listed, under `work:read` (local ADR 0093 §11). It answers each configured repository's owner/name, alias, local clone folder and archived flag, in the registry's order, and never a token or an account.
- A tool's `repository` argument is resolved against the registered repositories and never registers one (local ADR 0093 §4).

## Interfaces

- **The pull-request contract:** `IPullRequests` in `Backlog.Modules.Repositories.Contracts`, which the
  pull requests pane, the session card, a task's row and side panel, Goals and the Factory read and
  act through. It is the module's one written exception to "no façade" (local ADR 0085 §13): it owns
  the one cache's lifetime, the kept statuses and the `Changed` event every reader redraws on (local
  ADR 0102 §10).
- **The source ports:** `IPullRequestSource`, `IRegisteredRepositories` and `ISettledPullRequestStore`
  in `Repositories.Contracts`, answered under `GitHub/` and `FileSystem/`, with fallbacks for a host
  without GitHub.
- **The read ports:** `IPullRequestReads`, the one cache, which the open, merged and by-number
  queries read through; `IRepositoryReads`, the registry's rows `list_repositories` answers; and
  `IShownRepositories`, the repositories a Devbook window offers.

## Structure

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Repositories.Contracts` | `IPullRequests`, the source ports, the pull request status, its verdict, stacks, merge offer and label filter as pure rules, and `RepositoriesFeatures` |
| `Backlog.Modules.Repositories` | The use cases, the one cache, the environments' rules, and its adapters |

Repositories takes the shape Work's Tasks pilot set
([local ADR 0085 §6–§8](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#6-a-use-case-is-one-file)),
as one area in the module's own namespace. A use case is one file at the module's root, a
`public static class` holding its `Query` or `Command` and its `Handler`. The pull-request ones
are built by the one `PullRequests` over its cache, not registered, so every reader shares one
cache (local ADR 0102 §10); `ListRepositories` is registered in the handler pipeline. The module
holds no aggregate: GitHub holds a pull request, so no domain event is raised, and
`IPullRequests.Changed` stays the signal its readers listen to.

```text
Backlog.Modules.Repositories/
├── ListOpenPullRequests.cs …  one file per use case: the three reads, the five commands,
│   ListRepositories.cs         and list_repositories with its Tool
├── IPullRequestReads.cs       the read ports
├── IRepositoryReads.cs
├── Services/                  PullRequestCache, PullRequests, the environments' rules, the fallbacks
├── GitHub/                    the pull-request source, the registry, the environments file
├── FileSystem/                the settled pull-request store and the environment console
├── Sync/                      the answer to Sync's GitHub settings replication port
├── Mcp/                       RepositoriesMcpTools
└── Extensions/                AddRepositoriesModule() and AddRepositoriesAdapters()
Backlog.Modules.Repositories.Contracts/
├── PullRequestStacks.cs …     the pure rules every screen shares
├── DataTransferObjects/       the pull request status and listings
├── Environments/              the named environments' records
└── Services/                  IPullRequests, IEnvironments and the source ports
```
