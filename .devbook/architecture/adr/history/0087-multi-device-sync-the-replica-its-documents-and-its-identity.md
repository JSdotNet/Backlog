# ADR 0087: Multi-device sync: the replica, its documents and its identity History

```meta
related: [".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-24 | The VS Code extension is gone, and with it the one client in another language (§13). The rule for such a client stands. | The person dropped the IDE channel. |
| 2026-12-23 | §13: hand-written clients over the contract assembly are no longer a difference from the inherited **Clients** rule. No decision changes. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: app-defaults changed the rule in its ADR 0009, 0007 until then. |
| 2026-12-23 | §4 and the version check name the service's host `Backlog.Sync.Api`, under `src/App`. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: the host moved there with its adapters (ADR 0085 §11). |
| 2026-12-20 | One record for multi-device sync, merging ADRs 0005, 0009, 0011, 0014, 0063, 0065 and 0066. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | Foundry leaves the cloud tier. | ADR 0095 §1 removed the hosted models. |
| 2026-12-10 | A remark keeps the words it was left on. | An orphan still says what it was about. |
| 2026-11-25 | Hand-written Bicep, the shared contract assembly, GitHub identity, and a rate limit on every anonymous route (were ADRs 0063, 0065 and 0066). | Three differences from the org ADRs had no local decision. |
| 2026-11-24 | Enrolment and recovery through GitHub, and hardware-bound device keys. | ADR 0093 §15 and §16. |
| 2026-11-10 | A note edit that drops a file releases its blob. | Only a tombstone released one before. |
| 2026-11-02 | A remark carries a kind and a branch, and open fences are imported once. | devbook keeps an open note in the tool's store. |
| 2026-10-14 | The desktop leaves out a remark the service would refuse. | One bad remark blocked every push, and the pull behind it. |
| 2026-10-05 | The registry and the GitHub accounts leave the list of what stays on the device. | They hold no path and no secret (ADR 0088 §6 and §7). |
| 2026-10-03 | The session whitelist reaches twenty fields, with the human turns. | The roadmap counts the hours worked on every machine (ADR 0096). |
| 2026-09-25 | Attachments travel through a blob store (was ADR 0014). | The phone captures photos and documents. |
| 2026-09-23 | A session record carries its title. A machine keeps its own records locally. | An id does not let a person recognise a session once its transcript is gone. |
| 2026-09-21 | A pull never moves a document backwards. | An older copy un-completed a task on the machine that completed it. |
| 2026-09-18 | A push never moves a document backwards. | A device's echo brought deleted work back. |
| 2026-09-16 | Devbook remarks are the third replica container (was ADR 0011). | A remark was lost on every route change. |
| 2026-09-15 | A capture is a document kind, acknowledged by a tombstone (was ADR 0009). | A routed task carries the field that used to mark a capture. |
| 2026-09-03 | An Azure-hosted replica carries multi-device sync (was ADR 0005). | File sync produced conflicted copies and reverted edits. |
