using Backlog.Desktop.Composition.Shell;
using System.Text.Json;

using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.UI;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Factory tab's view choices (local ADR 0094 §23) — the settings panel collapsed or not,
/// the Map or the Grid, and which way the map runs — are kept in the shell's navigation file,
/// each written only while off its default, so a device that never changes one keeps the file
/// it had.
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
    public void The_tab_opens_on_a_horizontal_Map_until_another_is_chosen()
    {
        using var file = new TempShellNavigationFile();
        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        Assert.Equal((FactoryView.Map, FactoryMapOrientation.Horizontal), (preferences.View, preferences.Orientation));
    }

    [Fact]
    public void The_Grid_round_trips_under_its_stored_name_and_the_Map_drops_the_key()
    {
        using var file = new TempShellNavigationFile();
        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        preferences.SetView(FactoryView.Grid);

        using (var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path)))
        {
            Assert.Equal("grid", written.RootElement.GetProperty("factoryView").GetString());
        }

        var restarted = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));
        Assert.Equal(FactoryView.Grid, restarted.View);

        restarted.SetView(FactoryView.Map);
        Assert.DoesNotContain("factoryView", ShellNavigationStoreTests.Written(file.Path), StringComparison.Ordinal);
        Assert.Equal(FactoryView.Map, new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path)).View);
    }

    [Fact]
    public void Vertical_round_trips_under_its_stored_name_and_Horizontal_drops_the_key()
    {
        using var file = new TempShellNavigationFile();
        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        preferences.SetOrientation(FactoryMapOrientation.Vertical);

        using (var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path)))
        {
            Assert.Equal("vertical", written.RootElement.GetProperty("factoryMapOrientation").GetString());
        }

        var restarted = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));
        Assert.Equal(FactoryMapOrientation.Vertical, restarted.Orientation);

        restarted.SetOrientation(FactoryMapOrientation.Horizontal);
        Assert.DoesNotContain("factoryMapOrientation", ShellNavigationStoreTests.Written(file.Path), StringComparison.Ordinal);
        Assert.Equal(FactoryMapOrientation.Horizontal, new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path)).Orientation);
    }

    [Fact]
    public void A_stored_view_or_orientation_it_does_not_know_reads_as_the_default()
    {
        using var file = new TempShellNavigationFile();
        File.WriteAllText(file.Path, """{"factoryView":"board","factoryMapOrientation":"diagonal"}""");

        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        Assert.Equal((FactoryView.Map, FactoryMapOrientation.Horizontal), (preferences.View, preferences.Orientation));
    }

    [Fact]
    public void A_file_written_before_the_panel_could_collapse_reads_back_unchanged()
    {
        const string before = """{"lastSurface":"Workspace","lastView":"factory"}""";
        using var file = new TempShellNavigationFile();
        File.WriteAllText(file.Path, before);

        var preferences = new ShellFactoryViewPreferences(new ShellNavigationStore(file.Path));

        Assert.False(preferences.PanelCollapsed);
        // Choosing what is already chosen writes nothing.
        preferences.SetPanelCollapsed(false);
        preferences.SetView(FactoryView.Map);
        preferences.SetOrientation(FactoryMapOrientation.Horizontal);
        Assert.Equal(before, ShellNavigationStoreTests.Written(file.Path));
    }
}
