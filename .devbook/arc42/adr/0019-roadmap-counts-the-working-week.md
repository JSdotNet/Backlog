# ADR 0019: The roadmap counts the person's working week in hours, date by date, and the week travels with the pace

```meta
date: 2026-10-03
related: [".devbook/arc42/adr/0013-imported-plan-is-a-roadmap-item-laid-out-by-import.md", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/domain/work/context.md#story-points-a-week", ".devbook/domain/work/features.plan.md#placing-a-plan-in-time", ".devbook/domain/work/features.plan.md#carrying-the-pace-with-the-person", ".devbook/domain/work/features.plan.md#reading-the-near-term-closely", ".devbook/domain/work/domain.md#working-week", ".devbook/domain/work/dependencies.md", ".devbook/domain/work/context.md#working-week", ".devbook/domain/insights/features.md#personal-productivity-dashboard", ".devbook/domain/insights/features.md#personal-productivity-dashboard", ".devbook/domain/sessions/domain.md", ".devbook/domain/sessions/domain.session-log.md#activity-window", ".devbook/domain/work/domain.md#day-override", ".devbook/domain/work/domain.md#working-stretch", ".devbook/domain/work/domain.md#actual-hours", ".devbook/domain/work/features.plan.md#blocking-and-unblocking-a-day", ".devbook/domain/work/features.plan.md#setting-days-off-in-a-list", ".devbook/domain/insights/features.md#hours-worked", ".devbook/domain/insights/domain.md#office-hours"]
c4: [backlog.desktop.work]
c4-touches: [backlog.desktop.insights, backlog.desktop.sessions, backlog.cloud]
```

The roadmap places an effort-sized window by counting the person's working
hours forward from its start, and measures a pace over the same hours. The
working week is a weekly pattern plus day overrides: dates the person blocks or
unblocks on the roadmap axis. The pace stays story points a working week. The
working week and its overrides travel between paired devices inside the
`planning-pace` document, so every device draws the same bars. A day or week
head that has begun shows the hours the person actually worked, and a head still
to come shows the hours planned. Those actual hours are working stretches built
from the person's own turns in agent sessions. The Dashboard splits them into
hours inside and outside office hours.

## Status

```meta
```

On 2026-12-03 the counting rules, the axis and dialog layout, the stretch
definition and the office-hours split moved to Work's and Insights' chapters
named in each section below; this local record keeps the architecture only.

Proposed, 2026-10-01, by the flow-spec run that drafted it, awaiting the
repository owner at the Personal Validation gate. The weekly pattern of
2026-10-01 is built and merged (PR #935). The revision of 2026-10-03 below is
not built yet.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one.

The owner asked on 2026-10-01: "Can we include work hours in the week and day
column, to adjust measured effort? Can we take out days we do not work, to adjust
estimate?" They settled five choices. They are inputs here, not open questions.

Revised 2026-10-03, in place while the record is still proposed. The owner asked:
"I want to control some of this from the header. Allow me to block a day,
weekends default blocked, but I can unblock. Calculate actual working hours from
session and tasks." They settled three more choices in chat, two more at the
review of this revision, and reversed the choice on holidays. The owner revised
the definition of actual hours at the implementation's Personal Validation, the
same day. Agent-active time had counted 13.1 hours on Tue 29 Sept, mostly 238
overnight subagents of one orchestrating session. The owner said: "I was working
when I started session or gave followup prompts". They chose to join prompts
less than 30 minutes apart into one stretch, and to build it in the same pull
request.

The owner reviewed the amendment on 2026-10-03 and asked for four changes. None
is built yet. A blocked date now looks exactly like a weekend column, and its
toggle no longer looks like a button (§4). A Days off dialog on the Roadmap
toolbar lists every override and adds a range of days off (§4). Each head shows
one hours figure, behind an "Hours" switch: actual hours on a begun column,
planned hours on a column still to come (§4, §6). A new "Hours worked" part on
the Dashboard splits the actual hours into inside and outside office hours (§7).
This review drops the "6.2 / 8.5h" form that the earlier round settled.

Revised again on 2026-10-05, after the stretches were built. The owner said: "I
have been working many days from before 9:00 till sometimes 2:00. that is not
visible in the current calculations." The figures matched the transcripts, so
the rule was the cause. Three choices changed the rule (§6). The 30-minute pause
is measured from the end of the agent's answer, not from the prompt before it.
Stretches of different sessions less than 30 minutes apart join. A working day
runs from 04:00 to 04:00 local, so an evening past midnight counts on the day it
began. At the Personal Validation of that change the owner asked: "Can we add a
report somewhere for the working hours for a week, so that I can check the
calculations?" They chose a report opened from a roadmap head (§6).

| Choice | Settled as |
|---|---|
| What placement and measured pace count | **The working week, in hours.** A window counts working hours forward and skips days and hours not worked. |
| The unit of the pace | **Story points per working week.** A week is the hours of the person's working week. |
| Where the working week lives | **It travels with the pace**, inside the synced `planning-pace` document. There is one working week per person. |
| The roadmap axis | **Day and week heads show their working hours**, and days not worked are shaded. Columns stay even. Since the review of 2026-10-03, one figure per head behind a switch (§4). |
| Holidays and one-off days off | **In scope since 2026-10-03.** A person blocks or unblocks a single date from the axis, or sets dates in the Days off dialog (§4, §5). On 2026-10-01 this was out of scope. |
| How per-date blocking is reached (2026-10-03) | **A design pass first**, this revision, then the build. |
| What "actual hours" means (2026-10-03) | **The person's working stretches**, built from their own turns (§6). |
| Joining turns into a stretch (2026-10-03) | **Turns less than 30 minutes apart join** (§6). Since 2026-10-05, measured from the end of the answer. |
| Where date overrides live (2026-10-03) | **They travel with the pace**, inside `workingWeek` (§3). |
| When a toggle moves bars (2026-10-03) | **At once**, as a change to the working week in settings does (§4). |
| A past day not worked with activity (2026-10-03) | **Its actual hours**, such as "2.0h" (§6). |
| How a blocked date looks (review, 2026-10-03) | **Exactly like a weekend column** of the pattern, with the same colours and hatching. The toggle is a real button styled as the head, with a subtle override marker (§4). |
| Where overrides are listed and ranges set (review, 2026-10-03) | **A Days off dialog**, opened from a "Days off" button on the Roadmap toolbar. The weekly pattern stays in Settings (§4). |
| The hours figure on a head (review, 2026-10-03) | **One figure, behind an "Hours" switch** that is on by default and kept per device. A begun column shows actual hours, a column still to come shows planned hours. A head never shows both (§4, §6). |
| A begun column whose actual hours cannot be read (review, 2026-10-03) | **Shows nothing**, rather than the planned hours (§6). |
| Hours inside and outside office hours (review, 2026-10-03) | **An "Hours worked" part on the Dashboard**, presentation only (§7). |
| Where the 30-minute pause is measured from (2026-10-05) | **The end of the agent's answer**, so reading the answer counts (§6). |
| Moving between sessions (2026-10-05) | **Stretches of any two sessions less than 30 minutes apart join** (§6). |
| Where a date ends (2026-10-05) | **At 04:00 local**, so work until two in the morning counts on the evening's date (§6). |
| How the person checks a figure (2026-10-05) | **An hours report opened from a begun head's hours**: the week's working days and the stretches behind each (§6). |

This record **amends** ADR 0013 ruling 4, which drew a window in calendar days
because "Roadmap models no working week". It also **amends** ADR 0018 §2, which
kept the working week on the device because "nothing in placement reads it".
Since 2026-10-03 it also **amends** ADR 0005's session whitelist, which stood at
nineteen fields: the replicated activity record gains a twentieth, the instants
of the person's human turns (§6). Instants only, never a word of the turn. All
three records carry a dated note pointing here.

## Context

```meta
```

**The working week already exists, and only the dashboard reads it.**
`WorkingHours` in `Backlog.SharedKernel` holds seven independent days. Each day
is worked or not, and has its own start and end. `WorkingHoursSettingsStore`
keeps it per device in `working-hours.json`. The default is Monday to Friday,
09:00 to 17:30, which is 42.5 hours. Today it only outlines hours on the
dashboard's hour grids
([Working week](../../domain/work/context.md#working-week)).

**Placement counts calendar days.** A window's length is effort × 7 ÷ the pace,
rounded up, in calendar days (ADR 0013, Deviations of 2026-09-25). A pace of 5
points a week spreads 5 points over 7 days, weekends included. A person who
works five days reads every bar as too short for the days they will actually
work, and an item that starts on a Saturday seems to have started.

**A measured pace already counts whole weeks.** Every stretch (2, 4 or 8 weeks)
is a run of whole seven-day weeks. Any seven consecutive days hold each weekday
exactly once. So a stretch of N weeks always holds N working weeks of hours,
whatever the pattern is.

**The pace already travels, and the plan with it.** ADR 0018 replicates the plan
as a `roadmap-plan` document and the pace as a `planning-pace` document. It kept
the working week behind because placement did not read it. Once placement reads
it, the reason ADR 0018 gave for the pace applies to the week too. Two devices
with different weeks would redraw the same `effort`-placed items to different
dates, and the plan would change hands on every load.

**A weekly pattern alone falls short.** A day of leave, a public holiday and a
Saturday the person chose to work all differ from the pattern for one date only.
The pattern counts a holiday as worked and a worked Saturday as off, so a bar
over either is wrong by a day. The owner also wants to see the hours actually
worked beside the hours planned. The roadmap shows only the plan.

**A day column has room for one figure.** At the default width a day column is
about 32 pixels wide, so "8.5h" fits and "6.2 / 8.5h" does not. Two stacked
figures crowd the head, and the reader must work out which line is which.

**Agent-active time is not the person's time.** The dashboard measures when
agents were active, subagents included. On Tue 29 Sept it counted 13.1 hours,
mostly 238 overnight subagents of one orchestrating session. The person works
when they start a session or give a follow-up prompt. Only their own turns say
when that was.

## Decision

```meta
```

### 1. An effort window counts working hours

```meta
```

A window sized by effort counts the person's working hours forward from its
start, date by date, skipping what is not worked; the hours needed are effort ×
H ÷ pace, H being the weekly pattern's total. The counting rule, its default span
and its edge cases are Work's:
[Placing a plan in time](../../domain/work/features.plan.md#placing-a-plan-in-time),
[Working Week](../../domain/work/domain.md#working-week) and the requirements it links,
[An effort window counts the overrides](../../domain/work/requirements.plan.md#requirement-an-effort-window-counts-the-overrides)
among them. What this record fixes is that placement reads the working week at
all, which is what makes §3 necessary.

### 2. The pace stays story points per working week

```meta
```

The stored pace keeps its value and its unit, points a week, so no synced or
typed value migrates; a week now means the hours of the working week. How a
measured pace counts the hours in its stretch is
[Story points a week](../../domain/work/context.md#story-points-a-week) and
[A measured pace counts the hours in its stretch](../../domain/work/requirements.plan.md#requirement-a-measured-pace-counts-the-hours-in-its-stretch).

### 3. The working week travels inside the `planning-pace` document

```meta
```

The `planning-pace` document of ADR 0018 §2 gains one key, `workingWeek`. It
holds the seven days, each with its working flag, start and end. Times use the
`HH:mm` spelling `working-hours.json` already uses. It travels under the
document's one `updatedAt` stamp and the same last-write-wins rule. A working week
changed on one device therefore reaches the other with the pace.

`workingWeek` also holds an `overrides` array, one entry per date that differs
from the pattern:

```json
"overrides": [
  { "date": "2026-10-09", "worked": false },
  { "date": "2026-10-10", "worked": true }
]
```

The array travels under the same `updatedAt` stamp, with last write wins. A
toggle on the axis stamps the pace document, as a settings change does. The
device copy `working-hours.json` carries the same array.

There is **one working week per person**. The roadmap and the dashboard's hour
grids read the same value. A change on the settings screen writes the device's
`working-hours.json` and the pace file's `workingWeek` together, and stamps the
pace file. A pulled document that carries `workingWeek` replaces both, at the
inbound stamp. So `working-hours.json` stays as the device's copy, always equal
to the last value the device held, and the dashboard keeps reading it.

**An absent key has a defined reading**, within ADR 0006's terms for an additive
key. A pace file or document without `workingWeek` reads the device's own
`working-hours.json`, or the default week when that file is missing. A
`workingWeek` without `overrides` reads as no overrides. The device writes the
keys on its next change to the pace or the working week, and pushes them then. A
device that never set a pace still sends nothing, as ADR 0018 §3 says.

An older build narrows the document when it saves a pace change, because it
writes only the keys it knows. A newer device that pulls that document keeps its
own copy of the week, because an absent key reads `working-hours.json`. Bars
can differ between the two devices until the older build is upgraded. A build
that knows `workingWeek` but not `overrides` rewrites the week from its own model
and drops the array. That is the same narrowing, one level down.

Nothing prunes overrides in this change. A past override is history that the
measured pace reads.

### 4. The roadmap axis shows the hours and toggles a date

```meta
```

The axis heads, the Hours switch, the day-head toggle and the Days off dialog are
Work's screen rules:
[Reading the near term closely](../../domain/work/features.plan.md#reading-the-near-term-closely),
[Blocking and unblocking a day](../../domain/work/features.plan.md#blocking-and-unblocking-a-day) and
[Setting days off in a list](../../domain/work/features.plan.md#setting-days-off-in-a-list). The
architectural part: the "Hours" choice is a per-device preference sync does not
carry, and the dialog writes the overrides through the same port as the head
toggle, so both travel by §3.

### 5. A date override changes one date

```meta
```

The working week is the weekly pattern plus day overrides, one per date that
differs from it ([Day Override](../../domain/work/domain.md#day-override)). H stays the
pattern's total, so an override never changes a pace's unit.

### 6. Begun heads show the hours actually worked

```meta
```

A begun head shows the person's actual hours. What counts is Work's
[Working Stretch](../../domain/work/domain.md#working-stretch) and
[Actual Hours](../../domain/work/domain.md#actual-hours), built from Sessions'
[human turns](../../domain/sessions/domain.md#human-turn); the head and the
hours report are
[A head that has begun shows its actual hours](../../domain/work/requirements.plan.md#requirement-a-head-that-has-begun-shows-its-actual-hours)
and the requirements after it. The actual hours are presentation only: they move
no bar and change no pace.

```mermaid
flowchart LR
    A["Roadmap axis"] --> B["Port in Backlog.Modules.Roadmap.Abstractions"]
    C["Adapter in Backlog.Infrastructure.FileSystem"] -. implements .-> B
    C --> D["Sessions: activity source, with each session's human-turn instants"]
    D --> E["Replicated activity record from paired machines"]
```

Roadmap reads them through a port in `Backlog.Modules.Roadmap.Abstractions`. An
adapter in `Backlog.Infrastructure.FileSystem` answers it over Sessions'
agent-activity source and cache. `RoadmapItemRollupService` is the precedent: an
adapter there already takes `IAgentSessionSource`. No module references another
module.

Sessions' activity source gains each session's human-turn instants. Sessions
reads them from the transcript and carries them in the replicated activity
record, so sessions on paired machines count too. A session kind whose
transcript does not record who made a turn, such as Copilot, contributes no
human turns until its transcript can say so.

The read is asynchronous, and the axis draws it after the plan. When it fails,
or the Sessions context is off, a begun head shows no figure, and a head still to
come keeps its planned hours. A begun head never falls back to the planned
hours, because a reader takes a figure there as hours worked.

### 7. The Dashboard splits the hours worked by office hours

```meta
```

The Dashboard's "Hours worked" part splits the actual hours by office hours; the
rule is Insights'
[Hours worked](../../domain/insights/features.md#hours-worked) and
[Office Hours](../../domain/insights/domain.md#office-hours). It is presentation
only.

```mermaid
flowchart LR
    A["Hours worked part"] --> B["Port in Backlog.Modules.Dashboard.Abstractions"]
    C["Adapter in Backlog.Infrastructure.FileSystem"] -. implements .-> B
    C --> D["Sessions: working stretches"]
    A --> E["Working week with overrides, the shared kernel's value"]
```

The part reads the stretches through a Dashboard port. An adapter in
`Backlog.Infrastructure.FileSystem` answers it over Sessions, as
`AgentActivityAssistantActivitySource` already answers the Dashboard's
`IAssistantActivitySource`. It reads the working week, overrides included, as
the shared kernel's value. No module references another module.

The dashboard's hour grids keep reading the weekly pattern only (§5). This part
is the one dashboard surface that reads the overrides.

## Consequences

```meta
```

Positive:

- **A bar reads in the days the person actually works.** On the default week, 5
  points at 5 a week fill Monday to Friday, and the bar ends on a Friday.
- **A holiday or a week of leave lengthens a bar**, once the person blocks the
  dates on the axis. A worked Saturday shortens one.
- **A pace keeps its meaning.** The same number means the same amount of work in
  a working week. A measured pace keeps its figure over a stretch with no
  override, and reads truer over one with leave in it.
- **Every device draws the same bars**, because the week and its overrides that
  size them travel with the pace and the plan.
- **The dashboard and the roadmap agree on the week.** A person sets it once.
- **The plan meets the record.** A begun head shows the hours worked, and a head
  still to come shows the hours planned. The tooltip holds both.
- **A head stays readable at the default width**, because it carries one figure.
  A person who wants the axis quiet turns the "Hours" switch off.
- **A holiday is set in one go.** The Days off dialog blocks a whole range, and it
  reaches the dates inside week columns that have no toggle of their own.
- **A day off reads as a day off.** A blocked date looks like a weekend, so the
  axis shows at a glance which days are not worked.
- **The person sees when they worked.** The Dashboard shows how much of their time
  fell outside office hours, on days off included.
- **The record counts the person, not the machine.** Overnight subagents,
  scheduled sweeps and automated sessions add no hours, so a day reads as long
  as the person actually worked it.

Negative:

- **Bars get longer.** A pace of 5 points a week used to span 7 calendar days and
  now spans 5 working days, which is a full calendar week plus any days off
  inside it. The default pace of 7 used to mean one point a day. It now means 7
  points per working week, about 1.4 points per worked day on the default week.
  Nobody's typed number changes, but every `effort`-placed bar moves at the next
  load.
- **A toggle moves bars.** Blocking or unblocking a date inside a window re-places
  every `effort`-placed item after it, on every paired device.
- **A measured pace moves when a past date is toggled.** Blocking a past day
  changes the hours in the stretch, so the measured figure changes with it.
- **The working week becomes the person's, not the device's.** A person who
  works different hours on two machines can no longer say so. The owner chose
  identical bars over that.
- **An older build can strip the keys.** Until every device is upgraded, a pace
  saved on an older build drops `workingWeek`. A build that predates overrides
  drops the `overrides` array. Newer devices then fall back to their own copies.
- **The whole-week skip in the placement walk must know about overrides.**
  `WorkingHours.LastDayOf` skips whole weeks first. With overrides, a skipped
  week may not hold H hours, so the skip must stop at the first override.
- **Roadmap gains a read of Sessions.** The actual hours need a new port and
  adapter, and the axis renders twice: once for the plan, once for the actual
  hours.
- **Dashboard gains a read of Sessions' stretches too.** The "Hours worked" part
  needs its own port and adapter, beside the Roadmap one, over the same
  stretches.
- **The axis no longer sets plan beside record.** A begun head shows only the
  hours worked. A reader who wants to compare them with the plan opens the
  tooltip or the Dashboard.
- **A begun head can be empty.** When the actual hours cannot be read, or the
  Sessions context is off, begun heads show no figure at all.
- **A blocked date and a weekend look alike.** Only the subtle override marker
  tells a day of leave from a pattern day off.
- **The "Hours" switch does not travel.** It is a device preference, so two
  devices can show the axis differently.
- **Sessions carries more.** Its activity source and the replicated activity
  record gain each session's human-turn instants, read from the transcript.
- **Work outside a session that records its turns reads as no hours.** A session
  kind whose transcript does not say who made a turn, such as Copilot,
  contributes no human turns. Work done only in such a session reads as no
  actual hours. Work done outside any agent session reads as none too.
- **A long pause splits a stretch.** Reading or thinking for 30 minutes or more
  after the reply has ended, with no prompt in any session, is not counted.
- **A date is a working day, not a calendar day.** Work between midnight and
  04:00 counts on the date before. A roadmap head for today therefore gains
  nothing until 04:00.
- **The working week is set in Productivity's settings and carried by Roadmap's
  document.** Two contexts now share one value. The value type was already the
  shared kernel's, so no model is copied, but a change to its shape touches both.
  The overrides are set on Roadmap's axis and in its Days off dialog instead, so
  the value is edited in two contexts.

Neutral:

- The time axis is unchanged. Columns stay even, so a drag, a snap and the
  keyboard moves keep their step.
- `planning-velocity.json` gains one additive key with a defined absent reading,
  and that key gains an additive array. Both are within ADR 0006's terms, as
  ADR 0018 already notes for its stamp.
- The sync service does not change. It still never looks inside the document.
- The override set grows over the years. At a few dozen dates a year, it stays
  small enough to carry whole in every push.
- The dashboard's hour grids keep reading the weekly pattern alone. The new
  "Hours worked" part reads the overrides, so the two can disagree about a
  blocked weekday: the grid outlines its hours, and the part counts them outside.

## Rejected

```meta
```

- **Keeping the working week per device.** The same plan would draw different
  bar lengths on two PCs, and each device would save its own dates as the newer
  plan. This is the loop ADR 0018 closed for the pace. The owner rejected it.
- **Keeping overrides per device.** The bars would differ between devices in the
  same way. Overrides travel with the week instead.
- **Narrowing the columns of days off.** The axis would become uneven, and a drag
  of the same distance would move a bar by a different number of days. The owner
  rejected it.
- **Redefining the pace as points per working day or per hour.** Every typed and
  synced pace would change its meaning, and the person would have to retype it.
- **Counting working days instead of hours.** It cannot tell a short Friday from
  a full Monday, which the seven independent days exist to express.
- **A separate holiday calendar.** It is a second model to learn and a second set
  of dates to keep. The Days off dialog writes the same overrides as the axis
  toggle, so a range of days off is still one set of dates.
- **A list of overrides in Settings.** The owner chose a dialog on the roadmap,
  where the person sees the bars move as they set the dates.
- **Both figures in one head**, such as "6.2 / 8.5h", inline or stacked. It is
  unreadable at the default width of a day column.
- **Falling back to the planned hours when the actual hours cannot be read.** A
  figure on a begun head reads as hours worked, so a planned figure there would
  misreport them.
- **Counting the days a task started or completed as hours worked.** Tasks carry
  only dates, never hours. A date cannot give a count of hours.
- **Counting a session from its first to its last event.** That span counts every
  idle gap inside it, the overstatement the dashboard already left behind.
- **Agent-active time, subagents included.** It counts machine work. It read 13.1
  hours on Tue 29 Sept, a day the person did not work that long.
- **Sessions' own active time only.** It still counts scheduled and automated
  sessions.
- **From a prompt until its reply only.** It misses the reading and thinking
  between prompts.
- **A fixed window after each prompt.** The length is arbitrary, and it is blind
  to long replies.

## Verification

```meta
```

The cases the implementing run tested are now Work's and Insights' requirements:
the working-week and placement ones in
[Work's plan requirements](../../domain/work/requirements.plan.md), and
[Hours worked](../../domain/insights/requirements.md#hours-worked). The sync
cases stay here:

1. **The working week travels.** Device A edits the working week and syncs.
   Device B pulls, its `working-hours.json` equals A's week, and it draws the
   same bars as A.
2. **An absent key reads local.** A pace document without `workingWeek` leaves
   the device's `working-hours.json` alone, and placement reads that file.
3. **Overrides travel and survive.** Device A blocks a date and syncs. Device B
   pulls, holds the same override, and a later pace change on B keeps it.
4. **An absent `overrides` reads none.**
5. **A replicated session's turns count**, through the replicated activity
   record.
