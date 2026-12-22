using Backlog.Desktop.Composition.Shell;
using System.Text.Json;

using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Factory tab's settings panel, collapsed or not (local ADR 0094 §23), is kept in the
/// shell's navigation file as <c>factoryPanelCollapsed</c>, written only while collapsed, so a
/// device that never collapses it keeps the file it had.
/// </summary>
public sealed class ShellFactoryViewPreferencesTests
{
    [Fact]
    public void The_panel_is_expanded_until_collapsed()
    {
        using var file = new TempShellNavigationFile();

        Assert.False(new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path)).PanelCollapsed);
    }

    [Fact]
    public void A_collapse_round_trips_under_its_stored_name_and_expanding_drops_the_key()
    {
        using var file = new TempShellNavigationFile();
        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        preferences.SetPanelCollapsed(true);

        using (var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path)))
        {
            Assert.True(written.RootElement.GetProperty("factoryPanelCollapsed").GetBoolean());
        }

        var restarted = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));
        Assert.True(restarted.PanelCollapsed);

        restarted.SetPanelCollapsed(false);
        Assert.DoesNotContain("factoryPanelCollapsed", ShellNavigationStoreTests.Written(file.Path), StringComparison.Ordinal);
        Assert.False(new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path)).PanelCollapsed);
    }

    [Fact]
    public void A_file_written_before_the_panel_could_collapse_reads_back_unchanged()
    {
        const string before = """{"lastSurface":"Workspace","lastView":"factory"}""";
        using var file = new TempShellNavigationFile();
        File.WriteAllText(file.Path, before);

        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        Assert.False(preferences.PanelCollapsed);
        // Expanding a panel already expanded writes nothing.
        preferences.SetPanelCollapsed(false);
        Assert.Equal(before, ShellNavigationStoreTests.Written(file.Path));
    }
}
