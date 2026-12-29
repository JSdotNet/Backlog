# Insights

```meta
type: context
c4: [backlog.desktop.insights]
related: [.devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#1-the-bounded-contexts]
code: [src/Modules/Insights]
```

Insights turns the work the person and their agents do into personal insight for
that one person, on the [dashboard](features.md#personal-productivity-dashboard),
and owns none of the work it reads. Monitoring & Dashboard merged into it under
[local ADR 0085 §1](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#1-the-bounded-contexts);
its code is `Backlog.Modules.Insights`. The screen and its settings page are named
Insights; a settings address of `dashboard` from an older build still opens the Insights
settings page
([local ADR 0085 §4](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#4-stored-values-and-names)),
while a last screen stored as `insights` or `dashboard` opens
[the last main view](requirements.md#requirement-a-remembered-insights-screen-opens-the-last-main-view).

It has no journey: the dashboard only reads work that the other contexts' journeys already walk, and the backlog works without it, so its requirements are proved below the end-to-end level.

Inside the boundary are the productivity ledger and the summaries read off it, the
dashboard that reads across the other contexts and points at what needs the person,
and the choices that shape how a week is read. Those choices are the weekly reset
of the assistant's allowance and the monthly spend budget for each assistant, and
they stay on each device. The hour grids outline the reader's
[working week](../work/context.md#working-week), which [Work](../work/context.md)
owns with the rest of capacity (local ADR 0085 §1).

Outside it: task and plan work, repository state and completion decisions, which [Work](../work/context.md) and [Repositories](../repositories/domain.md#repository-registry) answer; agent session facts, which [Sessions](../sessions/domain.session-log.md#session-log) answers; drift verdicts, which [Devbook](../devbook/domain.md#sync-verdict) answers. Insights writes into none of them: an item on the dashboard only points at the tab that holds its evidence. Team monitoring and scanning across repositories are not part of it (local ADR 0085 §1). The model is in [domain.md](domain.md).

## Weekly usage reset

```meta
type: setting
key: usage-reset.json
scope: user
default: unset
related: [.devbook/domain/insights/features.md#personal-productivity-dashboard]
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.UsageResetSettingsStoreTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.Under_a_usage_reset_the_grid_says_it_is_a_calendar_week_beside_reset_columns, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_grid_is_a_calendar_week_and_names_the_usage_week_beginning_in_it]
```

When the assistant's weekly usage allowance starts again: a day of the week and a time, recurring every seven days.

It decides where the dashboard cuts a week. The columns of the Sessions tab's weekly charts run from one reset to the next rather than from a calendar Monday. A column is the week the allowance is spent in. It changes no figure, only where the boundaries fall.

The hour grid beside those charts [does not follow the reset](requirements.md#requirement-the-hour-grid-draws-one-calendar-week). It is a calendar week, Monday to Sunday, so its seven rows are whole days and its "week N" title names the week the reader knows. Pressing a column opens the grid on the calendar week that usage week begins in, and the grid's caption says the columns run from the reset.

The time is on this machine's clock, not UTC. The reader copies the reset off the assistant's own usage screen ("Resets Mon 2:00 PM") and should not have to convert it.

Three cuts can decide where a week starts. The first that applies wins:

| Rank | Cut | Applies when | Where the weeks are anchored |
| --- | --- | --- | --- |
| 1 | Configured | The setting is set | The most recent occurrence at or before now, resolved through the zone's offset |
| 2 | Detected | The setting is unset, which is how it ships, or its file does not parse | The reset reported by the most recent seven-day limit the assistant refused a request on |
| 3 | Calendar | Neither of the above | Plain calendar weeks |

Resolving through the zone's offset means a reset falling in a daylight-saving gap or overlap still names one instant. A configured reset outranks a detected one on purpose, because the usage records on a machine may come from an older plan or month. The surface says which of the three cuts won.

The person sets and clears it on the settings screen. Clearing removes the file and hands the week back to detection. It is stored per device beside the working week. Unlike the working week, nothing syncs it, so `scope: user` is only the nearest rung the vocabulary offers. The same reader on a second machine starts again unset.

## Monthly spend budget

```meta
type: setting
key: spend-budgets.json
scope: user
default: no budget for any provider
related: [.devbook/domain/insights/features.md#spend-against-a-monthly-budget, .devbook/domain/insights/features.md#what-needs-you, .devbook/domain/insights/features.md#personal-productivity-dashboard]
```

How much the reader means to spend on each assistant in a calendar month, one amount for each [Spend Provider](domain.md#spend-provider). The providers' figures differ in kind and may be in different currencies, so each amount stands alone: one budget across all of them would compare unlike amounts.

The dashboard sets each provider's spend so far against its budget and draws the budget line on the spend chart. A provider projected past its budget by month end is listed under [What needs you](features.md#what-needs-you). [Spend against a monthly budget](features.md#spend-against-a-monthly-budget) describes the projection.

Per value:

- **An amount** sets that provider's budget for every month until the reader changes it.
- **Empty**, which is how it ships, means that provider has no budget. Its card shows the spend without a budget, and it never appears in What needs you.

An amount is a bare number with no currency. It is read in the currency that provider reports its spend in, because Backlog holds no exchange rate. A provider with no spend yet this month has no currency of its own. It is shown, projected and budgeted in the currency of the month's other spend, and in US dollars when nothing has been spent. For the same reason, last month's spend in another currency gives no delta. A negative amount, or text that is not an amount, is refused with a message, and the budget in force stays. A file entry that cannot be read is dropped, and the other budgets are kept.

The person sets it in Insights settings. It is stored per device beside the weekly usage reset, and clearing the last budget removes the file. Like the reset, nothing syncs it, so `scope: user` is the nearest rung the vocabulary offers. The same reader on a second machine starts with no budgets.

## AI usage metrics

```meta
type: feature-flag
key: usage-metrics
default: off
related: [".devbook/domain/insights/features.md#ai-vendor-usage-import"]
```

With the `usage-metrics` flag on, Claude and GitHub Copilot usage is read from their organization APIs as evidence for the productivity figures. Both sources are organization-scoped, which is why it ships off: Claude needs an API key an organization admin can use, and GitHub needs organization-owner access. The flag is marked `DEV`.

The settings screen lists it from the feature catalog in `AppFeatures.cs`, and a person's choice is kept in `features.json` beside the app's other per-device choices. It is retired when the import is released and the credentials, not the switch, decide whether it runs.

Neither vendor offers a personal usage history: Anthropic documents the Admin API as unavailable to individual accounts, and GitHub has no endpoint for an individual Copilot subscriber's own usage, only a manual export from its billing page. That is why [local usage accumulation](features.md#local-usage-accumulation) would count the tokens each Claude response reports.

Backlog records when each usage source was last read: each Claude organization and the GitHub AI-credit report. A source keeps the time of its last successful read and, when its latest read failed, that time and a one-line reason; a later success clears the failure. A Claude organization counts as read when Anthropic answered any day in the window, because a day still being aggregated is routinely refused. GitHub counts as read when any month answered. A window answered wholly from the settled-day cache asks nothing and records nothing, and neither does a cancelled read.

The record is this device's runtime state, kept in `usage-reads.json` in the per-user folder: it survives a restart and never travels through the settings sync or the workspace. Settings reads it through a read model that raises a change on each recorded read.

The AI providers settings page builds its overview from that record. GitHub's figure is the identities usage is read as: every configured account, or this machine's own sign-in when there is none. Several Claude organizations show the most recent failure while any is failing, and the most recent success otherwise. Claude and GitHub are offered with this flag, so a tile stands only over a card that is there.

## Use cases

Each figure a dashboard part reads is a query (local ADR 0085 §6), from `GetProductivityHeadline` to `GetNeedsYou`. Each refresh is a command: `RefreshProductivity`, `RefreshAssistantSessions`, `RefreshDrift` or `RefreshSpend`. Both are published in `Backlog.Modules.Insights.Contracts`, with a `<UseCase>Handler` at the module's root over the derivation that computes the figure. Insights owns no data, so a query reads that derivation rather than a read port, and a refresh, which drops what the derivation cached, runs in no unit of work.

## Runtime

How the [dashboard](features.md#personal-productivity-dashboard) reads its sources, where no requirement states it:

- **Reads and refreshes.** Every tab reads its figures as the pane opens, so the Devbook badge is there before its tab is. The range of weeks, the machine, the tab and any fold reset on the next open; only the repository chips of [a remembered window](requirements.md#requirement-a-remembered-insights-window-reopens-on-its-own-chips) outlive the pane. A refresh on a part reads its source again and every part reading that source follows; a refresh on Needs you reads drift, the plan, spend and productivity again. A tile whose source could not answer offers to try again.
- **Scope.** The window reaches back at most 26 weeks, as far as [session history](../sessions/domain.md#session-history) goes. The repository chips do not narrow spend, which no provider reports per repository, nor hours worked, which are the person's own over every machine; the machine select narrows neither. [Tasks](requirements.md#requirement-a-task-counts-when-a-repository-it-names-is-in-scope), [plans](requirements.md#requirement-a-plan-that-names-no-repository-shows-under-every-scope) and [sessions](requirements.md#requirement-on-the-sessions-tab-the-chips-narrow-only-the-cut-by-repository) each follow the chips by their own rule. A plan and a task that name no repository differ: the plan is work every repository takes part in, the task work nobody placed. Hours worked changes no other figure. The Machine select lists the [machines Sessions knows](../sessions/domain.md#machine-registry); a name two machines share carries "(this device)" or the first eight characters of the other's id.
- **Productivity.** The Volume score sets merged pull requests and closed issues against the person's last 24 weeks, read as six blocks of four; full marks come from the block with the most merged pull requests. Lines changed has no best block, so it is no Volume input, and the score's note says so. The Quality score is made of proportions: review promptness, freedom from churn, freedom from conflicted syncs, and two size measures. The changed-lines measure has its own mark ([400 lines is small](requirements.md#requirement-the-score-counts-a-change-of-400-lines-as-small)). Rework divides by the pull requests reviewed, here and in Needs you.
- **Sessions.** Cut by model, a session's agent-active hours go to the model that wrote most of its output tokens, because the records do not say which model worked when. A pull request several sessions linked counts once, in its own repository. Limit hits count the refusals inside the window; an older Claude Code wrote some without the reset time, and those are not counted, so the count can be a floor. Claude records no repository, so a Claude session sits in the band of the registered clone its folder lies in, or in the unrecorded band when it lies in none. That gap is why the chips [leave the totals alone](requirements.md#requirement-on-the-sessions-tab-the-chips-narrow-only-the-cut-by-repository). The hour grid draws [a calendar week](requirements.md#requirement-the-hour-grid-draws-one-calendar-week) from the 06:00 hour to the 23:00 hour, and activity before 06:00 is counted but not drawn.
- **Needs you.** A sync-failed drift issue whose unit no recorded verdict names still counts, once.
- **Plans.** An unestimated task counts nothing in a projection, because its part reports it as unestimated.
- **Weekly brief.** It reads twelve weeks whatever window is selected: eight bars and the week compared with them, so it pages back four weeks before the last completed one and no further. Its title [names the best or quietest shipping week](requirements.md#requirement-the-briefs-title-names-the-best-or-quietest-shipping-week) among the weeks read up to the reported one. The Sessions block reads calendar weeks; the Cost block shows Anthropic by the week and leaves Copilot out, which reports only whole months.
- **Drift.** The issues are read from each repository's open issues labelled for drift, not through GitHub search, which rejects a query naming a repository the account cannot see and allows 30 requests a minute. One read serves the Devbook tab, its badge, the Overview tile and Needs you for the repositories in scope; moving the window or machine reads nothing new. A failed read is tried again when next asked, except a rate-limited one, which is kept until a refresh. A repository whose issues cannot be read is named, so the reader knows which binding to fix; an issue matches its repository whatever the case of the alias. A unit no sweep has verified is not listed, and a unit whose direction is sync, report or off shows under All only. Clearing a sync-failed label happens on GitHub; the dashboard writes nothing.
- **Money.** Euros, dollars and pounds carry their sign before the amount, any other currency its code after it; an amount is whole from 100 up, or when it has no cents.

## Over MCP

This context has no tool group on the [MCP channel](../../architecture/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0093 §1, 0085 §2). It reads run usage, which `list_run_usage` answers from [Sessions](../sessions/context.md#over-mcp).
