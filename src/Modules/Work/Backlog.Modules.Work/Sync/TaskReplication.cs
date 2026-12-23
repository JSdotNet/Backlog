using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Replication;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Work.Sync;

/// <summary>
/// Work's answer to the task exchange's port (local ADR 0085 §8 and §11): the push reads
/// the tasks changed here through <see cref="ITaskRepository"/>, and a pulled document is read by
/// <see cref="TaskReplicaDocuments"/> and offered to <see cref="TaskReplicaMerge"/>. Work's whole
/// documents are mapped by their <c>*ReplicaDocuments</c> to each one's replication port; the
/// phone's impediment edits go to <see cref="IImpedimentEditIntake"/>. A head that composed no
/// port for a document answers <see cref="TaskFeedDocumentOutcome.NotKept"/> for it, lists
/// nothing and does not <see cref="Keeps"/> it.
/// </summary>
public sealed class TaskReplication : ITaskReplication
{
    private readonly ITaskRepository _tasks;
    private readonly TaskReplicaMerge _merge;
    private readonly LocalTaskChanges? _changes;
    private readonly IRoadmapReplication? _roadmap;
    private readonly IGoalReplication? _goals;
    private readonly IImpedimentReplication? _impediments;
    private readonly IImpedimentEditIntake? _impedimentEdits;
    private readonly IStandUpContextSource? _standUpContext;
    private readonly IMyDayPreferencesReplication? _myDay;
    private readonly IIterationSettingsReplication? _iteration;

    /// <param name="tasks">The head's task store.</param>
    /// <param name="changes">Where a task changed on this machine is heard; <see cref="Changed"/>
    /// passes it through.</param>
    /// <param name="roadmap">Where the plan and the pace go, or null on a head without a roadmap.</param>
    /// <param name="goals">Where a goal goes, or null on a head that keeps no goals.</param>
    /// <param name="impediments">Where an impediment goes, or null on a head that keeps none.</param>
    /// <param name="impedimentEdits">Where an impediment edit the phone asked for is applied, or
    /// null on a head that applies none, which leaves the edit on the replica for one that does.</param>
    /// <param name="standUpContext">Where the phone's stand-up context comes from, or null on a head that keeps no goals.</param>
    /// <param name="myDay">Where the My Day preferences go, or null on a head that keeps none.</param>
    /// <param name="iteration">Where the iteration settings go, or null on a head that keeps none.</param>
    /// <param name="scopes">Where the merge hands on the events of an occurrence it spawns.</param>
    public TaskReplication(
        ITaskRepository tasks,
        LocalTaskChanges? changes = null,
        TimeProvider? time = null,
        ILogger<TaskReplicaMerge>? log = null,
        IRoadmapReplication? roadmap = null,
        IGoalReplication? goals = null,
        IImpedimentReplication? impediments = null,
        IImpedimentEditIntake? impedimentEdits = null,
        IStandUpContextSource? standUpContext = null,
        IMyDayPreferencesReplication? myDay = null,
        IIterationSettingsReplication? iteration = null,
        IServiceScopeFactory? scopes = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        _tasks = tasks;
        _merge = new TaskReplicaMerge(tasks, scopes, time, log);
        _changes = changes;
        _roadmap = roadmap;
        _goals = goals;
        _impediments = impediments;
        _impedimentEdits = impedimentEdits;
        _standUpContext = standUpContext;
        _myDay = myDay;
        _iteration = iteration;
    }

    /// <inheritdoc />
    /// <remarks>Passed through to each source's own event rather than held here, so this
    /// transient keeps no subscription of its own: the local task changes and the notice of every
    /// document port this head composed.</remarks>
    public event Action? Changed
    {
        add
        {
            if (_changes is not null) _changes.Changed += value;
            if (_roadmap is not null) _roadmap.Changed += value;
            if (_myDay is not null) _myDay.Changed += value;
            if (_goals is not null) _goals.Changed += value;
            if (_impediments is not null) _impediments.Changed += value;
            if (_iteration is not null) _iteration.Changed += value;
        }

        remove
        {
            if (_changes is not null) _changes.Changed -= value;
            if (_roadmap is not null) _roadmap.Changed -= value;
            if (_myDay is not null) _myDay.Changed -= value;
            if (_goals is not null) _goals.Changed -= value;
            if (_impediments is not null) _impediments.Changed -= value;
            if (_iteration is not null) _iteration.Changed -= value;
        }
    }

    /// <inheritdoc />
    /// <remarks><see cref="ITaskRepository.ListChangedSinceAsync"/> rather than
    /// <c>ListAsync</c>, because a tombstone has to travel too.</remarks>
    public async Task<IReadOnlyList<TaskChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default)
    {
        var changed = await _tasks.ListChangedSinceAsync(watermark, cancellationToken).ConfigureAwait(false);

        return [.. changed.Select(TaskReplicaDocuments.ToChange)];
    }

    /// <inheritdoc />
    public async Task<TaskReplicaResult> ApplyAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        // Mapped inside the merge, after its decision: an echo about to be discarded costs no
        // parsing, and an unreadable document is reported only when it was going to be written.
        var result = await _merge
            .ApplyAsync(change.Id, change.UpdatedAt, change.DeletedAt, () => TaskReplicaDocuments.ToTaskItem(change), cancellationToken)
            .ConfigureAwait(false);

        return result.Outcome switch
        {
            TaskReplicaMergeOutcome.Written when result.Written is { } task =>
                new TaskReplicaResult(TaskReplicaOutcome.Written, task.Title, task.DeletedAt is not null),
            TaskReplicaMergeOutcome.Unreadable => TaskReplicaResult.Unreadable(change),
            _ => TaskReplicaResult.Held(change),
        };
    }

    /// <inheritdoc />
    public bool Keeps(TaskFeedDocument document) => document switch
    {
        TaskFeedDocument.Plan or TaskFeedDocument.Pace => _roadmap is not null,
        TaskFeedDocument.MyDayPreferences => _myDay is not null,
        TaskFeedDocument.IterationSettings => _iteration is not null,
        TaskFeedDocument.Goal => _goals is not null,
        TaskFeedDocument.Impediment => _impediments is not null,
        TaskFeedDocument.StandUpContext => _standUpContext is not null,
    };

    /// <inheritdoc />
    /// <remarks>A document the port answers nothing for was never saved here and is not listed:
    /// a newly paired machine takes the other machine's plan, pace, preferences and settings
    /// rather than replacing them with an empty plan or a default.</remarks>
    public async Task<IReadOnlyList<TaskChange>> ListDocumentsAsync(
        TaskFeedDocument document,
        CancellationToken cancellationToken = default)
    {
        switch (document)
        {
            case TaskFeedDocument.Plan or TaskFeedDocument.Pace:
                if (_roadmap is null) return [];

                var roadmapDocument = RoadmapDocumentOf(document);
                return await _roadmap.ReadAsync(roadmapDocument, cancellationToken).ConfigureAwait(false) is { } roadmapCopy
                    ? [RoadmapReplicaDocuments.ToChange(roadmapDocument, roadmapCopy.Content, roadmapCopy.UpdatedAt)]
                    : [];

            case TaskFeedDocument.MyDayPreferences:
                return _myDay is not null && await _myDay.ReadAsync(cancellationToken).ConfigureAwait(false) is { } preferences
                    ? [MyDayReplicaDocuments.ToChange(preferences)]
                    : [];

            case TaskFeedDocument.IterationSettings:
                return _iteration is not null && await _iteration.ReadAsync(cancellationToken).ConfigureAwait(false) is { } settings
                    ? [IterationReplicaDocuments.ToChange(settings)]
                    : [];

            case TaskFeedDocument.Goal:
                return _goals is null
                    ? []
                    : [.. (await _goals.ReadAllAsync(cancellationToken).ConfigureAwait(false)).Select(GoalReplicaDocuments.ToChange)];

            case TaskFeedDocument.Impediment:
                return _impediments is null
                    ? []
                    : [.. (await _impediments.ReadAllAsync(cancellationToken).ConfigureAwait(false)).Select(ImpedimentReplicaDocuments.ToChange)];

            case TaskFeedDocument.StandUpContext:
                return _standUpContext is not null && await _standUpContext.ReadAsync(cancellationToken).ConfigureAwait(false) is { } context
                    ? [StandUpContextReplicaDocuments.ToChange(context)]
                    : [];

            default:
                throw new ArgumentOutOfRangeException(nameof(document), document, null);
        }
    }

    /// <inheritdoc />
    /// <remarks>A desktop takes nothing from the stand-up context, which it writes for the
    /// phone (local ADR 0097 §7): offered one, it refuses it and writes nothing.</remarks>
    public async Task<TaskFeedDocumentOutcome> ApplyDocumentAsync(
        TaskFeedDocument document,
        TaskChange change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        ReplicaOutcome? outcome = document switch
        {
            TaskFeedDocument.Plan or TaskFeedDocument.Pace => _roadmap is null
                ? null
                : await _roadmap
                    .ApplyAsync(
                        RoadmapDocumentOf(document),
                        new RoadmapReplicaCopyDto(change.Task.ContentMd ?? string.Empty, change.UpdatedAt),
                        cancellationToken)
                    .ConfigureAwait(false),
            TaskFeedDocument.MyDayPreferences => _myDay is null
                ? null
                : await _myDay.ApplyAsync(MyDayReplicaDocuments.ToCopy(change), cancellationToken).ConfigureAwait(false),
            TaskFeedDocument.IterationSettings => _iteration is null
                ? null
                : await _iteration.ApplyAsync(IterationReplicaDocuments.ToCopy(change), cancellationToken).ConfigureAwait(false),
            TaskFeedDocument.Goal => _goals is null
                ? null
                : await _goals.ApplyAsync(GoalReplicaDocuments.ToCopy(change), cancellationToken).ConfigureAwait(false),
            TaskFeedDocument.Impediment => _impediments is null
                ? null
                : await _impediments.ApplyAsync(ImpedimentReplicaDocuments.ToCopy(change), cancellationToken).ConfigureAwait(false),
            TaskFeedDocument.StandUpContext => ReplicaOutcome.Refused,
        };

        if (outcome is not { } answered) return TaskFeedDocumentOutcome.NotKept;

        // A switch expression with no default arm, so an answer the module adds fails the build
        // until it is mapped (CS8509).
        return answered switch
        {
            ReplicaOutcome.Taken => TaskFeedDocumentOutcome.Taken,
            ReplicaOutcome.Echo => TaskFeedDocumentOutcome.Echo,
            ReplicaOutcome.Refused => TaskFeedDocumentOutcome.Refused,
            ReplicaOutcome.Unreadable => TaskFeedDocumentOutcome.Unreadable,
        };
    }

    /// <inheritdoc />
    public async Task<ImpedimentEditRequestResult> ApplyImpedimentEditAsync(
        TaskChange change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_impedimentEdits is null) return ImpedimentEditRequestResult.NotKept;

        if (ImpedimentEditReplicaDocuments.ToEdit(change) is not { } edit) return ImpedimentEditRequestResult.Unreadable;

        var outcome = await _impedimentEdits.ApplyAsync(edit, cancellationToken).ConfigureAwait(false);

        return new ImpedimentEditRequestResult(
            outcome switch
            {
                ImpedimentEditOutcome.Applied => ImpedimentEditRequestOutcome.Applied,
                ImpedimentEditOutcome.Unchanged => ImpedimentEditRequestOutcome.Unchanged,
                ImpedimentEditOutcome.Stale => ImpedimentEditRequestOutcome.Stale,
                ImpedimentEditOutcome.Refused => ImpedimentEditRequestOutcome.Refused,
                ImpedimentEditOutcome.Unknown => ImpedimentEditRequestOutcome.Unknown,
            },
            edit.ImpedimentId);
    }

    private static RoadmapReplicaDocument RoadmapDocumentOf(TaskFeedDocument document) => document switch
    {
        TaskFeedDocument.Plan => RoadmapReplicaDocument.Plan,
        TaskFeedDocument.Pace => RoadmapReplicaDocument.Pace,
        _ => throw new ArgumentOutOfRangeException(nameof(document), document, null),
    };
}
