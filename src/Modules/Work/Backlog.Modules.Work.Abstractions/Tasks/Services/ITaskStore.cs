namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Where the task store lives on disk: the root directory and the database path beneath it;
/// <c>ITaskRepository</c> reads and writes the tasks themselves.
/// <para>
/// The setting is kept in a fixed per-user location, not the workspace, since a pointer that
/// moves with what it points at is no pointer. The Inbox folder is not here: no context owns
/// another's folder. The adapter's GitHub-backed members stay off this port, as an abstractions
/// project may not reference infrastructure; do not add them here.
/// </para>
/// </summary>
public interface ITaskStore
{
    /// <summary>Raised after the store moves, so open views can reload.</summary>
    event Action? RootChanged;

    /// <summary>Where tasks live when nothing has been configured.</summary>
    string DefaultRootDirectory { get; }

    /// <summary>Where tasks live right now. Read per call rather than
    /// handed over once, so pointing the app at a different folder takes effect
    /// without restarting it.</summary>
    string RootDirectory { get; }

    bool IsDefaultRoot { get; }

    /// <summary>The database file the tasks are kept in — shown on the settings
    /// page so it can be found in a file manager, and so it is obvious what to
    /// copy for a backup.</summary>
    string DatabasePath { get; }

    /// <summary>Points the app at a different folder. Returns an error message
    /// when the folder cannot be used, rather than throwing — a bad path typed
    /// into a settings field is an ordinary thing to do, not an exception.</summary>
    string? TryUseRoot(string? path);

    /// <summary>Returns the app to its default per-user folder.</summary>
    string? ResetToDefault();
}
