using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>CompleteLinkedTask</c> use case, one file (local ADR 0085 §6).</summary>
public static partial class CompleteLinkedTask
{
    /// <summary>
    /// Finishes a linked task's item at its source, because the person finished the
    /// task here: GitHub closes the issue as completed, spec-manager moves the item to
    /// the product's first end status. The write-back ADR 0096 planned as a later
    /// slice behind a setting (§18).
    /// <para>
    /// Asked by <see cref="LinkedTaskWriteBack"/> after a save took the task to Done,
    /// never by the sync: a Done the source brought is already Done there.
    /// </para>
    /// </summary>
    public sealed record Command(Guid TaskId);

    /// <summary>
    /// Asks the task's connector to finish its item, and records a refusal on the task. Asked only
    /// when, as the handler runs, the linked task is Done, its recorded source state is neither Done
    /// nor Dropped, the connector says <see cref="TaskConnectorCapabilities.CanComplete"/> and the
    /// target has <see cref="ConnectedTarget.CompleteAtSource"/> on, enabled or not. Writes only
    /// <see cref="SourceRef.WriteBackRefusal"/>: the first line of the source's answer, at most
    /// <see cref="RefusalLimit"/> characters; an unrequested cancellation is a refusal too.
    /// </summary>
    /// <remarks>Decision: local ADR 0096 §18. The status and source state are left for the sync, so a
    /// fetch that lags the write does not read as the source reopening the item.</remarks>
    public sealed partial class Handler(
        IEnumerable<ITaskConnector> connectors,
        ITaskRepository tasks,
        IConnectedTargets targets,
        ILogger<Handler>? log = null)
        : ICommandHandler<Command, Result<CompleteLinkedTask.Outcome>>
    {
        /// <summary>The longest refusal recorded, in characters, ellipsis included.</summary>
        internal const int RefusalLimit = 300;

        /// <summary>What a source that did not answer in time is recorded as.</summary>
        internal const string TimedOut = "The source did not answer in time; the item may not have been completed there.";

        private readonly ILogger _log = log ?? NullLogger<Handler>.Instance;

        public async Task<Result<CompleteLinkedTask.Outcome>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var task = await tasks.GetAsync(command.TaskId, cancellationToken);
            if (task?.SourceRef is not { } source || task.Status != EntryStatus.Done) return CompleteLinkedTask.Outcome.NotAsked;
            if (source.NormalisedState is NormalisedSourceState.Done or NormalisedSourceState.Dropped) return CompleteLinkedTask.Outcome.NotAsked;

            var connector = connectors.FirstOrDefault(candidate =>
                string.Equals(candidate.Descriptor.Id, source.ConnectorId, StringComparison.Ordinal));
            if (connector is null || !connector.Capabilities.CanComplete) return CompleteLinkedTask.Outcome.NotAsked;

            if (targets.Get(source.ConnectorId, source.Target) is not { CompleteAtSource: true }) return CompleteLinkedTask.Outcome.NotAsked;

            string? refusal;
            try
            {
                refusal = await connector.CompleteAsync(source, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // A connector should answer a refusal rather than throw one, but a source
                // that could not be reached is a refusal all the same: the person needs to
                // see that their item is still open there. A cancellation nobody here asked
                // for is a timeout, and the source may have acted on the request regardless.
                LogCompletionThrew(_log, ex, source.ConnectorId, source.DisplayKey);
                refusal = ex is OperationCanceledException ? TimedOut
                    : string.IsNullOrWhiteSpace(ex.Message) ? "The source could not be reached."
                    : ex.Message;
            }

            refusal = Shorten(refusal);

            await RecordAsync(command.TaskId, source, refusal, cancellationToken);

            if (refusal is not null)
            {
                LogCompletionRefused(_log, source.ConnectorId, source.DisplayKey, refusal);
                return CompleteLinkedTask.Outcome.Refused;
            }

            return CompleteLinkedTask.Outcome.Completed;
        }

        /// <summary>The first line of <paramref name="refusal"/>, trimmed, and cut to
        /// <see cref="RefusalLimit"/> with an ellipsis; null for none. A refusal that is
        /// blank on its first line is read from its first line that is not.</summary>
        internal static string? Shorten(string? refusal)
        {
            if (refusal is null) return null;

            var line = refusal
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
            if (string.IsNullOrEmpty(line)) return "The source refused.";

            return line.Length <= RefusalLimit ? line : string.Concat(line.AsSpan(0, RefusalLimit - 1).TrimEnd(), "…");
        }

        /// <summary>
        /// Writes the answer onto the task as it is now, not as it was read before the
        /// source was asked. A task deleted meanwhile, or now following another
        /// item, is left alone; a refusal is not recorded on a task the person has
        /// reopened, because reopening is what clears one.
        /// </summary>
        private async Task RecordAsync(Guid taskId, SourceRef asked, string? refusal, CancellationToken cancellationToken)
        {
            var current = await tasks.GetAsync(taskId, cancellationToken);
            if (current?.SourceRef is not { } held) return;
            if (!string.Equals(held.ConnectorId, asked.ConnectorId, StringComparison.Ordinal)
                || !string.Equals(held.ExternalId, asked.ExternalId, StringComparison.Ordinal))
            {
                return;
            }

            if (refusal is not null && current.Status != EntryStatus.Done) return;

            var recorded = held with { WriteBackRefusal = refusal };

            // Nothing to say is nothing to save: a success with no refusal to clear must
            // not restamp the task, or this machine would win last-write-wins for nothing.
            if (Equals(recorded, held)) return;

            current.SetSourceRef(recorded);
            await tasks.SaveAsync(current, cancellationToken);
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Completing {Connector} item {Item} at the source threw.")]
        private static partial void LogCompletionThrew(ILogger logger, Exception exception, string connector, string item);

        [LoggerMessage(Level = LogLevel.Information, Message = "{Connector} refused to complete {Item}: {Refusal}")]
        private static partial void LogCompletionRefused(ILogger logger, string connector, string item, string refusal);
    }

    /// <summary>What one write-back did.</summary>
    public enum Outcome
    {
        /// <summary>The source was not asked: the task is not a linked task that is
        /// done here and open there, its target is not connected or has
        /// <see cref="ConnectedTarget.CompleteAtSource"/> off, or its connector is not
        /// installed or cannot complete.</summary>
        NotAsked,

        /// <summary>The source finished the item.</summary>
        Completed,

        /// <summary>The source refused, and the task says why.</summary>
        Refused,
    }
}
