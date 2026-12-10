# Scenarios

```meta
type: scenarios
```

The end-to-end journeys of the notifications context.

## Answer an agent's question

```meta
type: scenario
related: [.devbook/domain/notifications/features.md#publishing-a-notification, .devbook/domain/notifications/features.md#answering-on-the-owner-desktop, .devbook/domain/notifications/features.md#answering-from-another-device, .devbook/domain/notifications/features.md#closing-a-notification]
```

An agent on the desktop asks the person questions; the person answers one in the centre and
another from the paired phone, and a third is withdrawn by the agent. If this breaks, an agent
that needs the person waits for ever.

### An agent's question waits in the centre

- **Given** an agent on the desktop asks "Run the migration against staging?" with the choices Yes and No
- **When** the person opens the centre
- **Then** it lists the question as open
- **And** Show settled counts no settled notification

![The centre listing the agent's open question](shot:question-in-centre)

### An answer given in the centre stays in view

- **Given** the agent also asks "Deploy the preview?" with the choices Yes and No
- **And** the person picked that second question in the centre
- **When** they press No on it
- **Then** its row reads Answered with "No" and stays picked

![The answered question still listed and picked](shot:answered-in-centre)

### A reply from the phone settles the question

- **Given** the paired phone holds the agent's first question, still open
- **When** the person taps Yes on the phone
- **Then** the desktop accepts the reply as the answer
- **And** the phone shows "Answered from this phone"

![The phone showing the question answered from it](shot:answered-from-phone)

### A question the agent withdraws reads Closed

- **Given** the agent asks "Rerun the flaky test?" with the choices Yes and No
- **When** the agent closes that question
- **Then** the centre and the phone show it as Closed
- **And** a reply sent afterwards is rejected as closed

![The withdrawn question reading Closed in the centre](shot:question-closed)

## Approve a run from the phone

```meta
type: scenario
related: [.devbook/domain/notifications/features.md#asking-from-the-contexts, .devbook/domain/notifications/features.md#answering-from-another-device]
```

A delivery run on the desktop reaches Personal Validation; the person reads its handoff and
screenshots on the phone and approves it there. If this breaks, every unattended run stops at
its gate until the person is back at the desk.

### The run asks to be approved

- **Given** a delivery run on the desktop with a draft pull request and two screenshots
- **When** its Personal Validation stage reports its handoff
- **Then** the desktop asks the run's approval question with the handoff as its body
- **And** the body opens with the pull request under "Pull request"

![The approval question in the centre with the pull request first](shot:run-asks-approval)

### The phone shows the run's screenshots

- **Given** the paired phone pulled the approval question
- **When** the person opens it on the phone
- **Then** the phone shows both screenshots above the handoff

![The approval question on the phone with its screenshots](shot:phone-shows-screenshots)

### An approval from the phone is the run's decision

- **Given** the approval question is open on the phone
- **When** the person taps Approve
- **Then** the desktop accepts the reply as the answer
- **And** the run's Personal Validation records the approval

![The run's Personal Validation stage reading approved](shot:approved-from-phone)
