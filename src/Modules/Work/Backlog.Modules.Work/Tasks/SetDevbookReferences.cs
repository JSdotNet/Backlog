using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>SetDevbookReferences</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class SetDevbookReferencesHandler(ITaskRepository entries)
    : ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>
{
    /// <summary>The code a refused reference fails with. Displayed rather than
    /// branched on, so it is not one of <c>TaskEntryErrorCodes</c>.</summary>
    public const string InvalidReferenceCode = "entry.invalid_devbook_reference";

    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<SetDevbookReferences.Response>> Handle(SetDevbookReferences.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<SetDevbookReferences.Response>> HandleCore(SetDevbookReferences.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Read before the entry is loaded, so a list the aggregate would refuse
        // fails as a value naming what was wrong rather than as its exception.
        var references = command.References ?? [];
        foreach (var reference in references)
        {
            if (!TaskDevbookReference.TryParse(reference, out _)) return InvalidReference(reference);
        }

        var entry = await entries.GetAsync(command.Id, cancellationToken);
        if (entry is null) return NotFound;

        _ = entry.RequireLoadedAt(command.ExpectedUpdatedAt) switch
        {
            Ok => true,
            Failure => throw new StaleTaskWriteException(entry.Id),
        };

        entry.SetDevbookReferences(references);

        await entries.SaveAsync(entry, cancellationToken);
        return new SetDevbookReferences.Response(entry.ToView());
    }

    private static Error InvalidReference(string? reference) => Error.Validation(
        InvalidReferenceCode,
        $"`{reference}` is not a Devbook reference — write a page path with a folder or a .md ending, optionally followed by #anchor, or a Brain note as #brain:<path>.");
}
