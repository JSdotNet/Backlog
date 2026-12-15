using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Adapters.Work;

/// <summary>
/// Moves a run's Backlog entry along its lifecycle through Work's published surface, as the
/// <c>transition</c> tool does: a move the lifecycle does not draw changes nothing, a status the
/// entry already holds writes nothing, and sub-items are left alone. Work's entries are scoped
/// to a window, so each move resolves them in a scope of its own.
/// </summary>
public sealed class WorkEntryStatus(IServiceScopeFactory scopes) : IEntryStatusMover
{
    /// <inheritdoc />
    public async Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default)
    {
        var scope = scopes.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            if (scope.ServiceProvider.GetService<ITaskItems>() is not { } entries) return "This host composed no Tasks.";

            return await MoveAsync(entries, entryId, status, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Moves <paramref name="entryId"/> to <paramref name="status"/> through
    /// <paramref name="entries"/>; the refusal, or null once it holds the status.</summary>
    internal static async Task<string?> MoveAsync(ITaskItems entries, Guid entryId, string status, CancellationToken cancellationToken)
    {
        EntryStatus target;
        try
        {
            target = EnumMap.ParseStatus(status);
        }
        catch (FormatException)
        {
            return $"'{status}' is not a status.";
        }

        if (await entries.GetAsync(entryId, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return $"No entry {entryId:D}.";
        }

        if (entry.Status == target) return null;

        if (!EntryStatusFlow.IsAllowed(entry.Status, target))
        {
            return $"A {EnumMap.ToWire(entry.Status)} entry cannot move straight to {EnumMap.ToWire(target)}.";
        }

        var saved = await entries
            .SaveFromTextAsync(entry.Id, EntryTextParser.WithStatus(EntryTextParser.ToRawText(entry), target), entry.Order, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return saved switch
        {
            Ok<Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects.SavedTaskDto> => null,
            Error error => error.Message,
            Failure { Error: var error } => error.Message,
        };
    }
}
