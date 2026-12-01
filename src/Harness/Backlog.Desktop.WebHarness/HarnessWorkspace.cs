using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.WebHarness;

/// <summary>
/// The workspace this harness composes when <c>BACKLOG_DESKTOP_WORKSPACE_PATH</c> names one.
/// <para>
/// Opt-in. Unset, the harness composes the per-user workspace every worktree's harness shares
/// (<c>Backlog.Debug</c>), as it always has. Set, <c>settings.json</c>, <c>backlog.db</c> and
/// the workspace's other files live under that folder, so a QA run can work on a seeded or
/// old-shape workspace without touching the shared one. The desktop head never reads it.
/// </para>
/// </summary>
internal static class HarnessWorkspace
{
    /// <summary>The store over <paramref name="folder"/>, or null to keep the default
    /// workspace when no folder is named.</summary>
    public static Func<IServiceProvider, WorkspaceSettingsStore>? SettingsFrom(string? folder) =>
        string.IsNullOrWhiteSpace(folder)
            ? null
            : _ =>
            {
                var root = Path.GetFullPath(folder);
                return new WorkspaceSettingsStore(root, Path.Combine(root, "settings.json"));
            };
}
