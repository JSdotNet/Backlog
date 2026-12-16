using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// Answers <see cref="ITaskStore"/> over the workspace settings: where the tasks
/// are kept, not what is in them.
/// <para>
/// A thin pass-through, deliberately its own type: the settings store answers other
/// audiences the module may not see.
/// </para>
/// </summary>
public sealed class WorkspaceTaskStore(WorkspaceSettingsStore settings) : ITaskStore
{
    public event Action? RootChanged
    {
        add => settings.RootChanged += value;
        remove => settings.RootChanged -= value;
    }

    public string DefaultRootDirectory => settings.DefaultRootDirectory;

    public string RootDirectory => settings.RootDirectory;

    public bool IsDefaultRoot => settings.IsDefaultRoot;

    public string DatabasePath => settings.DatabasePath;

    public string? TryUseRoot(string? path) => settings.TryUseRoot(path);

    public string? ResetToDefault() => settings.ResetToDefault();
}
