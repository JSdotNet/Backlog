using Backlog.Infrastructure.Mcp;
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

namespace Backlog.Modules.Sessions.UnitTests.FileSystem;

/// <summary>
/// The presence settings kept in the workspace settings file's notification row: away
/// after and notify after, which the question relay reads on this desktop
/// (local ADR 0094 §8). The file is FileSystem's; the defaults and ranges are read here.
/// Every store is built on the test-seam constructor; nothing here touches
/// <c>%LOCALAPPDATA%</c>.
/// </summary>
public sealed class WorkspacePresenceSettingsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("workspace-notification-settings-tests");

    private string _root => _temp.Path;

    private string SettingsFile => Path.Combine(_root, "settings.json");

    private WorkspaceSettingsStore Workspace() => new(_root, SettingsFile, _ => null);

    private WorkspacePresenceSettings Store() => new(Workspace());

    private static readonly PresenceSettings Chosen =
        new(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30));

    [Fact]
    public void An_untouched_workspace_reads_the_defaults_and_writes_no_row()
    {
        var workspace = Workspace();

        Assert.Equal(PresenceSettings.Default, new WorkspacePresenceSettings(workspace).Presence);

        // Saving for another reason leaves the file without a notifications row.
        Assert.Null(workspace.SetMcpServerPort(6060));
        Assert.DoesNotContain("notifications", File.ReadAllText(SettingsFile), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Chosen_settings_survive_a_restart()
    {
        Assert.Null(Store().SetPresence(Chosen));

        Assert.Equal(Chosen, Store().Presence);
    }

    [Fact]
    public void Choosing_settings_announces_the_change_once()
    {
        var store = Store();
        var raised = 0;
        store.PresenceChanged += () => raised++;

        Assert.Null(store.SetPresence(Chosen));
        Assert.Null(store.SetPresence(Chosen));

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Settings_out_of_range_are_refused_and_the_stored_ones_kept()
    {
        var store = Store();

        var error = store.SetPresence(Chosen with { NotifyAfter = TimeSpan.FromHours(48) });

        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Equal(PresenceSettings.Default, store.Presence);
    }

    [Fact]
    public void Going_back_to_the_defaults_removes_the_row()
    {
        Assert.Null(Store().SetPresence(Chosen));
        Assert.Null(Store().SetPresence(PresenceSettings.Default));

        Assert.DoesNotContain("notifications", File.ReadAllText(SettingsFile), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(PresenceSettings.Default, Store().Presence);
    }

    [Fact]
    public void A_hand_edited_row_out_of_range_reads_as_the_defaults()
    {
        File.WriteAllText(SettingsFile, """{ "notifications": { "awayAfterMinutes": 0 } }""");

        Assert.Equal(PresenceSettings.Default, Store().Presence);
    }

    [Fact]
    public void A_row_naming_one_setting_keeps_the_defaults_for_the_others()
    {
        File.WriteAllText(SettingsFile, """{ "notifications": { "notifyAfterMinutes": 45 } }""");

        Assert.Equal(PresenceSettings.Default with { NotifyAfter = TimeSpan.FromMinutes(45) }, Store().Presence);
    }

    [Fact]
    public void A_row_an_earlier_build_wrote_with_a_dialog_wait_still_reads_and_drops_it_on_the_next_write()
    {
        File.WriteAllText(SettingsFile, """{ "notifications": { "awayAfterMinutes": 5, "dialogWaitMinutes": 240 } }""");

        Assert.Equal(PresenceSettings.Default with { AwayAfter = TimeSpan.FromMinutes(5) }, Store().Presence);

        Assert.Null(Store().SetPresence(Chosen));

        Assert.DoesNotContain("dialogWait", File.ReadAllText(SettingsFile), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Chosen, Store().Presence);
    }

    public void Dispose() => _temp.Dispose();
}
