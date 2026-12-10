# Task

```meta
type: scenarios
related: [.devbook/domain/work/requirements.task.md, .devbook/domain/work/features.task.md]
```

The end-to-end journeys of the task.

## Fill a plan and tick its work off

```meta
type: scenario
related: [.devbook/domain/work/features.task.md#plans-view, .devbook/domain/work/features.task.md#sub-items-and-steps, .devbook/domain/work/features.task.md#archive-and-lifecycle]
```

A person working a plan in the desktop app selects it on the plan rail, adds the next piece of
work to it, writes that work's first step, and ticks entries off and back on as the work moves.
The Tasks list is where the backlog is kept, so if a plan cannot be filled and finished here the
product has no work to manage.

### The selected plan shows its work left

- **Given** a plan with two ready entries of 2 and 3 points
- **When** the person selects the plan on the rail
- **Then** Next lists both entries
- **And** the plan's heading reads "0 of 2 · 5 pts left"

![The selected plan with its two ready entries and its progress](shot:plan-selected)

### A new entry joins the plan

- **When** the person makes a new entry from New entry and names it
- **Then** the entry carries the plan's tag
- **And** the plan lists it

![The new entry listed under the plan and open beside it](shot:entry-joins-plan)

### The new entry gets its first step

- **When** the person types a `##` heading at the end of the entry's body
- **Then** the entry holds one pending step with that title

![The entry's body holding the step it was given](shot:step-typed)

### Ticking an entry off finishes it

- **When** the person ticks the box of a ready entry
- **Then** the entry is Done
- **And** the open entry is still the new one
- **And** the plan's heading reads "1 of 3 · 3 pts left"

![The plan with one entry done and its progress moved](shot:entry-ticked-off)

### Unticking a done entry puts it back

- **When** the person opens the plan's done line and unticks the done entry
- **Then** the entry is Ready under Next again
- **And** the plan's heading reads "0 of 3 · 5 pts left"

![The unticked entry back under Next](shot:entry-unticked)
