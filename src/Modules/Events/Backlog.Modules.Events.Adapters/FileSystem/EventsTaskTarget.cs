using System.Text.RegularExpressions;

using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Events.Adapters.FileSystem;

/// <summary>
/// Answers Events' <see cref="IEventTaskTarget"/> over Work's published <see cref="ITaskItems"/>
/// and <see cref="ITaskChangeSignal"/>: the one place an event's prep or harvest task becomes entry text.
/// <para>
/// Here and not in either module, for the reason the Inbox's backlog target is: Events may not
/// see Tasks, and Tasks never learns of the event (local ADR 0050 §3). The text is the title
/// line and the type word, nothing else — no <c>repo:</c> token, so the task lands under the
/// Brain scope (local ADR 0027 §2), and no tag, body or link naming the event.
/// </para>
/// <para>
/// The title is written as one line, every whitespace run one space, so nothing in it can start
/// a step, a second entry or a fence. A <c>#word</c> in it is a tag, as on any typed title line.
/// </para>
/// </summary>
internal sealed partial class EventsTaskTarget(ITaskItems tasks, ITaskChangeSignal signal, TimeProvider? clock = null) : IEventTaskTarget
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public event Action? Changed
    {
        add => signal.Changed += value;
        remove => signal.Changed -= value;
    }

    public async Task<Result<string>> FileAsync(string title, CancellationToken cancellationToken = default)
    {
        // Appended after everything the person has ranked, as a row typed at the bottom is.
        var order = await tasks.CountAsync(cancellationToken).ConfigureAwait(false);

        var saved = await tasks.SaveFromTextAsync(null, Compose(title), order, cancellationToken: cancellationToken).ConfigureAwait(false);

        return saved switch
        {
            Ok<SavedTaskDto>(var filed) => filed.Entry.Id.ToString("D"),
            Error error => error,
            Failure failure => failure,
        };
    }

    public async Task<Result<bool>> FileOnceAsync(string taskId, string title, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(taskId, out var id)) return Result.Failure<bool>(TaskIdMalformed);

        // The same text and the same place at the bottom as a prep task; only the id is the caller's.
        var order = await tasks.CountAsync(cancellationToken).ConfigureAwait(false);

        return await tasks.CreateFromTextIfAbsentAsync(id, Compose(title), order, cancellationToken).ConfigureAwait(false);
    }

    private static readonly Error TaskIdMalformed =
        Error.Validation("event_task.id_malformed", "A task id is a GUID.");

    public async Task<IReadOnlyDictionary<string, EventTaskFactsDto>> LookupAsync(
        IReadOnlyCollection<string> taskIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);

        var found = new Dictionary<string, EventTaskFactsDto>(StringComparer.Ordinal);
        foreach (var taskId in taskIds.Distinct(StringComparer.Ordinal))
        {
            if (!Guid.TryParse(taskId, out var id)) continue;

            if (await tasks.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                found[taskId] = new EventTaskFactsDto(taskId, entry.Title, StatusWord(entry.Status));
            }
        }

        return found;
    }

    public async Task<Result> CompleteAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(taskId, out var id) || await tasks.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } entry)
            return Result.Failure(EventsErrors.TaskNotInBacklog());

        if (entry.Status is EntryStatus.Done or EntryStatus.Archived) return Result.Success();

        // The Tasks pane's tick (TasksDesktopState.ToggleCompletedAsync), so the task lands under
        // Completed: ticked off on the local day, Done, and its steps with it. Written into the
        // text and not through EntryStatusFlow, which refuses Draft to Done — a filed harvest
        // task is a Draft, and a person ticking it may.
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var rewritten = EntryTextParser.WithStatus(
            EntryTextParser.WithCompletedOn(EntryTextParser.ToRawText(entry), today),
            EntryStatus.Done,
            cascadeSubItems: true);

        var saved = await tasks.SaveFromTextAsync(entry.Id, rewritten, entry.Order, cancellationToken: cancellationToken).ConfigureAwait(false);

        return saved switch
        {
            Ok<SavedTaskDto> => Result.Success(),
            Error error => error,
            Failure failure => failure,
        };
    }

    /// <summary>A prep or harvest task's whole text: its title as one heading line, then the type word.</summary>
    internal static string Compose(string title) =>
        "# " + WhitespaceRun().Replace((title ?? string.Empty).Trim(), " ") + "\n`task`\n";

    private static string StatusWord(EntryStatus status) => status switch
    {
        EntryStatus.Draft => "Draft",
        EntryStatus.Ready => "Ready",
        EntryStatus.InProgress => "In progress",
        EntryStatus.Done => "Done",
        EntryStatus.Archived => "Archived",
        _ => status.ToString()
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();
}
