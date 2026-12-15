---
name: mark-session
description: How a Backlog skill a person keeps running under /loop marks its own Claude Desktop session on its first unpaused turn — titled with its icon and ALL CAPS name, filed under the sidebar section Agents, pinned — so the sidebar sets it apart from task sessions. Claude Desktop only; herdr has no such tools and never marks.
---

# Mark the session

A skill a person keeps running under `/loop` marks its Claude Desktop session on its first unpaused turn, never on a later tick. Its title is its row in the table of `backlog-tools/resources/standing-session.md`.

1. **Title** it `<icon> <NAME>`, its row's title, with the app's session-title tool on `self`.
   The title already reads that → skip.
2. **File** it under the sidebar section `Agents`: take it from the app's section list, else
   create it, then move `self` there.
3. **Pin** it with the app's pin tool on `self` — after filing, since a move unpins.

- A tool the host lacks, or one the person declines → skip that step, say so once, go on.
  Marking never holds up the tick's own work.
- Never mark a session the skill did not run in, and never mark it again once the person
  retitled, unpinned or moved it: that is their answer.
- A paused turn marks nothing (`backlog-tools/resources/standing-session.md#check-in`); the first unpaused one does.

A skill of another plugin marks only when `backlog-desktop` is loaded in its session — its
skills are listed — and skips the mark silently otherwise, as under herdr.
