namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The notification settings row of the workspace settings file as it is stored: away
/// after, notify after and dialog wait, each in whole minutes and null when absent. What
/// the values mean, their defaults and the ranges they must fall in, is the Sessions
/// context's (local ADR 0041); this project keeps the file only (local ADR 0074 §1).
/// </summary>
public sealed record StoredPresence(int? AwayAfterMinutes, int? NotifyAfterMinutes, int? DialogWaitMinutes);
