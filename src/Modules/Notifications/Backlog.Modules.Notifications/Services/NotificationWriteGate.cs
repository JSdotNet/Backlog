namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// The one gate every change to a notification passes through, one per process (local ADR 0039 §2):
/// racing replies are taken in turn, so the first valid one wins and every later one finds it answered. A
/// singleton the write handlers share; a read never takes it.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-first-valid-reply-wins</remarks>
public sealed class NotificationWriteGate : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Runs <paramref name="write"/> alone, and answers what it answered.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await write().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
