using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.FileSystem;

/// <summary>
/// The question relay's <see cref="PresenceSettings"/> on this desktop, kept in the
/// workspace settings file's notification row (local ADR 0094 §8,
/// <c>.devbook/domain/sessions/domain.md#presence</c>). The file is the workspace
/// store's; what the row means is decided here: an absent value reads as
/// <see cref="PresenceSettings.Default"/>, and a row that does not read as settings
/// <see cref="SetPresence"/> would have kept reads as the defaults, the way a
/// hand-edited port or schedule does.
/// </summary>
public sealed class WorkspacePresenceSettings
{
    private readonly WorkspaceSettingsStore _store;

    public WorkspacePresenceSettings(WorkspaceSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
    }

    /// <summary>The settings in force: the stored row read, or the defaults.</summary>
    public PresenceSettings Presence => Read(_store.StoredPresence);

    /// <summary>Raised when the stored row changes.</summary>
    public event Action? PresenceChanged
    {
        add => _store.PresenceChanged += value;
        remove => _store.PresenceChanged -= value;
    }

    /// <summary>
    /// Changes the notification settings the question relay reads. Settings out of range
    /// are answered with a sentence and leave the stored ones unchanged; the in-memory
    /// value moves even when the write fails, the way every workspace setter behaves.
    /// The defaults are stored as no row at all.
    /// </summary>
    public string? SetPresence(PresenceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Problem() is { } problem) return problem;

        if (settings == Presence) return null;

        return _store.SetStoredPresence(settings == PresenceSettings.Default
            ? null
            : new StoredPresence(
                (int)settings.AwayAfter.TotalMinutes,
                (int)settings.NotifyAfter.TotalMinutes));
    }

    private static PresenceSettings Read(StoredPresence? stored)
    {
        if (stored is null) return PresenceSettings.Default;

        var defaults = PresenceSettings.Default;
        var settings = new PresenceSettings(
            stored.AwayAfterMinutes is int away ? TimeSpan.FromMinutes(away) : defaults.AwayAfter,
            stored.NotifyAfterMinutes is int notify ? TimeSpan.FromMinutes(notify) : defaults.NotifyAfter);

        return settings.Problem() is null ? settings : defaults;
    }
}
