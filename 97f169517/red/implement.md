# Implement: round 1

Outcome: `built`. Kind: feature. Slice done: `insights-window`. Next: none.

## Slice plan

| id | area | seams | after | parallel-with |
|---|---|---|---|---|
| insights-window | frontend | `ShellNavigationStore` (tests first); bUnit over `SurfaceWindow`, `Home`, `ShellWindowJumps` | none | none |

## Scenario specs derived

None: the Insights context has no journey.

## Tests added

In `tests/Backlog.Desktop.UI.UnitTests/` unless named.

| Suite | Tests |
|---|---|
| `InsightsWindowTests` (new) | 14: the scenarios of R1 and R5 to R9, plus the Brain chip and the last chip let go of |
| `HomeDevbookPaneTests` | Insights_pressed_while_the_main_window_shows_the_Roadmap, The_Insights_window_opens, The_Insights_window_closes, The_insights_button_is_a_quiet_option_that_is_never_pressed |
| `HomeWorkspaceSurfaceTests` | Insights_was_on_screen_last, Insights_was_stored_as_Dashboard |
| `ShellNavigationStoreTests` | An_insights_surface_an_earlier_build_stored_reads_as_none |
| `ShellWindowJumpsTests` | Insights_asked_for_again_is_the_same_window_and_no_tab |
| `InsightsOverviewTests` | A_new_ask_for_the_tab_asked_for_before_shows_it_again |
| `BrowserTabShellWindowsTests` | Insights_opens_in_its_one_named_tab |
| `ShellWindowReopenPlanTests`, `TakeoverSurfaceRegistrationTests` | The Calendar's tests became theories over the Calendar and Insights; the Calendar chapter's citations follow |
| `Backlog.Infrastructure.Mcp.UnitTests` `WindowToolsTests` | Insights_opens_in_its_one_window_on_the_tab_named |

Removed: Opening_the_dashboard_replaces_the_roadmap_and_every_pane (the Sessions test beside it covers it), The_dashboard_shows_its_overview_without_a_tab_strip, The_dashboard_follows_the_whole_header_scope and On_the_dashboard_a_modified_press_adds_a_repository (the chips are covered in `InsightsWindowTests`). Other uses of Insights as the example takeover moved to Sessions, Pull requests, Notifications or the Atlas.

## Red runs

Store, before its change:
- An_insights_surface_an_earlier_build_stored_reads_as_none, 3 rows: `Assert.Null() Failure: Value is not null, Actual: "insights"`
- Every_retired_surface_name_restores (Dashboard): `Expected: null, Actual: "insights"`
- The_retired_surface_names_are: `Collections differ`

`InsightsWindowTests`, before the registration (10 of 13 red):
- Insights_is_asked_for_again, No_Insights_window_is_open, The_Insights_window_is_on_another_tab, See_usage_pressed_again_after_another_tab_was_picked, The_weekly_brief_is_shown: `Expected: Elsewhere, Actual: Here`
- A_remembered_window_that_See_usage_opened: `Expected "overview", Actual "sessions"`
- The_Insights_window_was_left_with_no_chip_pressed: `Assert.Empty() Failure, Collection: ["docs"]`
- The_main_window_is_on_another_scope: `Expected ["backlog", "docs"], Actual []`
- A_second_repository_added_with_Ctrl: `37` not found in `Pull requests merged30in 12 weeks`
- All_sessions_pressed_on_the_Sessions_tab: `InvalidOperationException`, no service for the Sessions pane, as the jump stayed in the window

After the registration alone (3 red): The_weekly_brief_is_shown (the brief stays), A_remembered_window_that_See_usage_opened (`Expected "overview", Actual "sessions"`), See_usage_pressed_again_after_another_tab_was_picked (`Expected "sessions", Actual "cost"`).

Never red: A_chip_pressed_in_the_Insights_window, The_brain_chip_narrows_the_insights_window_to_the_brain and An_Insights_window_that_is_not_remembered passed before the change.
Not run red: every test outside the store and `InsightsWindowTests`, and The_only_chip_let_go_of_shows_the_figures_of_every_repository. They were written after the code.

## Inner loop

| Check | Result |
|---|---|
| Build: Desktop.UI.UnitTests, Mcp.UnitTests, Storybook, Composition, EndToEndTests, ArchitectureTests | No warnings, no errors |
| Touched and neighbouring Desktop.UI test classes | 1185 passed |
| MCP window tool tests | 50 passed |
| ArchitectureTests | 1306 passed, 5 failed: they read assemblies this loop never built (DevPc, Sync, Cosmos). Rerun after a solution build |
| `build.mjs --check`, `check-metadata.mjs` | Both exit 0 |

Full suite and app: not run, per the brief.

## Files touched

`git status` in the worktree is the list: 34 modified, 1 new (`InsightsWindowTests.cs`). Beyond scope.md's tables: `.devbook/domain/calendar/requirements.md` (two test names).

## Interface summary for backend

- `InsightsPane.TabAsk` (`object?`): compared by reference; a new instance asks for `InitialTab` again. `InsightsSurface` passes its `Query`.
- `ShellNavigationStore`: `insights`, `dashboard` and `Dashboard` read as no takeover.
- `SurfaceWindow.ShownQuery()`: an `OwnScope` window whose surface reported nothing leaves `tab` out.
- `open_window`: descriptions only.

## Fix round 2

- `.devbook/domain/insights/context.md`: only a settings address of `dashboard` is said to still open Insights' settings page; a last screen stored as `insights` or `dashboard` opens the last main view. The record reference was wrong: §10 is "A rule belongs to its module". It now links local ADR 0085 §4, "Stored values and names", which `SettingsPages.RetiredIds` cites too.
- `InsightsWindowTests.cs`: one `<summary>` on See_usage_pressed_again_after_another_tab_was_picked, the link in `<remarks>Rule: …`. No other member in the file has two.
- `build.mjs --check` exit 0; `check-metadata.mjs` exit 0, 0 blocking; Desktop.UI.UnitTests builds with no warnings or errors. Tests not rerun: only prose and a comment changed.
