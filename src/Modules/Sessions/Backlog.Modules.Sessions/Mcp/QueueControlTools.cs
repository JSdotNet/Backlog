namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The name <see cref="SetDispatchPaused"/> publishes, for the tool set's scopes and notices. Its
/// own group (<see cref="SessionsMcpTools.QueueControl"/>) behind <c>session-requests</c>.
/// </summary>
public static class QueueControlTools
{
    internal const string SetDispatchPaused = global::Backlog.Modules.Sessions.SetDispatchPaused.Tool.Name;
}

/// <summary>What <c>set_dispatch_paused</c> answers.</summary>
/// <param name="Paused">Whether the queue is paused, read back after the write.</param>
public sealed record DispatchPausedPayload(bool Paused);
