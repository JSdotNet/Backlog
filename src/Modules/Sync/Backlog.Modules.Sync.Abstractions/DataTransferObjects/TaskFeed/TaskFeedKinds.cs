namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

/// <summary>
/// The kind tokens of the documents that ride the task feed beside tasks, and the constant ids
/// of the ones a person holds one of (local ADR 0078). Sync routes a pulled document by its
/// token and keeps its push marks by it; the owner that maps the document writes the same token
/// and id, so both read them here rather than each typing them.
/// <para>
/// Every token and id is persisted on every replica: <b>never renamed, never changed</b>. A
/// build writing a document under another id would fork it — the replica keys a document by
/// owner and id, so each device would take whichever copy it pulled last. The phone's folds
/// keep their own literals of the same tokens (local ADR 0018).
/// </para>
/// </summary>
public static class TaskFeedKinds
{
    /// <summary>A capture the phone made, for the Inbox's intake (local ADR 0009).</summary>
    public const string Capture = "capture";

    /// <summary>A note (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>) — the same word
    /// as the Inbox's own note kind, because a note's kind and its document's kind are one fact.</summary>
    public const string Note = "note";

    /// <summary>A goal, one document per goal (local ADR 0035 §9).</summary>
    public const string Goal = "goal";

    /// <summary>An impediment, one document per impediment (local ADR 0035 §9).</summary>
    public const string Impediment = "impediment";

    /// <summary>An impediment edit the phone asks for: a command, retired once applied (local ADR 0035 §8).</summary>
    public const string ImpedimentEdit = "impediment-edit";

    /// <summary>The iteration settings, one document under <see cref="IterationSettingsId"/> (local ADR 0036 §1).</summary>
    public const string IterationSettings = "iteration-settings";

    /// <summary>The My Day preferences, one document under <see cref="MyDayPreferencesId"/> (local ADR 0032 §1).</summary>
    public const string MyDayPreferences = "my-day-preferences";

    /// <summary>The stand-up context a desktop writes for the phone, under <see cref="StandUpContextId"/> (local ADR 0035 §8).</summary>
    public const string StandUpContext = "stand-up-context";

    /// <summary>The Work plan, under <see cref="PlanId"/>, since Tasks and Roadmap Planning merged (local ADR 0073 §10).</summary>
    public const string Plan = "work-plan";

    /// <summary>The token the plan carried before that rename; still read, never written.</summary>
    public const string LegacyPlan = "roadmap-plan";

    /// <summary>The planning pace, under <see cref="PaceId"/> (local ADR 0018).</summary>
    public const string PlanningPace = "planning-pace";

    /// <summary>An attachment request the phone writes for Events: a command, retired once applied.</summary>
    public const string EventAttachmentRequest = "event-attachment-request";

    /// <summary>A retired sprint series (local ADR 0035): read and dropped, never written.</summary>
    public const string SprintSeries = "sprint-series";

    /// <summary>The iteration settings document's id.</summary>
    public static readonly Guid IterationSettingsId = Guid.Parse("7c3e1f5a-9d2b-4a6e-b8f0-3e5d7a9c1b36");

    /// <summary>The My Day preferences document's id.</summary>
    public static readonly Guid MyDayPreferencesId = Guid.Parse("4d7a9c2e-5b1f-4e3a-8c6d-2f0e1a3b5c01");

    /// <summary>The stand-up context document's id.</summary>
    public static readonly Guid StandUpContextId = Guid.Parse("8b3f2d61-7c4e-4a95-b0d8-5e1c9a7f3b02");

    /// <summary>The Work plan document's id.</summary>
    public static readonly Guid PlanId = Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b01");

    /// <summary>The planning pace document's id.</summary>
    public static readonly Guid PaceId = Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b02");
}
