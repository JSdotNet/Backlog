namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The notification settings row of the workspace settings file as it is stored: away
/// after and notify after, each in whole minutes and null when absent. A row an earlier
/// build wrote may still name <c>dialogWaitMinutes</c>; it is read past and dropped on the
/// next write (local ADR 0041, amended 2026-12-07). What
/// the values mean, their defaults and the ranges they must fall in, is the Sessions
/// context's (local ADR 0041); this project keeps the file only (local ADR 0074 §1).
/// </summary>
public sealed record StoredPresence(int? AwayAfterMinutes, int? NotifyAfterMinutes);
