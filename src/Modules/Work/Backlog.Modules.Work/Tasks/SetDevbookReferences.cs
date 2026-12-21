using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>SetDevbookReferences</c> use case, one file (local ADR 0085 §6).</summary>
public static class SetDevbookReferences
{
    /// <summary>
    /// Points a task at the Devbook pages and chapters it is about, replacing the
    /// whole list — an empty one clears it. Existence is not checked; see
    /// <see cref="TaskDevbookReference"/>. A use case of its own because the text save
    /// neither writes nor clears the references.
    /// </summary>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
    /// null to replace the list on whatever the store holds.</param>
    public sealed record Command(
        Guid Id,
        IReadOnlyList<string> References,
        DateTimeOffset? ExpectedUpdatedAt = null);

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        /// <summary>The code a refused reference fails with. Displayed rather than
        /// branched on, so it is not one of <c>TaskEntryErrorCodes</c>.</summary>
        public const string InvalidReferenceCode = "entry.invalid_devbook_reference";

        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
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
            return entry.ToDto();
        }

        private static Error InvalidReference(string? reference) => Error.Validation(
            InvalidReferenceCode,
            $"`{reference}` is not a Devbook reference — write a page path with a folder or a .md ending, optionally followed by #anchor, or a Brain note as #brain:<path>.");
    }
}
