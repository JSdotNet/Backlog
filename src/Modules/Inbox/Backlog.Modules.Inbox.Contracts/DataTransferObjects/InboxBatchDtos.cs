
namespace Backlog.Modules.Inbox.Contracts.DataTransferObjects;

/// <summary>
/// What one act run across several items did: the items it changed, and the ones it could not, each with the
/// reason. Two lists rather than a <see cref="Result"/>: each item is its own command and save, with no
/// transaction over them (guideline 0006; .devbook/domain/inbox/requirements.md#requirement-each-item-is-decided-by-its-own-act).
/// </summary>
/// <param name="Changed">The items the command accepted, in the order asked.</param>
/// <param name="Failed">The items it refused, in the order asked.</param>
public sealed record InboxBatchResultDto(
    IReadOnlyList<Guid> Changed,
    IReadOnlyList<InboxBatchFailureDto> Failed)
{
    /// <summary>Asked about nothing, so nothing happened.</summary>
    public static readonly InboxBatchResultDto Nothing = new([], []);

    /// <summary>Runs <paramref name="handle"/> — one command — once per distinct id, in the order asked,
    /// and answers which changed and which were refused with what. Nothing for no ids.</summary>
    public static async Task<InboxBatchResultDto> EachAsync(IReadOnlyList<Guid> ids, Func<Guid, Task<Result>> handle)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(handle);

        if (ids.Count == 0) return Nothing;

        var changed = new List<Guid>();
        var failed = new List<InboxBatchFailureDto>();

        foreach (var id in ids.Distinct())
        {
            var result = await handle(id).ConfigureAwait(false);

            if (result is Failure { Error: var firstError }) failed.Add(new InboxBatchFailureDto(id, firstError));
            else changed.Add(id);
        }

        return new InboxBatchResultDto(changed, failed);
    }
}

/// <summary>One item a batch could not change, and the error its own command
/// answered with.</summary>
public sealed record InboxBatchFailureDto(Guid Id, Error Error);

/// <summary>
/// Several items routed together as one plan import — a <em>batch</em>, the
/// Inbox's word for a set routed at once. The same facts as routing each on its
/// own, plus the one tag every entry of the batch shares.
/// </summary>
/// <param name="Items">The items to route, each with its own repositories, in
/// the order asked.</param>
/// <param name="PlanTag">The plan tag the batch's entries share, sigil included
/// (<c>+reading-1a2b3c4d</c>): Work's <c>import_plan_id</c> for the batch, and
/// new for every batch so a later one never clears an earlier one's entries.</param>
public sealed record InboxBatchRouteRequestDto(
    IReadOnlyList<InboxRouteRequestDto> Items,
    string PlanTag);

/// <summary>
/// What Work's side made of a batch, item by item; items the adapter could not put into the document are left
/// out and named in <paramref name="Refused"/>, the rest imported together.
/// </summary>
/// <param name="Routed">The items imported, in the order of the request, each with only its own task ids in the order of its repositories.</param>
/// <param name="Refused">The items left out of the document, or whose entries did not all come back, each with its reason, in the order of the request.</param>
/// <param name="DocumentRefused">Work's own refusal of the whole document, when it gave one (<paramref name="Routed"/> is then empty);
/// null when the import went through, or when no item was left to send.</param>
public sealed record InboxBatchTargetResultDto(
    IReadOnlyList<InboxRoutedDto> Routed,
    IReadOnlyList<InboxBatchFailureDto> Refused,
    Error? DocumentRefused = null);

