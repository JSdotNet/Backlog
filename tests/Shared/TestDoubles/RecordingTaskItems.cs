using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Tests;

/// <summary>The Tasks facade, recording what it is asked and answering the
/// way the real one would in shape: a saved entry with a fresh id, and an
/// import result naming one entry per top-level heading.</summary>
internal sealed class RecordingTaskItems(int existing = 0) : TaskHandlersDouble
{
    public List<(Guid Id, string RawText, int Order, string? SourceInboxId)> Saves { get; } = [];

    public List<(string RawText, string? DefaultRepo, string? SourceInboxId, IReadOnlyDictionary<string, string>? SourceInboxIds)> Imports { get; } = [];

    /// <summary>What the import answers with instead of entries.</summary>
    public Error? FailImportWith { get; init; }

    /// <summary>Every entry an import answered with.</summary>
    public List<TaskView> Created { get; } = [];

    /// <summary>An <c>id:</c> the import leaves out of its answer, as if it
    /// had made no entry for it.</summary>
    public string? LeaveOut { get; init; }

    /// <summary>Which save, counted from one, answers with a failure.</summary>
    public int? FailOnSave { get; init; }

    /// <summary>Entries the list answers with after the <c>existing</c> ones, by the id and
    /// title a test gave them.</summary>
    public List<(Guid Id, string Title)> Held { get; } = [];

    public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TaskView>>(
            [.. Enumerable.Range(0, existing).Select(i => Entry(Guid.NewGuid(), $"Existing {i}")), .. Held.Select(held => Entry(held.Id, held.Title))]);

    public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default)
    {
        if (FailOnSave == Saves.Count + 1)
        {
            return Task.FromResult(Result.Failure<SaveTaskFromText.Response>(Error.Validation("entry.needs_title", "An entry needs a title line before it can be saved.")));
        }

        var created = Guid.NewGuid();
        Saves.Add((created, rawText, order, sourceInboxId));
        return Task.FromResult(Result.Success(new SaveTaskFromText.Response(Entry(created, EntryTextParser.Parse(rawText).Title))));
    }

    public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default)
    {
        Imports.Add((rawText, defaultRepo, sourceInboxId, sourceInboxIds));

        if (FailImportWith is { } error) return Task.FromResult(Result.Failure<ImportPlan.Response>(error));

        // Answered in reverse, so a caller that matched entries to items by
        // position rather than by id would be caught.
        var entries = EntryTextParser.SplitSegments(rawText)
            .Select(EntryTextParser.Parse)
            .Where(parsed => parsed.ImportItemId is null || parsed.ImportItemId != LeaveOut)
            .Select(parsed => Entry(Guid.NewGuid(), parsed.Title) with { ImportItemId = parsed.ImportItemId, RepoIds = parsed.RepoIds })
            .Reverse()
            .ToList();
        Created.AddRange(entries);

        return Task.FromResult(Result.Success(new ImportPlan.Response(entries.Count, 0, 0, 0, 0, entries)));
    }

    /// <summary>What every delete answers with instead of success — the way the real port
    /// answers one the store refused, such as <c>tasks.stale_write</c> — once
    /// <see cref="DeletesBeforeRefusing"/> deletes have succeeded.</summary>
    public Error? RefuseDeletesWith { get; init; }

    /// <summary>How many deletes succeed before <see cref="RefuseDeletesWith"/> answers:
    /// none by default, so a refusal midway through several is one above zero.</summary>
    public int DeletesBeforeRefusing { get; init; }

    /// <summary>Every id a delete was asked for, in order, refused or not.</summary>
    public List<Guid> Deletes { get; } = [];

    public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Deletes.Add(id);

        return Task.FromResult(RefuseDeletesWith is { } refusal && Deletes.Count > DeletesBeforeRefusing ? Result.Failure(refusal) : Result.Success());
    }

    public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());

    public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success(0));

    public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success(0));

    public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success(0));

    private static TaskView Entry(Guid id, string title) =>
        new(id, title, string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Draft, null, [], 0, 0, 0, []);
}
