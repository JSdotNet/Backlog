---
name: weekly-cost-analysis
description: 'Report what the delivery runs on this machine cost over a window, across every repository and grouped by repository first, from the token usage the backlog MCP server measured — by model, stage and sub-agent, ranked on the uncached figure — and name the changes that would save the most. Use when: what did the runs cost, token spend this week, cost spike, which repository or agent burns the most tokens.'
---

# Weekly cost analysis

Open and shape the reply per `../../resources/skill-reply.md`.

Every figure comes from the `backlog` server's `list_run_usage`: never estimate, interpolate or
read `get_run` for figures (it leaves them out). No `backlog` server, or no run in the window →
say so, stop. Writes nothing and changes no repository; the report is the session's last message.

Inputs: window `7` days (default) or an ISO range `YYYY-MM-DD:YYYY-MM-DD`, both days included;
format `summary` (default, the top tips) or `full`; tips `5` (default), kept across every repository.

## Workflow

1. **Retrieve.** `list_run_usage` with `days`, or `from` and `to`: every run started in the window,
   each placed in a repository or none, with `repositories` totals. A refusal → report it, stop.
2. **Last window.** A second call, whole days: `from` the answer's `from` less the window's length,
   `to` the day before the answer's `from`; keep only its `repositories`. After a `days` window the
   footer says the change is approximate by part of a day.
3. **Unreadable.** Each name in `unreadable` is a run folder whose run is missing: say so in *Run*.
4. **Rank** per repository, the unplaced runs last as one group, on `uncachedTokens` (input, cache
   writes, output). The headline `tokens` re-counts the cached prompt every turn: show it, never rank on it.
5. **Aggregate** each repository's runs:
   - per model from `models`: a `reported` model's share is of the reported models' uncached sum;
     a `named` model has no figures, is listed as ran and gets no share;
   - per stage from `stages`, per delegated agent from `subAgents`, and runs with `compactions` above zero;
   - a run with a null `total` recorded no usage: count it as a run with no figure, never as zero.
6. **Drivers.** The largest model share, the costliest stage and agent, the run a stage pushed past
   its window, and a stage meant to be delegated (Build & Test and Verify by default) with a zero
   delegated share.
7. **Actions**, one *Needs you* row each: a cheaper model in an agent's `## Model` section for
   low-complexity work, a costly skill's prompt trimmed, an inline stage delegated, or a handoff
   resuming from persisted state instead of a restart. Name the file as its repository spells it;
   one not checked out here, without a path.
8. **Report** in `assets/cost-analysis-shape.md`, one section per repository, largest uncached total first.
