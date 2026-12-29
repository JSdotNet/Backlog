# Backlog.EndToEndTests

Browser end-to-end tests that drive the Aspire-hosted harnesses with Playwright. The suite
**starts its own AppHost** (org ADR 0014 Testing, `JSdotNet/app-defaults`
`defaults/arc42/adr/0014-testing.md`) and reaches it through the Aspire CLI, the way a person
runs it; a closed-box test of the app model alone starts it through `Aspire.Hosting.Testing`
in `tests/Backlog.Aspire.EndToEndTests` (`.agents/rules/testing.md`). `E2EAppHost`, an xUnit assembly
fixture, is the global setup:

| When | From the CLI |
| --- | --- |
| before the first test | `aspire start --isolated` (detached), then `aspire wait <resource> --status healthy` for `cosmos`, `storage`, `sync` and the three frontends |
| sync is ready | a pairing code nobody issued, posted to `sync` until it answers 404 from Cosmos rather than 503 — the emulator reports healthy before its containers answer |
| resource URLs | `aspire describe <resource> --format Json`; no port is hard-coded |
| take `sync` away and back | `aspire resource sync stop` / `start`, then `aspire wait` |
| the order the phone sent things in | `aspire otel spans mobile-web-harness` |
| after the last test | `aspire otel logs --severity Error` for **every** resource, and `aspire logs <frontend>-browser-logs --format Json` for the three frontends, fail the run on any error no test declared, then `aspire stop` |

A test that causes errors on purpose declares them with `E2EAppHost.Expect` — the resource,
the window of log ids and a message test. ConferenceDay declares the phone's timed-out calls
while `sync` is stopped; the setup declares the harnesses' Polly retries on a 503 from `sync`
logged before it was ready. A browser-log error is declared with `E2EAppHost.ExpectInBrowser`
— the frontend and a line test; the stream has no ids, so there is no window.

The browser-log check counts a `[console.error]`, `[console.assert]`, `[exception]` or
`[log.error]` line, a `[network.…]` request that `failed:` and was not `canceled`, and any
line the resource logged at Error. The run's evidence keeps each stream as
`browser-logs.<frontend>.json` and the verdict as `browser-errors.log`, beside `errors.json`.
Only the tracked browser a `-browser-logs` child opens writes to its stream — the Chromium
Playwright drives does not — so in a run the streams are empty unless one was opened.

Every test **skips unless `BACKLOG_E2E=1`**, and the setup then starts nothing, so the
solution-wide `dotnet test` and CI build this project and run nothing. `BrowserLogErrorsTests`
is the exception: it parses text, starts nothing, and always runs.

## Tests

`ConferenceDayTests` — a conference day on the redesigned phone (Today, Inbox and Notes
tabs, the capture sheet), one test in seven named steps, the phone at 390 × 844:

1. The phone pairs with a code the desktop issued, reads *Synced* and opens on Today.
2. The capture sheet saves one thought as *Inbox*, one as *Note* and four as *Today*.
   The four show under Anytime today; the desktop Inbox has the first two from
   channel *Mobile*, and the desktop's My Day has the four.
3. On the desktop, one task gets two steps and a two-hour block holding the current
   time, another a block three hours later. The phone's Today shows the first on the
   Now card, with its first step next, and the second under Agenda.
4. A task ticked on Today and a step ticked on the task's page are ticked on the
   desktop; the other step is still open.
5. A task moved to tomorrow from its page leaves Today and the desktop's My Day.
6. A note written in the phone's Notes reaches the desktop Inbox. Edited there, the
   phone's Notes shows the edit; archived there, it leaves the phone's Notes.
7. With `sync` stopped, an Inbox capture with a JPEG, a plain one and a task for today
   wait, and the phone reads *Offline*. With `sync` started, the phone sends the
   attachment `PUT`, then the two `POST /api/sync/inbox`, reads *Synced* again, and
   the desktop has the photo, the capture and the task in My Day.

`BrainTests` — the Brain's core path on the desktop harness at 1440 × 900, one test per
requirement group, each listed under its requirement's `tests:` in
`.devbook/domain/brain/requirements.md` and `.devbook/domain/inbox/requirements.md`:

| Test | Proves |
| --- | --- |
| `First_use_asks_for_a_folder_and_create_conventions_scaffolds_it` | With no folder the chip reads *Set up your Brain*, still scopes, and the Brain window asks for a folder; a typed folder stays empty; Create conventions writes `README.md` (`index: root`), `CONVENTIONS.md` and the seven PARA folders. |
| `The_Brain_set_up_in_a_browser` | *Set up your Brain* pressed in the Brain's tab opens the Brain card in the main window's tab; the Brain's tab stays on the prompt, says so, and shows its areas without a reload once the folder is set there. |
| `The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository` | The chip leads the scope with its ↗ beside it, behind the divider; Brain alone and `backlog` alone list disjoint rows; Ctrl beside `backlog` keeps both with `backlog` the anchor; a plain press leaves Brain alone. |
| `The_pane_shows_the_declared_areas_and_the_journal_newest_first` | The Brain window shows the Brain with its badge and path; the tabs are the declared areas in order; the journal lists and opens its newest entry first; `backlog` picked in a Devbook window shows its devbook. |
| `Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text` | Capture writes the note into `_inbox` with one `meta` block, opens it, and a typed fence stays text. |
| `To_brain_writes_an_inbox_item_as_a_note_in_the_inbox_area` | A desktop Inbox capture routed To Brain is a note in `_inbox` with its title. |
| `A_repo_link_opens_the_repository_chapter_and_the_brain_stays_on_its_note` | A gold `repo:backlog/…` chip in the Brain's tab opens ADR 0092 of `backlog`'s devbook in a new Devbook tab, one more at each press; the Brain's tab stays on the note. |
| `A_task_followed_from_the_brain_shows_in_the_main_window_and_the_brain_tab_says_so` | A task a note names, followed while the main window's tab is on Settings, opens there; the Brain's tab stays on the note and says the task is in the main window. |
| `In_a_browser` | The Brain has one tab: the ↗ beside the header's Brain chip opens it, and asked for again it keeps its note or shows the one asked for, and no third tab opens; a tab that shows another surface by then stays, and the Brain opens in a new one. |
| `A_Devbook_window_and_the_Brain_window_open_and_close` | The Tasks view keeps its open entry, scroll position, scope and filters, in the same list, while two Devbook windows and the Brain window opened from the header open and close. |
| `The_scope_survives_a_restart_with_the_brain_as_its_anchor` | Brain then Ctrl-`backlog` reopens after `desktop-web-harness` restarts with both pressed and Brain the anchor. |

`FilterClearingTests` — the suite's own helpers that clear a filter, on the desktop harness. They
run in the Brain tests' collection, and prove no requirement. The late page is one whose circuit
messages Playwright holds back for 1.5 s each:

| Test | Proves |
| --- | --- |
| `A_scope_cleared_on_a_page_that_redraws_late_stays_cleared` | `ClearScopeAsync` on a late page with Brain pressed leaves no chip pressed once every message has arrived. |
| `Showing_all_tasks_on_a_page_that_redraws_late_leaves_the_plan_rail_unpressed` | `ShowAllTasksAsync` on a late page leaves nothing pressed on the plan rail, beside the list (1440 px) and inside the Plan menu (800 px). |
| `A_scenario_that_ends_with_the_brain_pressed_leaves_no_scope_and_the_folder_it_found` | A `BrainScenario` that ends with Brain pressed leaves the next page no scope and the Brain folder it found. |
| `A_scenario_whose_test_was_cancelled_leaves_no_scope_and_the_folder_it_found` | The same after the test's own token was cancelled, as its timeout does. |
| `Clearing_the_scope_on_a_page_without_it_fails_naming_it` | `ClearScopeAsync` on a page without the scope fails with a message naming it. |

`TogglePressTests` — the suite's own helpers that press a toggle, one test for each way a toggle
shows its state, on the same late page (`LatePage`). They run in the scenario-evidence tests'
collection, and prove no requirement:

| Test | Proves |
| --- | --- |
| `A_feature_switched_on_a_page_that_redraws_late_stays_switched` | `EnableFeatureAsync` leaves *Sessions* on, and `DisableFeatureAsync` leaves it off, once every message has arrived. |
| `The_Inbox_shown_on_a_page_that_redraws_late_stays_shown` | `ShowInboxAsync` leaves the Inbox on screen. |
| `A_repository_card_opened_on_a_page_that_redraws_late_stays_open` | `OpenRepositoryCardAsync` leaves the card open. |
| `A_step_ticked_on_a_phone_page_that_redraws_late_stays_ticked` | `TickStepAsync` leaves the step done on the paired phone. |

`SettingsTests` — the Settings screen on the desktop harness, one test listed under the
`tests` of *Menu Groups*, *Card Titles and Search*, *Phone Width* and *Addresses* in
`.devbook/design/settings-pages.md`. At 1440 × 900 Repositories opens by its address,
Storage & backup by the menu, and Back returns to Repositories; Find a setting with
*backup* lists the Backup card as a link to `settings/storage#card-backup`, and following
it opens the page with the card in view and lit. At 390 × 844 `settings` is the grouped
list with the search above it (52 px rows, chevrons), a row opens its page alone with
*Back to all settings*, and that link returns to the list. It writes nothing, and runs in
the Brain tests' collection so their harness restart cannot cut it off.

`ScenarioEvidenceTests` — a repository's scenario evidence on the desktop harness at
1440 × 900. Each test registers `tests/Fixtures/scenario-repository` — one journey,
`shop/scenarios.md#place-an-order`, with a committed run whose first part passed and whose
second failed on step 1 — and removes it again:

| Test | Proves |
| --- | --- |
| `The_tree_marks_the_scenario_page_and_the_legend_names_the_four_states` | The page's row in the Domain tree carries the failed dot, named *Scenario failed*, and the legend under the tree lists Passed, Failed, Stale and Never run with their dots. |
| `A_task_referencing_the_parts_shows_the_acceptance_checklist` | `set_devbook_references` on the parts answers passed and failed with `failedStep` 1; the task's checklist is headed *Acceptance · scenario parts*, counts *1 of 2 passing · not proved*, and each row reads *place-an-order · date*, the failed one ending *· step 1*. |
| `A_verify_stage_shows_its_scenario_evidence_and_screenshots` | A run whose Verify stage sent `evidence` and `scenarios` counts *1 of 2 passing* on the stage, and its panel lists the parts and, under Screenshots, the scenario as Failed with `cart-filled.png` and `fail.the-order-is-placed.png`, the second marked *Failure screenshot*. |

`Journeys/ReadAJourneysPublishedEvidenceJourney` — the spec of the devbook journey
`.devbook/domain/devbook/scenarios.md#read-a-journeys-published-evidence`, marked
`[Journey(address, signature)]` with a `Shot("<label>")` per `shot:` label, so devbook's
`check.mjs` covers it. One test walks the four parts on the desktop harness at 1440 × 900,
in a Devbook window on `backlog`: the scenarios page shows the run published on `evidence/main`, a shot
names that evidence commit, a requirement carries a *passed* proof mark from the trace
table there, and a finished delivery run whose worktree was deleted draws its Verify
screenshots *From evidence @… on evidence/main*. It reads this journey's own previous run,
so its first walk in a repository fails parts 1, 2 and 4 until that walk is published
(`.agents/skills/journey-run.md`, `.agents/skills/publish-evidence.md`). The harness reads
that evidence from GitHub through `gh`, so it needs a `gh` that can read `backlog`: a
signed-in login, or, as the nightly's e2e job gives it, a `GH_TOKEN` holding the
workflow's own token. A failed part is recorded and the walk goes on; the test fails after
the run is written.

`TabsKeyboardTests` — the shared Tabs strip under a real keyboard on the storybook's
Layout page (`ui-storybook`, `/layout`). It needs only `ui-storybook` and writes nothing:

| Test | Proves |
| --- | --- |
| `Two_fast_arrows_move_two_tabs` | At 1440 × 900, two ArrowLefts pressed back to back from History land on Read with the focus, five rounds out of five. |
| `A_tab_the_keyboard_moves_to_is_wholly_in_view` | At 390 × 844, in *A strip narrower than its tabs*, each tab ArrowRight reaches, then Home, End and ArrowLeft, has the focus and sticks out of the strip by less than 1 px. |
| `A_tab_in_a_row_that_scrolls_around_the_strip_is_wholly_in_view` | The same walk in the story's second strip, where the row around the tabs and a trailing link scrolls rather than the tablist — as the dashboard's and the tools pane's do. |

`SyncDirectionKeysTests` and `StageChipsTests` prove the design requirements of
`.devbook/design/accessibility.md` and `.devbook/design/effort-and-mode-chips.md` on the
storybook, one test per scenario, each listed under its requirement's `tests`. They open
the page through `Storybook`, need only `ui-storybook`, and write nothing:

| Test | Proves |
| --- | --- |
| `An_arrow_states_its_direction` | On `/devbook/state`, ArrowRight on the inheriting sync picker states `push`, raises one pick, and leaves the focus on the picker. |
| `A_held_arrow_states_once` | ArrowUp held through four repeats states `report` and raises one pick. |
| `A_modified_arrow_is_not_the_picker_s` | Alt, Ctrl, Shift and Meta with ArrowLeft raise nothing; the plain ArrowRight after them is the one pick. |
| `Effort_not_recorded` | On `/session-list`, *A stage list*'s Scope row, which recorded no effort, holds no effort chip and no "unknown". |
| `Effort_recorded` | Implement's row holds one effort chip reading `high` in the `high` treatment. |
| `Modes_compared_without_colour` | With the page in greyscale, inline has no outline, delegate a solid one, fork a dashed one, and gate is the one filled box: four distinct shapes. |
| `Mode_named_for_assistive_technology` | The delegate chip is an image named "delegate: Handed to a sub-agent". |

## The Devbook and the Brain

A window is a browser tab here, so a test reaches either one by its address (local ADR 0098 §9):
`ShowDevbookAsync(alias)` opens `/window/devbook` and presses that repository's chip, and
`ShowBrainAsync()` opens `/window/brain`. `OpenFromHeaderAsync(DevbookButton, "devbook")` presses
the main window's button instead and answers the harness in the tab it opened. A link followed to either one opens a new tab:
`FollowRepoLinkAsync()` answers the harness in it.

## Running

Docker must be running: the setup starts the Cosmos and storage emulators with the rest of
the AppHost, and waits up to ten minutes for them. This worktree's AppHost must **not**
already be running — the setup refuses rather than start a second instance one `--apphost`
would answer for. Stop it first, or set `BACKLOG_E2E_ATTACH=1` to run against it:

```powershell
aspire stop --apphost src\Aspire\Backlog.Aspire.AppHost\Backlog.Aspire.AppHost.csproj
```

Playwright needs a browser. Install the one it ships with once per machine (the build writes
`playwright.ps1` beside the test assembly):

```powershell
pwsh tests\Backlog.EndToEndTests\bin\Debug\net11.0\playwright.ps1 install chromium
```

Or skip the download and use an installed browser with `BACKLOG_E2E_BROWSER_CHANNEL`
(`msedge`, `chrome`). Then run:

```powershell
$env:BACKLOG_E2E = '1'
dotnet build tests\Backlog.EndToEndTests
dotnet test --project tests\Backlog.EndToEndTests --no-build
```

| Variable | Effect |
| --- | --- |
| `BACKLOG_E2E=1` | Runs the tests; without it they skip. |
| `BACKLOG_E2E_ATTACH=1` | Uses this worktree's running AppHost instead of starting one, counts only errors logged during the run, and leaves it running. |
| `BACKLOG_E2E_BROWSER_CHANNEL` | An installed browser instead of Playwright's Chromium. |
| `BACKLOG_E2E_HEADED=1` | Shows the browser. |
| `BACKLOG_E2E_EVIDENCE` | Where evidence goes; default `.qa-workspace/e2e/`. |

A run takes a few minutes to start the AppHost and about two once it is healthy; `BrainTests`
alone about one and a half:

```powershell
dotnet build tests\Backlog.EndToEndTests
dotnet test --project tests\Backlog.EndToEndTests --no-build -- --filter-class Backlog.EndToEndTests.BrainTests
```

## Evidence

Each run writes `.qa-workspace/e2e/conference-day/<yyyyMMdd-HHmmss>/`, each Brain test
`.qa-workspace/e2e/brain-<scenario>/<yyyyMMdd-HHmmss>/` and the Settings test
`.qa-workspace/e2e/settings/<yyyyMMdd-HHmmss>/` and each scenario-evidence test
`.qa-workspace/e2e/scenarios-<tree|checklist|run>/<yyyyMMdd-HHmmss>/` with its screenshots,
and each journey walk `.qa-workspace/e2e/journeys/<journey>/<yyyyMMdd-HHmmss>/` with its
shots and `result.json`, which `tools/devbook/journey-run.mjs` turns into the journey's
`run.json` and PNGs beside its scenarios file (`.devbook/domain/devbook/scenarios/<journey>/`);
git ignores them all.
It holds:

- one **viewport** screenshot per checkpoint, numbered in order. There is no full-page
  capture: removing the scrollbar widens the container past the phone breakpoint;
- `run.log` — the agenda blocks set and the phone's clock, when `sync` went down and
  came back, the calls the phone sent after the restart, and every desktop sync result;
- `sync-structured-logs.json` — `sync`'s structured logs at Information and above;
- `errors.json` — every resource's Error logs. The test fails on any error that appeared
  during the run and that it did not declare.

The setup writes `.qa-workspace/e2e/run/<yyyyMMdd-HHmmss>/` after the last test:
`errors.json`, every resource's Error logs, and `errors.log`, the ones no test declared and
the declared ones with the reason beside each.

## What a run changes

- **`sync`** is stopped and started once; the finally block starts it again if a step
  fails while it is down, and leaves a running `sync` alone — starting a running
  resource restarts it, and every device then has to recover from the new key. Restarting it in Development generates a new signing key. Every device fetches
  a fresh token, so the Warning logs about rejected tokens are expected.
- **`mobile-web-harness`** is reset to a phone that was never paired: it is stopped,
  its `obj/local-development` credential, outbox database and staged talk-note files are
  removed, and it is started again. These files belong to this worktree only.
- **`desktop-web-harness`** gets the *Sync* feature turned on (kept per worktree) and is registered with the sync service if it was not already.
- **The desktop workspace is shared.** Every worktree on the machine uses the one
  `Backlog.Debug` folder, so the captures, the tasks and the archived note stay there.
  Each run stamps its own `MMdd-HHmmss` token on every title and asserts only on rows
  carrying it. The Tasks view's filters are the workspace's too, so the test sets My Day,
  *All* and the scope chips itself rather than trusting what the last session left.
- **Agenda times are taken off again.** The Now card goes to the open timed task whose
  block holds the time and starts first, so a block left in the shared My Day would beat
  the next run's. The test starts its block as early as it can (the first quarter hour
  after now less 110 minutes) and, pass or fail, clears both agenda times at the end.

- **The Brain folder is never the person's.** Each test that opens a
  `BrainScenario` remembers the folder
  Settings › Storage holds — the harness keeps it per worktree, in
  `obj/local-development/brain.settings.json` — points it at a new folder under
  `%TEMP%\backlog-e2e-brain\`, outside every repository, and types the remembered folder
  back in afterwards, pass or fail. The temporary folder is then deleted; nothing is
  written into the remembered one. The Brain's search database for each temporary folder
  stays in the app's storage (`devbook-cache`), as for any folder the Brain has used.
- **`BrainTests`** leave a routed
  `Standup <token>` item in the shared Inbox. Each one clears the remembered scope as it
  ends. `The_scope_survives_a_restart_with_the_brain_as_its_anchor` stops and
  starts `desktop-web-harness` once. The class runs in a collection of its own with
  parallelization off, so no other test drives the harness meanwhile.
- **Three `BrainTests` file their own tasks**, so they pass in an empty workspace: the
  scope test two, the task-link test one, and the open-and-close test thirty, enough for
  the list to scroll. `BrainScenario.FileTasksAsync` files them through `/mcp`
  (`create_item`) as `Brain scenario <token> task <n>`, and the scenario deletes each one
  with its own Delete afterwards, pass or fail.

- **`ScenarioEvidenceTests` register a repository** in the shared registry, the way a
  person does: the alias `scenarios-e2e` for `JSdotNet/backlog-scenarios-e2e` is typed
  into Settings › Repositories, its clone directory set to a copy of the fixture under
  `%TEMP%\backlog-e2e-scenarios\`, and it is removed again with *Remove repository*, pass
  or fail — and first, should a crashed run have left it. The registry is never written
  by hand. A removal is kept in the registry, and travels to paired devices, as any
  person's would.
- **The checklist test files a task** through the harness's `/mcp` (`create_item`,
  `set_devbook_references`) titled `Place an order <token>`, and deletes it with its
  own Delete afterwards.
- **The run test turns on *Sessions*** (kept per worktree) and starts a run through
  `/mcp` (`start_run`, `update_stage`) for the fixture copy's folder. The surface files
  it under `~/.claude/backlog/<folder>-<hash>/`; the test deletes that folder afterwards,
  pass or fail — its name starts with the copy's own, so no other worktree's runs are
  touched.

- **`TogglePressTests`** put *Sessions* back as they found it, remove `scenarios-e2e` as above,
  and archive the `Tick a step late <token>` task they filed through `/mcp`, pass or fail. Their
  phone is reset and paired as in a conference day, and *Sync* and *Notifications* stay on.

- **The journey walk reads GitHub and files a run.** It force-fetches
  `refs/remotes/origin/evidence/main`, so it needs network access to the repository. Its
  fourth part turns on *Sessions* (kept per worktree), files a finished `flow-code` run for
  `JSdotNet/Backlog` through `/mcp` for a folder under `%TEMP%\backlog-e2e-journey-*`,
  deletes that folder, and afterwards deletes the run folder the surface filed under
  `~/.claude/backlog/<folder>-<hash>/` and puts Sessions' Show back, pass or fail.

## Known behaviour it works around

- **Blazor Server prerenders.** A field filled, or a button clicked, before the circuit
  attaches is lost. `Interactive` repeats the action until the page shows it took. A toggle is
  pressed once instead, after the harness's `WaitUntilInteractiveAsync`: a second press would undo
  the first. That wait opens and closes the desktop's update window, or the phone's update sheet;
  on the desktop, call it before opening a popover, which takes the next press outside it.
- **The harness's outbox runs server-side**, so switching the browser offline does not
  cut it off. The test stops the `sync` resource instead, and raises the page's `online`
  event when it is back, which is what a real phone does on reconnect.
