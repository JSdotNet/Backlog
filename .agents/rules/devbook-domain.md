---
name: devbook-domain
description: Structure and authoring rules for the domain devbook folder, one folder per bounded context.
---

# Domain documentation (`domain/`)

`domain/` is the durable, ubiquitous-language record of the domain model,
organized by bounded context: what the business means, and what must hold.

## Where a fact lives

Which folder keeps a fact, and how a task loads one, is "One folder keeps a fact" in
`devbook-writing.md`. `domain/` ranks fourth, but always keeps a business rule, a term
its ubiquitous language defines, and a bounded context's whitebox. Load the relevant context's chapters for domain work, and
for implementation work that touches domain behaviour, an aggregate boundary, or naming.

- A module or bounded context written in this repository is no `arc42/` building
  block, per "Building block or bounded context" in `devbook-arc42.md`. Its whitebox
  — responsibility, interfaces, structure, runtime, and dependencies — is its
  `context.md`'s, which names the hosting C4 element in `c4` and its folders in
  `code`. A building block the context uses, such as an identity provider, is linked
  through `related`, never restated.
- Which contexts there are, how each ships, how they relate, and which subdomain
  each serves are the C4 workspace's, per "C4 model" in `devbook-arc42.md`. `domain/`
  holds no context map.

## Structure

`domain/` contains one folder per bounded context, and nothing at its root.

Each bounded context gets its own subfolder, named in kebab-case after the
context (e.g. `.devbook/domain/order-management/`). Use the same name consistently
across `domain/`, ADRs, and code module names where practical.

```
.devbook/domain/
  <bounded-context-name>/
    context.md       # the boundary: what the context is responsible for, its
                     # feature flags and settings, and — until they outgrow
                     # it — its actors and its dependencies
    domain.md
    domain.invariants.md  # what the aggregates on domain.md enforce: one rule
                          # per chapter, where it is enforced, and the unit
                          # test that proves it
    actors.md        # optional: the actors, once context.md is too small
                     # for them
    features.md      # what the context lets a user do, in business language
    skills.md        # the alternative to features.md, for a repository whose
                     # product is procedures rather than a running application
    requirements.md  # what those features guarantee: one SHALL sentence per
                     # requirement, with the scenarios that prove it
    scenarios.md     # optional: the end-to-end journeys that prove those
                     # requirements, one per ##, its ### headings the parts
    scenarios/       # the runs of scenarios.md's journeys, one folder each
    model.md
    dependencies.md  # optional: the dependencies, once context.md is too
                     # small for them
    domain.<name>.md        # optional: one chapter split out of the file it
    features.<name>.md      #   is named after — an aggregate or domain
    skills.<name>.md        #   service, a feature, a skill, one feature's
    requirements.<name>.md  #   requirements, or one aggregate's structure —
    model.<name>.md         #   when it is large enough or read often enough
                            #   to stand alone. See "A split file" below.
    domain.<name>.invariants.md  # what the aggregate on domain.<name>.md
                                 # enforces, beside it
    scenarios.<name>.md     # optional: the journeys of one subject, split out
                            # of scenarios.md, with its runs in scenarios.<name>/
    scenarios.<name>.<page>.md  # optional: one variant of that subject's
                                # journeys, runs in scenarios.<name>.<page>/
    demo.html               # optional: what a person sees in the context,
                            # counted with context.md
    <page>.demo.html        # optional: the screens of <page>.md, beside it
```

When starting a new bounded context, create the folder with `context.md`,
`domain.md`, `model.md`, one of `features.md` or `skills.md`, and
`requirements.md` and `domain.invariants.md`, using the templates below. Split
`actors.md` or `dependencies.md` out of `context.md` only when it has grown
past what one file reads well with.

**The listed files are the ones with documented responsibilities, not the only
files permitted.** A context may add a page for something it has to record
that no listed file holds — a go-live takeover of a predecessor system's data,
a regulatory annex, whatever that domain turns out to need. It is a file like
any other: a kebab-case name, a file-level `meta` block whose `type` is the
filename, and `##` sections that carry no blocks of their own. It reads after
the listed files, and nothing here has to be changed to allow it.

**Journeys live in `scenarios.md`, beside the requirements they prove.** A
journey is one end-to-end walk through the product: a `##` chapter typed
`scenario` in the context's `scenarios.md`, with its `###` parts and their
Given/When/Then steps. A requirement's case points at the part that proves it, so
one journey proves the requirements of as many features as it walks through, and a
feature or requirement points at a journey through `related` like at any other
chapter. A journey sits in the context of the requirements it proves, and a part
proves cases in that context only: a case another context promises is proved at
`seam` there, or by a journey of its own. The check reports a `Proved by:` into
another context's journey. Its shape, setup fields, and
fields are `devbook-chapter-metadata.md`'s under "Journeys". Its runs sit beside
the file, in `scenarios/<journey>/`; profiles and data sets live in
`.devbook/scenarios/`, which holds no journey.

**`context.md` is the boundary, and the context's root document.** It opens
with what the context is responsible for — inside the boundary, outside it,
and where the outside is answered — as prose under the file-level block, with
no chapter of its own. After that come the chapters that describe the context
as a whole rather than its model: the feature flags its capabilities are
switched by, the settings a person chooses, its actors, and its dependencies. A reader
arrives here first and leaves with the shape of the context before opening
`domain.md`, which is the model and nothing else.

**A kind lives in its own file or in `context.md`, never both.** Actor
chapters (`user`, `organisation`, `technical`) sit in `context.md` until the
context has enough of them that the boundary file stops being about the
boundary; then all of them move to `actors.md`. The dependency tables sit
under one structural `## Dependencies` section in `context.md`, and move whole
to `dependencies.md` the same way. A chapter's type says what it is wherever
it sits, so a move changes addresses and nothing else; a context with an actor
in each place has split one answer across two files, exactly as one holding
both `features.md` and `skills.md` has.

**A flag is decided at release; a setting is decided by a person.** A
`feature-flag` chapter is a switch decided at release, from configuration: the
team turns it on for an environment, a ring, or everyone, and retires it once
the capability is simply there. A `setting` chapter is a value a person
chooses at runtime — a user for themselves, an administrator for a tenant, an
operator for the system, which is what its `scope` records. Whether that value
turns a capability on or shapes how it behaves is not a second kind: a setting
that enables a feature is a setting whose values are `on` and `off`, and the
feature chapter's `setting` reference is what says the capability hangs on it.
Both carry `key`, the identifier as the code spells it, which is what lets a
flag check or a configuration read found in code resolve to a chapter instead
of to prose. A feature points at what gates or configures it through
`feature-flag` or `setting`. A deployment or environment value — a retry
budget, a timeout, a maximum an operator sets per environment — is a `setting`
with `scope: system`: a person chooses it, it is not decided at release, and it
is never retired the way a flag is. A `feature-flag` is only ever a capability
switch.

**A context takes `features.md` or `skills.md`, never both.** They answer the
same question — what does this context let someone do — for two different kinds
of repository, so a context holding both has split one answer across two files.
Pick per context, not per repository, though in practice a repository lands on
one of them throughout.

**Behaviour lives in `requirements.md` and the invariants subpages, not in
prose.** The prose chapters keep what only prose can carry — why the thing
exists, who works with it, where the boundary runs, how it moves through its
lifecycle, what the domain calls it — and every rule that is either kept or
broken moves to a behaviour file, one rule per chapter: a requirement with the
scenarios that prove it, an invariant with the unit test that does. A
requirement goes in `requirements.md`; an invariant goes in the invariants
subpage of the domain page its aggregate is on. Each behaviour
chapter points back at the chapter it belongs to through `related`, and that
chapter points at it, so either half is reachable from the other.

A rule keeps the claim; the reason it exists lives where the reason was
decided. When a rule exists because of an architecture choice — orders are
accepted while shipping is down because the messaging record chose to queue
them — its `related` names that `arc42/adr/` record and the chapter writes no
why sentence of its own, because a paraphrase goes stale when the record
changes and the record does not know it is quoted. The record links the rule
back, per `devbook-arc42.md`.

**A flow opens the chapter of what moves; there is no flow page.** A diagram
sits directly under the `meta` block of the chapter it draws, before any prose,
and the prose after it says only what the picture cannot: why, the edge a reader
would miss, which state is persisted. What moves decides the chapter:

| The diagram draws | It opens |
|---|---|
| One aggregate's or entity's states | That aggregate's or entity's chapter on its domain page |
| A process one capability runs, or a value it derives | The domain service that owns it, else the feature or skill |
| How the context's processes hand over to one another | `context.md`, after the boundary |
| A path across contexts | `arc42/`: a `dynamic` view of the workspace, in the runtime view |
| A sequence whose participants are the context's components, not domain terms | `context.md`'s `## Runtime`, as a `dynamic` view |

A rule a transition enforces stays an invariant or a requirement, and the note
under the diagram links to it instead of restating it. A chapter holding two
diagrams heads each with a bold line naming it. A process no chapter owns is a
modelling question — usually a missing domain service — settled before the
diagram is placed.

**Invariants are a subpage of their domain page.** `domain.invariants.md` holds
the rules of the aggregates and domain services on `domain.md`, and
`domain.order.invariants.md` those of the aggregate on a split `domain.order.md`.
The name is the pairing: a reader who opens a domain page finds its rules one
file over, and splitting an aggregate out of `domain.md` moves its invariants
chapter to the new page's subpage in the same change. A subpage exists only
beside its page and only when that page's aggregates have rules; it is never
split on its own. Requirements keep their own file, because they pair with a
feature and a feature does not live on a domain page.

The two words are not a house style. A **requirement** is what the product
promises someone outside it, and the word is OpenSpec's, kept along with its
`### Requirement:` / `#### Scenario:` file layout so a tool that reads OpenSpec
reads these files. An **invariant** is what a type guarantees no matter who
calls it, and the word is DDD's, because that is the question the model is
asked and the aggregate is the thing that answers it. The distinction is not
about importance: it is about who is held to the rule, and it decides where the
rule sits and what proves it.

**The level of proof follows the file.** A requirement's `tests` are `seam`,
`integration`, or `e2e` — it is a promise to someone outside, so what proves it
reaches the product through a surface that someone uses: `seam` drives the use
case through its public surface with its ports faked, `integration` crosses real
infrastructure, as a policy reached by a scheduler, a callback, or another
context does, and `e2e` drives the product the way that someone drives it. A
requirement with a `Proved by:` case also owes its journey's `e2e` entry. An
invariant's `tests` are `unit`: it is what the type guarantees, and a test that
has to start the product to reach it is not asserting the guarantee. A rule
chapter with no `tests` link, or whose links disagree with its file, is reported
as a warning while `policy["testing.level"]` is below 2 and as an error from 2,
so a repository tightens the rule when it is ready to keep it.

**A domain service's rules split by who is held to them.** A service that
reacts — a policy, a process manager — makes a promise about what happens when
something occurs, and that promise is a **requirement** of whatever it acts on:
it goes in `requirements.md` under the feature the reaction belongs to. The
rules the service enforces itself, the ones it will not let a caller break, are
**invariants** and get a `## <ServiceName>` chapter in the invariants subpage of
its domain page, like an aggregate's.

**The actor chapters say who; the rest of the context says what.** No other
chapter states which role the someone in "the case worker files a request" is.
They are that record — in `context.md`, or in `actors.md` once they have
outgrown it: one flat `##` chapter per actor, headed by its name alone,
with `type` carrying which of three kinds it is. A `user` is a person with an
account who operates the context — it needs a right, and it issues the actions
the feature chapters describe. An `organisation` is a person or body the context
acts toward or models without operating it: a creditor answering a request, a
bank receiving a file, a judge whose ruling unblocks a case. A `technical` actor
is a system or timer that triggers a use case from outside — a scheduler that
closes the month, an inbound callback, the system account an audit trail records.
Users first, then organisations, then technical actors, with no grouping headings
— `type` already says which is which. Generalisation ("every Consultant is an
Employee") is a sentence in the first beat, never a nested chapter.

A `user` chapter carries `role`: the role, claim, or group name as the
authorization layer spells it, a string or a list. It is what lets a role check
found in code resolve to the actor that holds it instead of to prose. Omit it
where it has no value; an `organisation` or `technical` chapter rarely has one.

An actor is the EventStorming and Domain Storytelling actor — the one that issues
a command — and deliberately not a persona. A persona is a UX archetype of goals
and frustrations, is not ubiquitous language, and belongs in `design/` where a
repository wants one. Nor is a `technical` actor the actor-model kind: a mailbox
object, grain, or process is implementation structure and belongs in
`context.md`'s `## Structure`. A context nobody works with directly — a library, or one reached only
by another context — omits the file, and its absence is not a missing file.

**The ubiquitous language is the model, so it lives on the model.** A term that
is already a chapter — an aggregate, an entity, a value object, an enum, a
domain service, a domain event, an actor — carries its surface names in that
chapter's `aliases` field and earns no second chapter. Only a term with no
chapter to sit on — a role word, a process word, a name a consumer uses for
something this context never models as a thing — becomes a `term` chapter, under
the `## Ubiquitous Language` grouping at the end of `domain.md`. There is no
separate glossary file: a registry that names what the model already names is a
second copy, and it goes stale on the side nobody reads.

**A split file holds one chapter of the file it is named after.** `domain.md`,
`features.md` or `skills.md`, `requirements.md`, `scenarios.md`, and `model.md`
each split the same way:
`<file>.<name>.md`, where the suffix is the kebab-case name of the one thing the
file holds — `domain.order.md` is the `## Order` aggregate with everything it
owns, `features.checkout.md` one feature with its sub-features,
`requirements.checkout.md` one feature's requirements with their scenarios,
and `model.order.md` one aggregate's structure. `scenarios.<name>.md` is the one split that may hold several chapters:
the journeys of one subject, often one feature's — `scenarios.returns.md` — since a
journey is a whole walk and a subject reads as several. A subject's journeys may
split once more into subpages, `scenarios.<name>.<page>.md`, when the same subject is
walked again under another variant — `scenarios.returns.courier.md` beside
`scenarios.returns.md` — and read directly after it; no deeper level exists. A split file carries the `type` of the file it came from, because it
is the same kind of document at a smaller scope, and its chapter reads exactly as
it did inside that file: same heading, same block, same sub-chapters. Split when
the file stops being readable, or when readers arrive looking for one chapter
rather than for the context; keep the base file for the chapters still better
read together. An invariants subpage is not a split file: it follows its page,
so `domain.order.md` brings `domain.order.invariants.md` with it and
`domain.invariants.md` keeps only the rules of what stayed on `domain.md`.
`features.md`, `skills.md`, `requirements.md`, `scenarios.md`, and `model.md`
may be dropped once every chapter is split out, and `domain.invariants.md` once no
aggregate left on `domain.md` has a rule; `domain.md` never is, because it holds
what belongs to no single aggregate — the `## Shared Value Objects`,
`## Shared Enums`, and `## Ubiquitous Language` groupings — and `context.md`
does not split at all, because it is the root document and what it holds is
small by construction. A split chapter moves rather than copies: `## Order` lives at
`domain.order.md#order` and nowhere else in the context. Wherever a rule or a
skill names `domain.md`, `features.md`, `skills.md`, `requirements.md`,
`scenarios.md`, or `model.md`, it means that file or any split file of it;
wherever
one names the invariants subpage, it means `domain.invariants.md` or any
`domain.<name>.invariants.md`.

**A demo is the one HTML file a context holds.** It is the agreed, clickable
picture of what a person sees, and it is not a chapter: it carries no `meta`
block, has no reading position, and names no page but the journey part a
linked walkthrough's `part` plays and the journey a playthrough's `journey`
plays. Its name says what it belongs to:

| Name | Belongs to |
|---|---|
| `demo.html` | The context itself, counted with `context.md`. One per context with a user interface. |
| `<page>.demo.html` | `<page>.md`, beside it. |
| Any other `*.demo.html` | The chapters whose `demo` field names it, per `devbook-chapter-metadata.md`. |

A page-named demo pairs the way an invariants subpage does: it exists only
beside its page, and a split moves it with the chapter — splitting `## Checkout`
out of `features.md` moves the checkout screens from `features.demo.html` to
`features.checkout.demo.html` in the same change. There is no product-level
demo; screens that cross contexts belong to the demo of the context the walk ends in.

A demo under `domain/` carries exactly one variant: the agreed one, with every
alternative a prototype tried trimmed out before it lands. Its hard-coded data
is at real density — as many rows, as long a name, as deep a history as the
product shows — because a screen agreed over three tidy rows is not the screen
people will use.

The file is one HTML document built on the repository's demo template,
`.devbook/design/demo-template.html`: every style, script, and image inline and
nothing fetched, the template's managed region kept byte for byte, and no
`<script>` outside it except `demo-model` and `demo-meta`. It aims at 500 KB and may exceed it.
Only `/prototype` writes one. It lands as a copy of a prototype trimmed to the
agreed variant, by whichever route its author picks: directly, in a `flow-spec`
pull request whose description records the verdict — the question and its
answer — or, where the change folder is adopted, as a demo delta of a change,
per `devbook-changes.md`, with the verdict in the proposal's `Why`. Both routes
are equal, and neither is owed the other. Once landed it is never edited in
place: a revision starts from a new prototype of the current demo. The one exception
is the managed region: `demo-template.mjs --refresh` rewrites it in every demo
from the template, and touches nothing else in the file. The region stands outside
the page's fingerprint, so a refresh lifts no approval.

Reading order comes from this convention, not from a metadata field and not from
filenames. The bounded contexts read in alphabetical order; inside a context,
`context.md` is the root document and the rest read in the order listed in the
tree above — `domain.md`, `actors.md`, `skills.md` or `features.md`,
`requirements.md`, `scenarios.md`, `model.md`, `dependencies.md` — with a split file
read directly after the file it is named after, in filename order among its
siblings, and in that file's place when the file itself is gone. An invariants
subpage reads directly after its page: `domain.md`, `domain.invariants.md`,
`domain.order.md`, `domain.order.invariants.md`.
Adding a context or a file needs no declaration anywhere; just regenerate
`_meta/`. See `devbook-chapter-metadata.md`.
## File responsibilities

- **context.md** — The bounded context as a whole: its boundary, its
  switches, and — until they outgrow it — its actors and dependencies. The
  context's root document.
  - Opens with the boundary: what the context is responsible for, what is
    inside it, what is outside it and where that is answered instead. Prose
    under the file-level block, no chapter of its own. The block names the
    hosting C4 element in `c4` and the folders that hold the context's code in
    `code`.
  - **`type: feature-flag`** — a capability switch decided at release, from
    configuration. Carries `key` (the flag key the code checks) and, where the
    catalog states one, `default: on` or `off`. The prose says who owns the
    rollout, what turning it on changes, and when the flag is retired.
  - **`type: setting`** — a value a person chooses at runtime, whether it
    turns a capability on or shapes how it behaves. Carries `key` (the setting
    key the code reads), `scope` (`user`, `tenant`, or `system` — who may
    change it), and `default`, the value the product ships with. The prose
    says what each value does. A deployment or environment value an operator
    sets per environment is this type, at `scope: system`.
  - Both are headed by their name in business language, never the key; the
    key is the field. Their `related` points at the feature chapters they gate
    or configure, and those chapters point back through `feature-flag` or
    `setting`.
  - The actor chapters, exactly as `actors.md` describes them, when the
    context keeps them here.
  - The whitebox, as structural sections after the chapters, each optional and
    carrying no metadata block, like `model.md`'s sections:
    `## Interfaces` — how the context is reached: its UI, routes, ports,
    commands, and the published language it offers other contexts;
    `## Structure` — its parts with a distinct responsibility, with its
    component view and each component's `image` view embedded;
    `## Runtime` — flows inside it, as `dynamic` views;
    `## Dependencies`, last — the tables `dependencies.md` describes, when the
    context keeps them here.
- **domain.md** — One chapter per Aggregate, Domain Service, Domain Event, or
  Shared Value Objects / Shared Enums grouping in the context.
  - Aggregate chapters include sub-chapters for their owned Entities, Value
    Objects, and Enums, each carrying its own metadata block.
  - The rules an aggregate guarantees are **not** here: they are `### Invariant:`
    chapters in this page's invariants subpage, and the aggregate chapter points
    at its `## <AggregateName>` chapter there through `related`.
  - Domain Service chapters describe the service's responsibility and the
    aggregates/policies it coordinates.
  - Domain Event chapters are first-class addressable chapters and carry
    metadata blocks like other `domain.md` chapters. Each names the aggregate
    or domain service that raises it in `related`, which places it in that
    unit, per `devbook-chapter-metadata.md`.
  - Value Objects and Enums **shared across multiple aggregates** within the
    context get their own separate chapter — do not duplicate them under each
    aggregate that uses them.
- **actors.md** — Who works with this bounded context: one flat chapter per
  actor, headed by its name alone, with `type` carrying which of the three
  kinds it is. The chapters live in `context.md` until they outgrow it; this
  file exists only once they have moved, and then holds all of them.
  - **`type: user`** — a person with an account who operates the context.
    Four beats, in order, skipping any the context has no answer for: who it
    is, in one sentence, naming the term the screens use where it differs from
    the model term; what it does here, in business language, with `related`
    pointing at the feature chapters those actions live in; what the model holds
    it to, named only where the model actually records the role — a required
    field, an audit trail, a recorded submitter; and which right it needs, and
    where that right is configured. Its `role` field carries the name the
    authorization layer checks for that right.
  - **`type: organisation`** — a person or body the context acts toward or
    models without operating it. Three beats: who it is, what the context needs
    from it or does toward it, and how it appears in the model.
  - **`type: technical`** — a system or timer that triggers a use case from
    outside: a scheduler, an inbound callback, the system account. The same
    three beats: what it is, what it triggers here, and how the model records
    it. Its contract, where it has one, stays in the dependency tables.
  - A beat the repository cannot answer is left out and raised as a review
    note, never filled in with a plausible sentence. "Nobody has
    stated which right this needs" is information; an invented right is not.
  - Another bounded context or a module is a dependency and belongs in the
    dependency tables, never here. Name a bank, a portal, or a scheduler here
    only for what the context needs from it or what it triggers, and leave its
    contract to the tables. A tenant is not an actor either: it appears as the
    administrator user that changes settings.
  - Rights are stated here, not argued. Why a right is split — separation of
    duties, four eyes — is a modeling decision and belongs in `domain.md`, beside
    the invariant it protects. A modeling decision that was contested, is
    expensive to reverse, or would otherwise be re-litigated is an
    `arc42/adr/` record instead — one per concern, with its history — and the
    chapter's `related` points at it. There is no `decisions.md` here: a
    decision log beside the model is a second copy of the *why*, and it goes
    stale on the side nobody reads.
    A context whose rights need a screen-to-right matrix closes the file with one
    `## Rights` section carrying that table.
- **features.md** — The features and sub-features this bounded context
  supports, in business language. Group sub-features under their parent
  feature.
  - A feature says what a person can do and why, and draws its flow. It names
    no code span, file, decision record path, or endpoint: the mechanism is
    `context.md`'s, and the record is reached through `related`. It uses no
    promise word — SHALL, must, never, always, cannot, refuse — because a
    promise is a requirement.
  - The check counts words outside every fenced block and heading: a lead past
    `policy["prose.feature-lead"]` (default 120) or a sub-feature past
    `policy["prose.sub-feature"]` (default 60) is a finding. Each finding on
    this file and `requirements.md` warns at `policy["prose.level"]` 1, the
    default, and fails at 2.
- **skills.md** — The same question for a repository whose product is
  procedures rather than a running application: one chapter per skill the
  context ships, in the language of what the skill does for whoever runs it.
  A skill *is* a feature here, so its chapters carry `type: feature` and
  `type: sub-feature` like `features.md`'s — the file name says which kind of
  repository is being described, and the chapter type stays the same because
  the thing being described has not changed.
  - One chapter per skill, headed by the skill's own name, so the chapter is
    addressable by the name a user types.
  - Group a skill's own stages or modes under it as sub-chapters; do not give a
    stage a chapter of its own at `##` level.
  - Describe what the skill lets someone do and what it guarantees, not how it
    is implemented. The diagram of how it moves opens its chapter.
- **requirements.md** — What the context's features guarantee, one chapter per
  feature. Each `## <Feature>` chapter carries `type: requirements` and a
  `related` reference to the feature chapter in `features.md` or `skills.md`;
  the feature chapter points back the same way.
  - **`type: requirement`** — one `### Requirement: <name>` chapter per rule,
    holding exactly one SHALL sentence and nothing else, with one
    `#### Scenario: <name>` per case beneath it: Given, When, Then, one clause
    per line. A chapter with two SHALL sentences is two requirements, and
    neither can be accepted on its own. The check reports a requirement of more
    than one sentence, a SHALL sentence past `policy["prose.shall"]` words
    (default 40), a case past `policy["prose.scenario"]` (default 45), and a
    step that joins two clauses with a semicolon or a comma and a conjunction.
  - A case a journey proves holds one line instead of its own steps:
    `Proved by: <scenarios file>#<part>`, written from the requirement's folder
    — `scenarios.md#<part>` — or as a repository path. Only the requirement's
    happy path is such a case; its edge cases stay inline, proved at `seam`. A
    part proves cases in its own bounded context only: a pointer into another
    context's journey is a warning below `policy["testing.level"]` 2 and an
    error from it. Behaviour is written once, in the
    journey: a case with a `Proved by:` line and its own Given/When/Then is an
    error, and so is a pointer that names a journey rather than one of its
    parts. One case points at one part; one part may prove several
    requirements, and one requirement may point at parts of several journeys.
    The case heading names the case in the requirement's words, the part in the
    journey's words, and the two may differ.
  - A `Proved by:` case counts as a scenario for the coverage warning, and the
    requirement's `e2e` `tests` entry is derived from it and the spec that
    implements the journey, and its `demo` walkthroughs from the walkthroughs
    linked to the part, so neither is written by hand. A part no case points
    at is reported as unclaimed. Inline Given/When/Then stays valid for a
    requirement with no journey yet, and for every edge case. In a context that
    already has a journey, the check lists a requirement none of whose cases
    points at a part once, at `info`, at its first case: its happy path is a
    candidate to move into a part, never a warning.
  - `tests` on a requirement chapter are `seam`, `integration`, or `e2e`; one
    with a `Proved by:` case also carries the derived `e2e` entry, so a missing
    spec for its journey is reported against the requirement.
- **scenarios.md**, **scenarios.<name>.md**, **scenarios.<name>.<page>.md** — The journeys that prove the
  context's requirements, one `##` chapter each, typed `scenario` and carrying
  the setup fields, per `devbook-chapter-metadata.md` under "Journeys". A
  journey's `related` names the features it walks through, and each points
  back. Its `###` parts carry no block; every journey and part anchor is unique
  in the file. Titled `# Scenarios`, a split by its subject. A journey is
  played end to end in a demo by a playthrough, which a feature it walks
  names in its `playthrough` field so the page can show it.
- **domain.invariants.md**, **domain.<name>.invariants.md** — What each
  aggregate on the domain page it is named after enforces, one chapter per
  aggregate. Each `## <AggregateName>` chapter carries `type: invariants` and a
  `related` reference to the aggregate chapter on that page; the aggregate
  chapter points back. A chapter whose aggregate is on another page is reported
  as a warning. A domain service that enforces rules of its own gets a chapter
  here too, pointing at its `domain-service` chapter, and so does each shared
  grouping whose types enforce rules of their own — a `## Shared Value Objects`
  or `## Shared Enums` chapter in `domain.invariants.md`, pointing at the
  grouping on `domain.md`, which points back.
  - **`type: invariant`** — one `### Invariant: <name>` chapter per rule: one
    sentence stating a claim that is either true or false, in the domain's own
    words, with the rejection code in parentheses where the type has one
    ``(`order-already-confirmed`)``; optionally one sentence of why, or none
    when `related` names the decision record that carries it; then an
    `Enforced at:` line naming where the guarantee is made — `constructor`, a
    named transition (`Confirm()`, `AddLine()`), `all mutations` where it
    genuinely holds across every one, or `open` for a rule nobody has settled.
  - An invariant has no `#### Scenario:`. The claim already is the case, and
    its proof is the `unit` test in `tests`, which names it; Given/When/Then
    belongs to requirements. A scenario an older chapter still carries is left
    alone and never required.
  - `tests` on an invariant chapter are `unit`.
  - `rule` names the code rule that enforces the invariant, by its id
    `<context>.<aggregate>.<rule>`, per `devbook-chapter-metadata.md`; omit it
    while no named rule does.
  - The rules an owned Entity or Value Object enforces are chapters here too,
    under the aggregate that owns it; `Enforced at:` names the type.
  - The rules a **shared** Value Object or Enum enforces sit under the
    `## Shared Value Objects` or `## Shared Enums` chapter of
    `domain.invariants.md`, never under an aggregate that uses the type and
    never copied under each; `Enforced at:` names the type.
- **model.md** — The structural domain model: relationships between
  aggregates, entities, and value objects, ideally as a Mermaid class diagram,
  plus relationship notes. A lifecycle or process opens the chapter of what
  moves, not here.
- **<file>.<name>.md** — One chapter split out of `domain.md`, `features.md`,
  `skills.md`, `requirements.md`, or `model.md`, under the rules of that file:
  a `domain.<name>.md` chapter and its sub-chapters carry their blocks, a
  `model.<name>.md` carries only the file-level one.
- **dependencies.md** — Outbound dependencies on other bounded contexts or
  modules, and known inbound dependents. The tables live under
  `## Dependencies` in `context.md` until they outgrow it; this file exists
  only once they have moved.
  - Use explicit DDD relationship semantics (`ACL`, `Customer/Supplier`,
    `Partnership`, `OHS + Published Language`, etc.) instead of ad hoc
    integration prose.
  - For each relationship, document the DDD pattern, why or what the
    dependency relies on, and the mechanism and the contract. A strategic rule
    that constrains the relationship is a sentence under its table.
  - An actor chapter never restates one of these relationships: another

    bounded context or a module is a dependency, not an actor, and a

    `technical` actor is named there only for what it triggers. One file

    describes a relationship, so the two have no way of contradicting each

    other.


## Folder rules

These rules describe the persisted shape of `domain/` assets only. Authoring
workflow, routing, and cross-document governance are handled by separate
instructions.
- Every Aggregate, Domain Service, Domain Event, Shared Value Objects, and
  Shared Enums chapter in `domain.md`, every Entity/Value Object/Enum
  sub-chapter inside an Aggregate, every Feature/Sub-feature chapter in
  `features.md` or `skills.md`, every Feature and Requirement chapter in
  `requirements.md`, every Aggregate and Invariant chapter in an invariants
  subpage, every Scenario chapter in a scenarios file,
  every Feature Flag and Setting chapter in
  `context.md`, every User, Organisation, and Technical chapter in
  `context.md` or `actors.md`, and every Term chapter under `domain.md`'s
  `## Ubiquitous Language` grouping must carry a
  metadata block as described in
  `devbook-chapter-metadata.md`. `type` is required; the optional cross-folder
  tags (`related`) are included only when they have a value.
- Every file in `domain/` — per bounded context, `context.md`, `domain.md`, `actors.md` (when present), `features.md` or
  `skills.md`, `requirements.md`, `scenarios.md` (when present), `model.md`,
  `dependencies.md` (when present), each split file and invariants
  subpage (when present), and any additional page the context carries
  — must also carry the file-level metadata
  block described in `devbook-chapter-metadata.md`, placed directly under the
  file's top-level `#` heading. This applies even to `model.md`, its split files, `dependencies.md`, and any
  additional page, whose `##` sections do not carry their own per-chapter
  blocks — the file-level block is the only metadata those files carry.
  `context.md` declares `index: root`, so that it sorts first even in a
  context whose `domain.md` declared it before contract 11.
- This folder describes the model the branch's code implements, and nothing
  else: no field says a chapter is a draft, agreed, approved, or superseded.
  A merged chapter is the current model. A model not yet built is an open
  change under `openspec/changes/`, per `devbook-changes.md`, and a chapter that
  no longer holds is removed by a change's `REMOVED` delta. A change proposal's
  approval and acceptance are the host's state, per "Moved to tooling" in
  `devbook-chapter-metadata.md`.
- The metadata block's `type` field records what kind of thing the chapter or
  file is — the classification that is **never** written into the heading. This
  folder's value sets are:

  | Level | Values |
  |---|---|
  | Chapter | `aggregate`, `entity`, `value-object`, `enum`, `shared-value-objects`, `shared-enums`, `ubiquitous-language`, `domain-service`, `domain-event`, `feature`, `sub-feature`, `requirements`, `requirement`, `invariants`, `invariant`, `feature-flag`, `setting`, `user`, `organisation`, `technical`, `term` |
  | File | `context`, `domain`, `actors`, `features`, `skills`, `requirements`, `invariants`, `scenarios`, `model`, `dependencies` — or, for an additional page, its own filename |

  `requirements` and `invariants` are each in both sets, and mean the same
  thing at both levels: the file holds a context's, a `##` chapter holds one
  feature's or one aggregate's. Everywhere else the two levels have disjoint
  vocabularies, so the repetition is worth naming — a `## <Feature>` chapter in
  `requirements.md` is `type: requirements`, plural, and only the
  `### Requirement:` chapters under it are `type: requirement`.

  `scenario` is a chapter value of a scenarios file alone: every `##` there is
  one, and on any other chapter or on a file-level block it is an error. A whole
  file typed `scenario` is the journey page of contract 31; `032-scenarios-md`
  folds it into `scenarios.md`. A merged journey is in force; what proves it is
  its run.

  There is no `skill` chapter type, deliberately. A skill in `skills.md` is a
  `feature` and its stages are `sub-feature`s: the file already says which kind
  of repository is being described, and a second vocabulary for the same
  relationship would make every consumer of the graph branch on the filename to
  learn nothing.

  Each file's `type` matches its filename: `context.md` is `type: context`,
  `domain.md` is `type: domain`, `features.md` is `type: features`, and so on,
  A split file carries the type of the file it is named after — `domain.order.md`
  is `type: domain` — because the suffix narrows the scope and not the kind. An
  invariants subpage is the exception the name spells out: a trailing
  `.invariants` makes `domain.invariants.md` and `domain.order.invariants.md`
  `type: invariants`, and one declaring any other type is an error. The
  `invariants.md` and `invariants.<name>.md` of contract 16 still validate with a
  warning; `017-invariants-under-domain` moves them.
- Heading text in `domain/` carries the **name only** — `## Order`, not
  `## Aggregate: Order`. Anchors are therefore slugs of the bare name
  (`.devbook/domain/order-management/domain.md#order`). The two exceptions are the
  `## Shared Value Objects` and `## Shared Enums` chapters, whose headings name
  a grouping rather than a single thing, so the descriptive text *is* the name.
  `## Ubiquitous Language` is a third of the same kind.

  `### Requirement:`, `### Invariant:`, and `#### Scenario:` are the deliberate
  fourth. They carry the kind in the heading because that heading shape is
  OpenSpec's, and keeping it is the whole reason these two files exist in this
  layout: a tool that reads OpenSpec finds the requirements in a devbook
  repository without being taught anything. The cost is one prefix in three
  heading kinds, paid once, and their anchors carry it —
  `domain.invariants.md#invariant-an-order-cannot-be-confirmed-twice`. No other
  `domain/` heading may take a prefix on the strength of this one; the
  exception is bought by an external format, not by taste.
  A file's title names what the page holds; the folder names the context. A
  menu that lists pages by title would otherwise show the context name on every
  entry with nothing to tell them apart. `context.md` alone is titled by the
  bounded-context name (`# Order Management`), because the context is what it
  holds. Every other base file is titled by its kind — `# Domain`, `# Actors`,
  `# Features`, `# Skills`, `# Scenarios`, `# Model`, `# Dependencies` — and a
  split file by the chapter it holds: `domain.order.md` and `model.order.md`
  are `# Order`, and `features.checkout.md` is `# Checkout`. The chapter keeps its `##` heading
  and block exactly as they stood in the file it came from. A page the
  convention does not name is titled by its subject. Write the title in the
  language the folder is written in: `# Actoren` is `# Actors`.

  The behaviour files are titled by kind: `requirements.md` is
  `# Requirements`, and `domain.invariants.md` and
  `domain.<name>.invariants.md` are `# Invariants`, because each reads beside
  the page it belongs to. A `requirements.<name>.md` is a split like any other
  and takes its feature's name — `requirements.checkout.md` is `# Checkout` —
  because it lists under `requirements.md`, where a title by kind would read
  `Requirements` on every entry. A behaviour file still titled by its context
  validates; `018-behaviour-titles` retitles it. No other file carries a title the check
  reads, so one still titled by its context validates too; retitle it when the
  file is next edited, never by a sweep.

  A `domain/` folder written the old way (kind prefixes in headings, no `type`,
  `#### <Name>` sub-chapters under `### Entities`) is migrated with the steps in
  the devbook plugin README under "Migrating to schema version 2".
- `features.md` and `skills.md` Feature/Sub-feature chapters may carry an
  additional `depends-on` field: a list of `<path>#<heading-slug>` references (see
  `devbook-chapter-metadata.md` for the reference
  format) to other features that must be delivered first, e.g.
  `depends-on: [.devbook/domain/order-management/features.md#refunds]`.
  `domain.md` chapters (Aggregates, Domain Services, Domain Events, Shared
  Value Objects/Enums) do not use `depends-on` — they describe standing
  structure, and their relationships belong in `model.md`, the dependency
  tables, or the `related` field instead.
- `features.md` and `skills.md` Feature/Sub-feature chapters may carry a
  `feature-flag` field and a `setting` field: `<path>#<heading-slug>`
  references to the `feature-flag` chapters that gate this capability and the
  `setting` chapters that gate or configure it, in the context's `context.md`,
  e.g.
  `feature-flag: .devbook/domain/inbox/context.md#inbox-pane` or, when several
  together deliver one chapter,
  `feature-flag: [.devbook/domain/inbox/context.md#inbox-pane, .devbook/domain/inbox/context.md#inbox-filters]`.
  One flag or setting may equally be pointed at by several chapters. A
  `feature-flag` reference produces a `gated-by` edge, a `setting` reference a
  `configured-by` edge, and each must resolve to a chapter of the matching
  type — a `feature-flag` reference to an aggregate is an error. Omit either
  field when the chapter has nothing to point at. `domain.md` chapters and
  `term` chapters use neither: a flag or a setting belongs to a capability,
  not to a structural element or a term.

  Before contract 11 `feature-flag` held the bare application key, because the
  flag's catalog lived outside the repository. The catalog is `context.md` now;
  the key sits on the switch's own chapter, and a bare key in the field is an
  error that names the `011-context-md` migration.

  Either link is an **identity** link only — it says "this chapter and that
  switch are the same capability". A flag's rollout or a setting's default
  describes whether the running behaviour can be relied on, which is the
  product's configuration and never a chapter field.
- `context.md` Feature Flag and Setting chapters carry `key`: the identifier
  as the code spells it, a single plain string — `key: checkout.express` — and
  never a reference. It is what a flag check or a configuration read found in
  code resolves to, so a switch chapter without one is an error. Both may
  carry `default`: `on` or `off` for a flag, the shipped value for a setting.
  A Setting chapter also carries `scope`, one of `user`, `tenant`, `system` —
  who may change it at runtime. A flag has no `scope`: it is decided at
  release, and writing one on it is an error. No other chapter carries any of
  the three.
- `context.md` carries `c4` on its file-level block: the C4 element that hosts the
  context, per "C4 model" in `devbook-arc42.md` — a `container` for a context that
  ships as a service, a `component` for one that runs as a module. How it ships, its
  relationships to other contexts, and its subdomain class are that element's, and
  no `domain/` chapter restates them. Moving a context from module to service, or
  back, is a decision worth an `arc42/adr/` record that `context.md`'s `related`
  points at. A `context-map.md`, a `bounded-context` chapter, or a `deployment`
  field left from before contract 39 is an error naming `039-context-map-joins-c4`.
- Actor chapters may carry a `role` field: the role, claim, or group name
  the authorization layer checks for this actor, as the code spells it — e.g.
  `role: Consultant` or, where one actor holds several, `role: [Consultant,
  TeamLead]`. Like `key`, entries are plain application identifiers,
  not `<path>#<heading-slug>` references: the name lives in the repository's
  authorization configuration, so the field produces no graph edge and the value
  is never validated here. It is the fourth beat made addressable — a role check
  found in code resolves to the `user` whose `role` matches. Omit it when the
  actor has none, which is the usual case for `organisation` and `technical`;
  no other chapter type carries it. `role` here is the RBAC role a right is
  granted to, never the role a domain object plays in a relationship — that is
  modelled in `domain.md`.
- In the dependency tables — under `## Dependencies` in `context.md` or in
  `dependencies.md` — use explicit DDD relationship terminology for each
  cross-context row when applicable (for example: `ACL`,
  `Customer/Supplier`, `Partnership`, `OHS + Published Language`).
- One rule per chapter, in both files. A chapter holding three related rules
  cannot be checked, enforced, or accepted as one thing, and it is a chapter a
  brief has to split before it can quote it. A requirement states its one rule
  as a single SHALL sentence; an invariant as a single claim that is either
  true or false, in the domain's own language.
- `Enforced at:` is the line prose loses, and every invariant chapter carries
  one. An invariant is what the type guarantees no matter who calls it, and
  *where* it is guaranteed is what tells an `apply-change` pass whether a guard
  clause belongs in the constructor or in one transition. A rule whose
  enforcement point cannot be named is usually a caller's rule rather than an
  invariant — see `assets/code-sync-protocol.md`. A requirement carries no such
  line: it is a promise about the product, and where it is kept is the
  implementation's business.
- A rule that is **not yet settled** is an invariant chapter with `open` on its
  `Enforced at:` line and the open question itself raised as a `question` review
  note on its address, through `devbook.decision@1`. A requirement not yet
  settled is the same, its open question a `question` note. This is the hot spot of an Event
  Storming session kept in place rather than resolved by guessing, and it is
  where `assets/code-sync-protocol.md` means a rule to go when it says to record
  it as an open question instead of capturing it as fact.

  An `open` rule does not stop the aggregate being the current model — a model
  can be the current one and still carry a known unanswered question. It does
  stop that one rule being *built*: an `apply-change` pass names it as needing a
  decision instead of briefing an implementation of a rule nobody has agreed.
- A requirement with no scenarios is reported as a coverage warning. A promise
  with no case that exercises it is a sentence nobody can tell has been broken,
  and one a brief cannot derive an acceptance check from. It is a warning and
  not an error because the rule is still worth recording before its cases are
  written — but a chapter left that way is not finished. A requirement that no
  longer holds is removed by a change's `REMOVED` delta, not kept with a
  warning on it. An invariant with no
  scenarios is complete: its claim and its rejection code are the check.
- `tests` entries are checked against the file they sit in: `unit` for an
  invariant, `seam`, `integration`, or `e2e` for a requirement, and the derived
  `e2e` for a requirement with a `Proved by:` case. A rule chapter with no
  `tests`, a requirement backed only by unit tests, or an invariant backed only
  by seam or end-to-end tests is reported — a warning below testing level 2, an
  error from 2, per `devbook-chapter-metadata.md`.
- A requirement's test that ends in a title is named after one of its
  `#### Scenario:` cases, as written or in snake_case; name drift warns below
  testing level 3 and fails from 3, per `devbook-chapter-metadata.md`.
- In Domain Service chapters, state invocation semantics when it clarifies
  behavior boundaries: whether logic is command-invoked, scheduled,
  query/composition-oriented, or event-triggered policy/process-manager
  behavior.
- Do not introduce a separate `policy.md` or a distinct `Policy` chapter type
  just to document process-manager behavior; keep that semantics in the
  relevant Domain Service chapter unless a separate structure is later decided
  explicitly.
- Any chapter may carry an `aliases` field: a list of plain-string surface
  names the thing is also known by — a code class or identifier name, a
  snake_case id field, a consumer context's local copy name, a host's own word
  for it. Unlike `related`/`depends-on`, `aliases` entries are plain strings,
  not `<path>#<heading-slug>` references. Omit the field when there are none;
  the file-level block may not carry it, like every other folder-specific
  field. This is how a modelled concept is its own glossary entry: the aggregate
  chapter `## Order` with `aliases: [OrderRoot, order_id]` is the term *Order*,
  and every synonym resolves to that one chapter. A `term` chapter exists only
  for a word that has no chapter to carry the field, and its `related` field
  points at the chapters it is about.
- On a `requirement` or `invariant` chapter, `aliases` holds the codes the rule
  is cited by elsewhere — a requirement code from the document it was captured
  from, a ticket key — not surface names: a rule is not a word of the language.
  Rules split from one source row each keep its code, so the same code on
  several rules is expected. The term register leaves these chapters out, and
  `verify-change` looks for no identifier named after a code.

## Templates

### context.md

```markdown
# <Bounded Context Name>

\`\`\`meta
index: root
type: context
c4: [<system>.<container>.<component>]
code: [<src/the/context's/folder>]
\`\`\`

What this context is responsible for, in one or two sentences.

Inside the boundary: <the things this context owns and decides>.

Outside it: <what it deliberately does not own, and which context answers it
instead>.

## <Switch Name>

\`\`\`meta
type: feature-flag
key: <flag.key.as.the.code.checks.it>
default: off
related: [.devbook/domain/<context>/features.md#<heading-slug>]
\`\`\`

Decided at release, from configuration. Who owns the rollout, what turning it
on changes, and when the flag is retired.

## <Setting Name>

\`\`\`meta
type: setting
key: <setting.key.as.the.code.reads.it>
scope: user
default: <the shipped value>
related: [.devbook/domain/<context>/features.md#<heading-slug>]
\`\`\`

Chosen at runtime by whoever `scope` names. What each value does — whether it
turns the capability on or shapes how it behaves.

## <User Name>

\`\`\`meta
type: user
role: <RoleNameAsTheAuthorizationLayerSpellsIt>
related: [.devbook/domain/<context>/features.md#<heading-slug>]
\`\`\`

The actor chapters, exactly as in `actors.md` below, while the context keeps
them here.

## Interfaces

The UI, routes, ports, and commands that reach the context, and the published
language it offers other contexts.

## Structure

![<Context> components](c4:<component-view-key>)

The parts with a distinct responsibility, and what each one guarantees.

## Runtime

![<Flow>](c4:<dynamic-view-key>)

## Dependencies

### Outbound dependencies

| Depends on (context, module, or building block) | DDD pattern | Why | Mechanism and contract |
|---|---|---|---|
| <OtherContext> | <ACL / Customer-Supplier / Partnership / OHS + Published Language> | <reason this context needs it> | <port, event, or API, and its contract> |

### Inbound dependents (known)

| Consumer (context/module) | DDD pattern | What it relies on | Mechanism and contract |
|---|---|---|---|
| <OtherContext> | <ACL / Customer-Supplier / Partnership / OHS + Published Language> | <what would break if changed> | <port, event, or API, and its contract> |
```

The whitebox sections are structural: they carry no metadata block, each is
optional, and `## Dependencies` comes last. Its tables are the ones
`dependencies.md` describes, one heading level down.

### domain.md

```markdown
# Domain

\`\`\`meta
type: domain
\`\`\`

## <AggregateName>

\`\`\`meta
type: aggregate
related: [.devbook/domain/<context>/domain.invariants.md#<aggregate-heading-slug>]
\`\`\`

\`\`\`mermaid
<stateDiagram-v2 of its lifecycle, when it has more than one state>
\`\`\`

Responsibility, and why this aggregate exists as a consistency
boundary. The rules it guarantees are not here: they are `### Invariant:`
chapters under `## <AggregateName>` in `domain.invariants.md`, which `related`
above points at.

### <EntityName>

\`\`\`meta
type: entity
\`\`\`

Role within the aggregate, identity, and lifecycle notes.

### <ValueObjectName>

\`\`\`meta
type: value-object
\`\`\`

Meaning, equality semantics, and validation rules.

### <EnumName>

\`\`\`meta
type: enum
\`\`\`

Values and what each one means in business terms.

## <NextAggregateName>

...

## <DomainServiceName>

\`\`\`meta
type: domain-service
\`\`\`

\`\`\`mermaid
<flowchart or sequenceDiagram of the process it runs>
\`\`\`

Responsibility of the service, which aggregates/policies it coordinates, and
why the behavior does not belong on a single aggregate.

Invocation semantics: <command-invoked | scheduled |
query/composition-oriented | event-triggered policy/process manager>.

What it reacts to is a requirement of the unit that reacts, in
`requirements.md`; what it enforces itself is a `## <ServiceName>` chapter in
`domain.invariants.md`, pointed at from `related` when it has one.

## <EventName>

\`\`\`meta
type: domain-event
related: [.devbook/domain/<context>/domain.md#<aggregate-heading-slug>]
\`\`\`

Published when <business trigger>.

### Payload

- `<field>` - <meaning and type/shape expectations>

### Consumers

- <Consumer context/service and why it consumes the event>

### Published language rules

- <contract stability and interpretation rules for consumers>

## Shared Value Objects

\`\`\`meta
type: shared-value-objects
\`\`\`

> Value Objects used by more than one aggregate in this bounded context.

### <SharedValueObjectName>

\`\`\`meta
type: value-object
\`\`\`

Meaning, equality semantics, validation rules, and which aggregates use it.

## Shared Enums

\`\`\`meta
type: shared-enums
\`\`\`

> Enums used by more than one aggregate in this bounded context.

### <SharedEnumName>

\`\`\`meta
type: enum
\`\`\`

Values and what each one means in business terms, and which aggregates use it.

## Ubiquitous Language

\`\`\`meta
type: ubiquitous-language
\`\`\`

> The terms this context owns that are not chapters above. A term that is a
> chapter carries its aliases on that chapter instead. A grouping heading, so
> its descriptive text *is* its name; omit the grouping when there are none.

### <Canonical Term>

\`\`\`meta
type: term
aliases: [<AliasA>, <AliasB>]
related: [.devbook/domain/<context>/domain.md#<heading-slug>]
\`\`\`

Definition of the term and, where useful, when each alias appears.
```

The Entity, Value Object, and Enum sub-chapters sit directly under their
aggregate as `###` headings. There are no `### Entities` / `### Value Objects`
/ `### Enums` grouping headings — `type` already says which is which, and the
grouping headings only pushed every real chapter a level deeper and added
anchors nobody references.

`### Payload`, `### Consumers`, and `### Published language rules` under a
Domain Event, and `#### Scenario:` under a Requirement, are
structural
sub-sections of that one chapter rather than addressable chapters, so they carry
no metadata block. `build.mjs --check` warns on each of them, as it does on
every structural heading: the validator cannot know which headings a folder means
to be addressable, so the warning is expected here and never driven to zero.
`## Rights` in `actors.md` and the whitebox sections in `context.md` are the same
case one level up — structural sections of the file rather than addressable
chapters — and warn the same way.

A scenario is structural on purpose. It is a case *of* its requirement and has no life
apart from it: nothing addresses one, a brief quotes the requirement and carries
its scenarios along, and giving each a block would put two `meta` fences on
every rule for no reader's benefit. The rule is the addressable unit; its
scenarios are how it is stated. The cost is one warning per scenario, which is
the same warning every structural heading in this folder already produces.

### actors.md

Only once the actor chapters have outgrown `context.md`; then every one of them
moves here.

```markdown
# Actors

\`\`\`meta
type: actors
\`\`\`

> Who works with this bounded context: the users that operate it, the
> organisations it acts toward, and the technical actors that trigger it.
> Another bounded context or module is a dependency and belongs in the
> dependency tables, never here.

## <User Name>

\`\`\`meta
type: user
role: <RoleNameAsTheAuthorizationLayerSpellsIt>
related: [.devbook/domain/<context>/features.md#<heading-slug>]
\`\`\`

Who this user is, in one sentence, naming the term the screens use where it
differs from the model term.

What it does in this context, in business language, pointing at the feature
chapters those actions live in.

What the model holds it to: the required field, audit trail, or recorded
submitter where the model actually records the role.

Which right it needs, and where that right is configured.

## <Organisation Name>

\`\`\`meta
type: organisation
\`\`\`

Who this organisation is, what the context needs from it or does toward it,
and how it appears in the model.

## <Technical Actor Name>

\`\`\`meta
type: technical
related: [.devbook/domain/<context>/context.md#dependencies]
\`\`\`

What this actor is, what it triggers in this context, and how the model records
it. Its contract lives in the dependency tables.

## Rights

| Action | <User> | <User> |
|---|---|---|
| <what can be done> | <the right it needs, or —> | <the right it needs, or —> |
```

The `## Rights` section is present only where the context's rights want a matrix.
It is the file's one structural section: it carries no metadata block, and it
comes last.

### features.md

```markdown
# Features

\`\`\`meta
type: features
\`\`\`

> Features and sub-features this bounded context supports, described in
> business/ubiquitous language rather than implementation terms.

## <FeatureName>

\`\`\`meta
type: feature
feature-flag: [.devbook/domain/<context>/context.md#<switch-heading-slug>]
setting: [.devbook/domain/<context>/context.md#<setting-heading-slug>]
related: [.devbook/domain/<context>/requirements.md#<feature-heading-slug>]
\`\`\`

\`\`\`mermaid
<flowchart of the process it runs, when no domain service owns it>
\`\`\`

<What a person can do with it and why it matters, in business words. At most
120 words, `prose.feature-lead`; no code, file, endpoint, or promise word.>

### <SubFeatureName>

\`\`\`meta
type: sub-feature
\`\`\`

<What this part adds under the parent feature. At most 60 words,
`prose.sub-feature`.>

### <NextSubFeatureName>

...

## <NextFeatureName>

...
```


### skills.md

The alternative to `features.md`, for a repository whose product is procedures.
A skill is a feature here, so the chapter types are the same.

```markdown
# Skills

\`\`\`meta
type: skills
\`\`\`

> One chapter per skill this bounded context ships, described by what it lets
> someone do rather than by how it is implemented.

## <skill-name>

\`\`\`meta
type: feature
\`\`\`

\`\`\`mermaid
<flowchart of its stages, when it has more than one>
\`\`\`

<What the skill does for whoever runs it, and where it stops, in at most 120
words, `prose.feature-lead`.> Name the skill exactly as a user types it, so the
anchor is the name.

### <Stage or Mode Name>

\`\`\`meta
type: sub-feature
\`\`\`

<One stage of the skill, or one mode it can run in, in at most 60 words,
`prose.sub-feature`.>

## <next-skill-name>

...
```

### requirements.md

```markdown
# Requirements

\`\`\`meta
type: requirements
\`\`\`

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence of at most 40 words, `prose.shall`, with
> the scenarios that prove it, each at most 45 words, `prose.scenario`.

## <FeatureName>

\`\`\`meta
type: requirements
related: [.devbook/domain/<context>/features.md#<feature-heading-slug>]
\`\`\`

> The requirements of one feature. The feature chapter itself says what the
> capability is and why it exists; this says what it promises.

### Requirement: <what it promises, as a short name>

\`\`\`meta
type: requirement
tests: e2e:playwright:tests/e2e/<spec>.ts#<test title>
\`\`\`

The system SHALL <one promise, stated once>.

#### Scenario: <the case this covers>

- **Given** <the state the case starts in>
- **When** <the one thing that happens>
- **Then** <what is true afterwards>

### Requirement: <a promise a journey proves>

```meta
type: requirement
```

The system SHALL <one promise, stated once>.

#### Scenario: <the case, in the requirement's words>

Proved by: scenarios.md#<part-heading-slug>

### Requirement: <the next promise>

...

## <NextFeatureName>

...
```

A requirement proved by a journey writes no `tests` and no `demo` for its
`Proved by:` cases: its `e2e` entry and its walkthroughs are derived from the
line. Its inline Given/When/Then cases keep both written by hand.

### domain.invariants.md

The same template serves `domain.<name>.invariants.md`, with `related` pointing
at `domain.<name>.md`.

```markdown
# Invariants

\`\`\`meta
type: invariants
\`\`\`

> What each aggregate on `domain.md` enforces, one chapter per aggregate. Each
> invariant is one claim, where it is enforced, and the unit test that proves it.

## <AggregateName>

\`\`\`meta
type: invariants
related: [.devbook/domain/<context>/domain.md#<aggregate-heading-slug>]
\`\`\`

> The invariants of one aggregate, including those its owned entities and value
> objects enforce. The aggregate chapter itself says what the boundary is and
> why it exists; this says what it will not let a caller break.

### Invariant: <the rule, as a short name>

\`\`\`meta
type: invariant
tests: unit:dotnet:<Ordering.Domain.Tests.OrderTests.TheRule>
\`\`\`

<One rule, as a claim that is either true or false> (`<rejection-code>`).
<Optionally, one sentence of why.>

Enforced at: <constructor | <Transition>() | all mutations | open>

### Invariant: <the next rule>

...

## <NextAggregateName>

...

## Shared Value Objects

\`\`\`meta
type: invariants
related: [.devbook/domain/<context>/domain.md#shared-value-objects]
\`\`\`

> The invariants of the value objects more than one aggregate uses. Only
> `domain.invariants.md` carries this chapter, and `## Shared Enums` the same
> way, because the groupings live on `domain.md`.

### Invariant: <the rule, as a short name>

\`\`\`meta
type: invariant
tests: unit:dotnet:<Ordering.Domain.Tests.IbanTests.TheRule>
\`\`\`

<One rule of the shared type> (`<rejection-code>`).

Enforced at: constructor (<SharedValueObjectName>)
```

An invariant carries no scenario. Given/When/Then in the aggregate's event terms
restates a claim like "the start date is not after the end date" three times
over, and the unit test in `tests` already names the case. A requirement keeps
its scenarios, read in the product's terms — a state, an action, an outcome —
because it is a promise to someone outside the model and the scenario is how
the promise is checked.

### model.md

```markdown
# Model

\`\`\`meta
type: model
\`\`\`

> Structural view of the domain model for this bounded context: aggregates,
> entities, value objects, and their relationships. Keep this in sync with
> `domain.md` (which describes responsibilities/invariants in prose) — this
> file focuses on structure and relationships.

## Model diagram

\`\`\`mermaid
classDiagram
    class AggregateName {
        +Identity Id
        +Value fields...
    }
    class EntityName
    class ValueObjectName

    AggregateName "1" --> "many" EntityName : contains
    AggregateName --> ValueObjectName : has
\`\`\`

## Relationship notes

- Describe cardinalities, ownership direction, and any relationships that
  aren't obvious from the diagram alone (e.g. why an association is one-way,
  or why two aggregates only relate by id reference rather than direct
  object reference).
```

### <file>.<name>.md

One chapter split out of its file, under that file's template: the file-level
block carries the base file's `type`, the title names the chapter, and the chapter
follows as it stood there.
`domain.order.md` is the `## <AggregateName>` section of the `domain.md`
template under a `type: domain` file block; `features.checkout.md` and
`skills.<skill-name>.md` the same for one feature or skill;
`requirements.checkout.md` one feature's `## <FeatureName>` chapter with its
`### Requirement:` chapters under a `type: requirements` file block;
and `model.order.md` the `model.md` template narrowed to one aggregate.

### dependencies.md

Only once the dependency tables have outgrown `context.md`'s `## Dependencies`
section; then the section moves here whole.

```markdown
# Dependencies

\`\`\`meta
type: dependencies
\`\`\`

> Dependencies this bounded context has on other bounded contexts,
> modules, and building blocks, and known dependents, by DDD pattern, with the
> mechanism and the contract.

## Outbound dependencies

| Depends on (context, module, or building block) | DDD pattern | Why | Mechanism and contract |
|---|---|---|---|
| <OtherContext> | <ACL / Customer-Supplier / Partnership / OHS + Published Language> | <reason this context needs it> | <port, event, or API, and its contract> |

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | What it relies on | Mechanism and contract |
|---|---|---|---|
| <OtherContext> | <ACL / Customer-Supplier / Partnership / OHS + Published Language> | <what would break if changed> | <port, event, or API, and its contract> |

## Notes

- Prefer explicit DDD pattern names over free-text integration wording.
- Flag any dependency that crosses a bounded-context boundary without an
  anti-corruption layer or published language, so it can be revisited.
- Link to the relevant `domain-interaction-diagram` / `context-mapping`
  artifact if one exists for this relationship, instead of duplicating it.
```
