# ADR 0095: Model calls and audio History

```meta
related: [".devbook/architecture/adr/0095-model-calls-and-audio.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for model calls and audio, merging ADRs 0023, 0033, 0045, 0048, 0049, 0070 and 0083. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | No hosted model is called, and transcription stays as a disabled seam (was ADR 0083). | One deployment fewer, and a lower Azure bill. |
| 2026-11-25 | Proposed, never accepted: keep the model adapter and add an evaluation set (was ADR 0070). | Nothing measured the prompts' answers. |
| 2026-11-18 | Only recordings the app made are transcribed, with three attempts at most (amended ADR 0049). | Picked audio was sent and removed, and failures were retried without limit. |
| 2026-11-17 | Meetings are recorded as AAC in ADTS, transcribed on the desktop, and the audio removed (were ADRs 0048 and 0049). | A killed recording must stay playable, and the person wanted text. |
| 2026-11-05 | The sync service relays a dictation to the model (was ADR 0045). | The phone had one dictation engine. |
| 2026-10-16 | The Dashboard sends its figures with a question (was ADR 0033). | Most charts could not be asked about. |
| 2026-10-12 | The model may read an Inbox item the person triages (was ADR 0023). | Rules cannot judge duplicates or plans. |
