# Scenarios

```meta
type: scenarios
related: [.devbook/domain/sync/requirements.md, .devbook/domain/sync/features.md]
```

The end-to-end journeys of the sync context.

## Keep one backlog on the desktop and the phone

```meta
type: scenario
related: [.devbook/domain/sync/features.md#pairing-a-device, .devbook/domain/sync/features.md#syncing-between-devices, .devbook/domain/work/features.task.md#multi-device-sync]
```

A person pairs their phone with the desktop, then changes the same task on either one and finds
the change on the other, even when both changed it while apart. If this breaks, the phone and
the desktop hold two different backlogs and the person cannot trust either.

### The phone joins the desktop's backlog

- **Given** the desktop's Devices page showed a pairing code
- **When** the person enters the code on the phone
- **Then** the phone reads Synced
- **And** the desktop's Devices page lists one more device paired by this device

![The desktop's Devices page listing the phone it paired](shot:phone-paired)

### A step added on the desktop is on the phone

- **Given** a task for today the phone added, "Pack the demo laptop"
- **When** the person gives it the step "Charge the clicker" on the desktop
- **Then** the phone's page for the task lists the step, open

![The phone's task page with the step the desktop added](shot:step-on-phone)

### A step ticked on the phone is done on the desktop

- **When** the person ticks "Charge the clicker" on the phone
- **Then** the desktop shows the step done

![The desktop's task with the step the phone ticked](shot:step-done-on-desktop)

### Two edits made apart end on the later one

- **Given** the sync service cannot be reached
- **And** the person wrote "Bring the HDMI adapter" into the task's body on the desktop
- **When** the person then ticks the task off on the phone
- **And** the sync service can be reached again
- **Then** the desktop shows the task ticked off
- **And** the task's body on the desktop no longer holds "Bring the HDMI adapter"
- **And** the phone lists the task as done

![The desktop holding the phone's later copy of the task](shot:later-edit-kept)
