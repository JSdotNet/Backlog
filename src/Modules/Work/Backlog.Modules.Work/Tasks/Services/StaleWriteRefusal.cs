using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// Answers a write the store refused as <see cref="StaleTaskWrites.StaleWrite"/>. The repository
/// refuses a save built on an older version by throwing <see cref="StaleTaskWriteException"/>, so a
/// writer that does not expect it fails loudly; a task handler that its callers — the editor, the
/// MCP tools, other modules — call directly answers the refusal as an ordinary failure, which the
/// unit of work then rolls back (local ADR 0085 §6, ADR 0086 §12).
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused</remarks>
internal static class StaleWriteRefusal
{
    /// <summary>Runs <paramref name="write"/> and answers a refused save as the stale-write failure.</summary>
    public static async Task<Result<T>> Run<T>(Func<Task<Result<T>>> write)
    {
        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (StaleTaskWriteException)
        {
            return StaleTaskWrites.StaleWrite;
        }
    }

    /// <summary>The same, for a write that answers no value.</summary>
    public static async Task<Result> Run(Func<Task<Result>> write)
    {
        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (StaleTaskWriteException)
        {
            return StaleTaskWrites.StaleWrite;
        }
    }
}
