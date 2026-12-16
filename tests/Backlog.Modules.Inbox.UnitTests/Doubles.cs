using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>Items the way the tests want them: captured at a known instant,
/// through a known channel, with nothing else decided.</summary>
internal static class Items
{
    public static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    public static InboxItem Manual(string title = "Call the dentist") =>
        InboxItem.Capture(
            title,
            new InboxSource(InboxEnumMap.ManualChannel, Person: null),
            sourceUrl: null,
            ContentKind.Text,
            capturedAt: Noon,
            receivedAt: Noon,
            replicaBacked: false);

    public static InboxItem FromPhone(string title = "Call the dentist", Guid? id = null) =>
        InboxItem.FromCapture(
            id ?? Guid.CreateVersion7(),
            title,
            new InboxSource("mobile", Person: null),
            sourceUrl: null,
            ContentKind.Text,
            capturedAt: Noon,
            receivedAt: Noon.AddMinutes(5));
}

/// <summary>
/// The Tasks side of routing, recorded rather than performed: every request it
/// was handed, and the ids it answered with. Fails on demand so the handlers'
/// "the item is not touched" rule can be asserted.
/// </summary>
internal sealed class FakeBacklogTarget : IInboxBacklogTarget
{
    public List<InboxRouteRequestDto> Requests { get; } = [];

    public Error? FailWith { get; set; }

    public Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(InboxRouteRequestDto request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);

        if (FailWith is { } error) return Task.FromResult(Result.Failure<IReadOnlyList<Guid>>(error));

        // One id per repository, or one for none — the adapter's own rule,
        // mirrored so the handler's assertions about counts mean something.
        var count = Math.Max(request.RepoIds.Count, 1);
        return Task.FromResult(Result.Success<IReadOnlyList<Guid>>(
            [.. Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7())]));
    }

    public List<InboxBatchRouteRequestDto> BatchRequests { get; } = [];

    /// <summary>Items the adapter leaves out of a batch, and why — standing in
    /// for its per-item checks.</summary>
    public Dictionary<Guid, Error> RefuseItems { get; } = [];

    public Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(
        InboxBatchRouteRequestDto request,
        CancellationToken cancellationToken = default)
    {
        BatchRequests.Add(request);

        var refused = request.Items
            .Where(item => RefuseItems.ContainsKey(item.InboxItemId))
            .Select(item => new InboxBatchFailureDto(item.InboxItemId, RefuseItems[item.InboxItemId]))
            .ToList();
        var sent = request.Items.Where(item => !RefuseItems.ContainsKey(item.InboxItemId)).ToList();

        if (FailWith is { } error) return Task.FromResult(new InboxBatchTargetResultDto([], refused, error));

        // The same one-per-repository rule, item by item.
        return Task.FromResult(new InboxBatchTargetResultDto(
            [
                .. sent.Select(item => new InboxRoutedDto(
                    item.InboxItemId,
                    [.. Enumerable.Range(0, Math.Max(item.RepoIds.Count, 1)).Select(_ => Guid.CreateVersion7())])),
            ],
            refused));
    }

    /// <summary>Every deletion an undone route asked for, in order.</summary>
    public List<IReadOnlyList<Guid>> Deletions { get; } = [];

    /// <summary>What a deletion answers with instead of success — standing in
    /// for the adapter's "has started" check, which the module never sees.</summary>
    public Error? FailDeleteWith { get; set; }

    public Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken = default) =>
        DeleteRoutedTasksAsync(taskIds, madeDone: false, cancellationToken);

    /// <summary>Whether each deletion, in order, was Done now's — allowed to
    /// delete the Done entry the route made.</summary>
    public List<bool> DeletionsMadeDone { get; } = [];

    /// <summary>The change set current at each task deletion, in order.</summary>
    public List<Backlog.SharedKernel.Changes.ChangeSet?> DeletionChangeSets { get; } = [];

    public Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, bool madeDone, CancellationToken cancellationToken = default)
    {
        Deletions.Add(taskIds);
        DeletionsMadeDone.Add(madeDone);
        DeletionChangeSets.Add(Backlog.SharedKernel.Changes.ChangeContext.Current);

        return Task.FromResult(FailDeleteWith is { } error ? Result.Failure(error) : Result.Success());
    }
}

/// <summary>The backlog's tasks, as the test lists them — the open ones for
/// the open read, every one for the other, archived ones being the test's to
/// leave out — and how many times they were asked for.</summary>
internal sealed class FakeTaskReferences(params InboxTaskReferenceDto[] tasks) : IInboxTaskReferences
{
    public int Calls { get; private set; }

    public Task<IReadOnlyList<InboxTaskReferenceDto>> OpenTasksAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<InboxTaskReferenceDto>>([.. tasks.Where(task => task.IsOpen)]);
    }

    public Task<IReadOnlyList<InboxTaskReferenceDto>> AllTasksAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<InboxTaskReferenceDto>>(tasks);
    }
}
