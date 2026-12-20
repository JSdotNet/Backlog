namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The notification settings row of the workspace settings file as it is stored: away
/// after and notify after, each in whole minutes and null when absent. A stored
/// <c>dialogWaitMinutes</c> is read past and dropped on the next write. What the values
/// mean, their defaults and ranges, is the Sessions context's (local ADR 0094 §8).
/// </summary>
public sealed record StoredPresence(int? AwayAfterMinutes, int? NotifyAfterMinutes);
