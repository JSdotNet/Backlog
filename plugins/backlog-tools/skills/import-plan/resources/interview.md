---
name: import-plan-interview
description: The question rounds import-plan runs while writing a plan, so no step asks anything at run time.
---

# Interview

Ask with the host's question tool where it has one — several questions per round, each with the
options the source supports and a recommended one first — else as one numbered list in chat, and
wait for the answers. Ask only what the source and the target repository leave open; read the
repository before asking about it.

- **Round one, before drafting** — everything a prompt would otherwise stop to ask:
  - *Decisions*: each open question noted while reading, and each choice the work forces — an
    approach, a name, a scope edge, wording a user sees.
  - *Values*: inputs absent from the source and the repository — a version, an endpoint, an
    identifier, a date. For a secret, ask where the session finds it (a signed-in CLI, a
    user-secret, an environment variable), never its value.
  - *Access*: for work in an account, a service or on a machine, whether an AI session can be
    given a way in — a signed-in CLI, an MCP server, a test account, the running harness. Granted
    access becomes a `Setup:` sub-item of the prompt that uses it.
  - *Acceptance*: for each check the source leaves to a person, what a pass looks like, so a QA
    prompt can run it.
- **Round two, after drafting** — per step still a `task` or `test`, the sign-off aside: hand it
  to an AI session (a prompt, with the access it needs) or keep it manual, and why. A handed-over step becomes a `prompt`; a kept one
  records the reason as its `Kept manual:` line. Skip the round when none is left.
- **Further rounds** whenever writing a prompt raises a question the answers do not settle; every
  answer comes from the user.
