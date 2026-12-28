---
name: final-check
description: 'Check finished work once, at the end, in the session it was designed in: whether each promise in the artifacts this session made is in the landed code, then the plan through devbook''s plan-check, then each spec the work touched with its proof. Reports one numbered gap list and fixes only what the person accepts, through the repository''s gate. Use when: everything this session designed has landed, with or without a plan. DO NOT USE FOR: checking a plan in a session that made no artifacts (devbook:plan-check).'
disable-model-invocation: true
---

# Final check against this session's artifacts

Open and shape the reply per `../../resources/skill-reply.md`.

The artifacts are the yardstick; the plan comes second. This file exceeds the 40-line body budget
on purpose: every run needs the artifact review, and what it adds to each step of `plan-check`.

**Read plan-check first.** Find the `devbook` plugin's folder as `../../resources/plan-extension.md`
does under `## The plan format`, and read `skills/plan-check/SKILL.md` in it, never through the Skill
tool: only a person can start it. Its relative paths start at its own folder; skip its version line.
`devbook` missing, or older than 1.51.0 and so without that file → say this check needs 1.51.0 or
newer from the `jsdotnet-devbook` marketplace, and stop: every verdict rests on its rules for the
landed tip and for CI.

Follow its six steps in order, with the additions below. Where it speaks of the plan's steps and
there is no plan, read the work's pull requests. Edit and commit nothing before the person accepts
gaps. Never transition an entry or tick a check, not even then.

- **Step 1, plan.** First list the artifacts, then their promises, before opening any code.
  - **Artifacts:** every page or document this session published or revised, a design canvas, a mock-up
    or specification file. Take them from this session's publish calls and links; when earlier turns
    were summarized away, also from the artifact tool's own list, keeping those on this session's
    subject. Each is read back at its latest version, by its link, with the tool that published it: the
    person may have edited it, so never judge from memory or a scratch copy. Name one that cannot be
    read as not checked.
  - **Promises:** number what they say the result does — each behaviour, state, rule, name, and limit —
    with artifact and section. A rejected option, an open question, and a status report promise
    nothing; a plan's review page is the plan. When two disagree, the later wins.
  - **Pull requests:** before plan-check's searches, find a step's by the names in
    `../../resources/repository-conventions.md` and **Resume reads what exists** in
    `../../resources/execute-plan/assets/landing-modes.md`.
  - **Artifacts, no plan** → the work's pull requests stand in for the steps: those this session opened
    or that came from its branches. It opened none, as when other sessions built the design → search
    `gh pr list --state all` by the artifacts' subject, show what you found, and ask the person which
    belong. None found → the tip is the default branch, covered in CI by a full run at that commit; say so.
  - **A plan, no artifact** → go on, and say only the plan was checked. **Neither** → ask what to check
    against.
- **Step 3, compare.** Before the steps, judge every promise at the tip, whether or not a step named it,
  with `file:line`. With several tips, look at each and name the one that holds it. Name the step or
  pull request that carried it, or "no step".
  - *Implemented*, or *partial*, naming what is missing.
  - *Not landed*: not at a tip, and the pull request carrying it is open or closed unmerged. A promise
    with no such pull request and no code is *missing*.
  - *Changed since*: a later decision in this session or a chapter replaced it; cite that.

  More than fifteen promises → one fresh-context reviewer sub-agent per artifact, briefed with its
  promises and the tips, never with a verdict. Settle *changed since* here, over their verdicts: they
  cannot know this session's decisions.
- **After step 4, proof.** Where `.agents/skills/test-evidence.md` exists or `.devbook/config.json` lists
  `test-evidence` under `procedures.adopted`, trace the specs the work touched per `resources/proof.md`.
- **Step 5, report.** One report, one gap numbering:
  1. **Artifacts:** promise, artifact, verdict, carrier, `file:line`; then each artifact not checked.
  2. **Plan-check's report**, its gap table held back; without a plan, the pull requests and no step table.
  3. **Specs:** the table `resources/proof.md` describes; without `test-evidence`, one line that the
     repository has not adopted it, so no spec is traced.
  4. **Gaps:** one table over all three: each *partial* or *missing* promise or step, each finding across
     steps, each spec gap. A promise and a step missing the same thing are one gap. *Changed since* and
     *not landed* are none.

  Close with plan-check's one question, its offer to run the suite included.
- **Step 6, fix.** As plan-check says, each gap named with its artifact as well.
