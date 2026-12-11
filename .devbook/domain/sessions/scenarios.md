# Scenarios

```meta
type: scenarios
related: [.devbook/domain/sessions/requirements.md, .devbook/domain/sessions/features.md]
```

The end-to-end journeys of the sessions context.

## Start a session on an entry

```meta
type: scenario
related: [.devbook/domain/sessions/features.md#start-a-session-from-an-entry]
flags: [context.md#session-requests]
```

A person queues a session on a prompt entry in the desktop app, a dispatcher picks the request up
and starts a session that links itself to the entry, and a request the person changed their mind
about is cancelled from the queue. Starting sessions from the backlog is how a person hands work to
an agent without copying prompts around, so a queue that loses requests or hands out an entry's
text breaks the hand-off.

### The entry's request waits in the session queue

- **Given** a prompt entry targets `backlog`, whose clone folder is known
- **When** the person presses the entry's queue icon
- **Then** the session queue lists the entry's request as Requested in that repository

![The session queue listing the entry's request as Requested](shot:request-queued)

### A dispatcher receives the request without the entry's text

- **Given** the person moved the entry's request to the top of the session queue
- **When** a dispatcher waiting on the listener receives the request
- **Then** the request it receives names the entry, the repository and the clone folder
- **And** it holds no text of the entry

![The session queue with the entry's request at its top](shot:request-at-top)

### The started session picks the entry up

- **Given** the dispatcher claimed the request and reported it Started with a session
- **When** that session calls `link_session` on the entry
- **Then** the request is Linked and leaves the session queue
- **And** the entry shows the session instead of the waiting request

![The entry showing its session, with no request left in the queue](shot:session-linked)

### A cancelled request leaves the queue

- **Given** a second entry's request is Requested
- **When** the person presses Cancel on its row in the session queue
- **Then** the request is Cancelled and its row leaves the queue

![The session queue without the cancelled request](shot:request-cancelled)
