using System.Text.Json;

using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Sync.Contracts;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class AppFeatureSettingsStoreTests
{
    /// <summary>
    /// A choice stored under <c>"pull-requests"</c> before the key moved from Sessions to
    /// Repositories (local ADR 0102) still decides the pull requests pane after
    /// it: the string is the persisted value, and the move kept it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pull_requests_choice_stored_before_the_key_moved_still_applies(bool enabled)
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            disabledFeatures = enabled ? Array.Empty<string>() : ["pull-requests"],
            enabledFeatures = enabled ? new[] { "pull-requests" } : []
        }));

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.Equal(enabled, store.IsEnabled(RepositoriesFeatures.PullRequests));
    }

    [Fact]
    public void Disabled_features_survive_a_restart()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);
        store.SetEnabled(TasksFeatures.GitHubIntegration, enabled: false);
        store.SetEnabled(AppFeatureKeys.CopilotCli, enabled: false);

        var restarted = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.False(restarted.IsEnabled(TasksFeatures.GitHubIntegration));
        Assert.False(restarted.IsEnabled(AppFeatureKeys.CopilotCli));
    }

    /// <summary>The settings screen draws two headings, so the catalog is ordered
    /// to match: every product area first, then everything cross-cutting. The
    /// screen partitions this list rather than holding an order of its own, which
    /// is what keeps "what you see" and "what the store was handed" the same
    /// sequence.</summary>
    [Fact]
    public void Features_are_listed_in_settings_order()
    {
        Assert.Equal(
            [
                // Product areas
                Backlog.Modules.Work.Contracts.Goals.GoalsFeatures.WeeklyReview,
                DevbookFeatures.LobesAtlas,
                DevbookFeatures.Search,
                DevbookFeatures.Editing,
                DevbookFeatures.Status,
                DevbookFeatures.BehaviourView,
                DevPcFeatures.SystemTools,
                SessionFeatures.Sessions,
                RepositoriesFeatures.PullRequests,
                SessionFeatures.SessionRequests,
                SyncFeatures.Sync,
                Backlog.Modules.Notifications.Contracts.NotificationsFeatures.Notifications,
                Backlog.Modules.Factory.Contracts.FactoryFeatures.Factory,
                Backlog.Modules.Events.Contracts.EventsFeatures.Events,

                // Cross-cutting
                TasksFeatures.GitHubIntegration,
                AppFeatureKeys.CopilotCli,
                AppFeatures.UsageMetrics
            ],
            AppFeatures.All.Select(feature => feature.Key));
    }

    /// <summary>The sections are derived from the catalog, and this is the half
    /// of that worth pinning: a feature cannot be shown under a heading and left
    /// out of the list, or listed under both.</summary>
    [Fact]
    public void Every_feature_appears_under_exactly_one_heading()
    {
        var listed = AppFeatures.Sections.SelectMany(section => section.Features).ToList();

        Assert.Equal(AppFeatures.All, listed);
        Assert.Equal(AppFeatures.All.Count, listed.DistinctBy(feature => feature.Key).Count());
        Assert.All(AppFeatures.Sections, section => Assert.All(section.Features, feature =>
            Assert.Equal(section.Group, feature.Group)));
    }

    /// <summary>Maturity and the default switch are two decisions, and graduating
    /// a feature is meant to be one of them at a time. Sync moved one step, from
    /// not usable to worth trying, and stays opt-in. The behaviour view graduated
    /// from Dev to Beta and starts on. Pinned so that the next
    /// graduation is a deliberate edit here too, not a side effect of tidying the
    /// catalog.</summary>
    [Theory]
    [InlineData(SyncFeatures.Sync, AppFeatureStatus.Beta, false)]
    [InlineData(DevbookFeatures.BehaviourView, AppFeatureStatus.Beta, true)]
    public void Graduated_features_keep_their_maturity_and_default_apart(string key, AppFeatureStatus status, bool enabledByDefault)
    {
        var feature = Assert.Single(AppFeatures.All, feature => feature.Key == key);

        Assert.Equal(status, feature.Status);
        Assert.Equal(enabledByDefault, feature.EnabledByDefault);
    }

    /// <summary>The viewer's Edit control and its status display each sit behind
    /// a switch of their own while their removal is weighed. Both are finished, so
    /// both are Released; both start off, so a person keeps them only by asking.
    /// The keys are persisted values and are pinned as literals.</summary>
    [Theory]
    [InlineData(DevbookFeatures.Editing, "devbook-editing")]
    [InlineData(DevbookFeatures.Status, "devbook-status")]
    public void The_devbook_viewer_switches_are_released_product_areas_that_start_off(string key, string persisted)
    {
        var feature = Assert.Single(AppFeatures.All, feature => feature.Key == key);

        Assert.Equal(persisted, key);
        Assert.Equal(AppFeatureStatus.Released, feature.Status);
        Assert.False(feature.EnabledByDefault);
        Assert.Equal(AppFeatureGroup.Domain, feature.Group);
    }

    /// <summary>The Behaviour view is built but not yet proven: one Domain row per context that
    /// reads features, requirements and journeys as one graph, marked Beta and on unless a person
    /// turns it off, so a fresh workspace reads a context through its Behaviour row while the
    /// switch stays the way back. The key is a persisted value and is pinned as a literal.</summary>
    [Fact]
    public void The_behaviour_view_is_a_beta_product_area_that_starts_on()
    {
        var feature = Assert.Single(AppFeatures.All, feature => feature.Key == DevbookFeatures.BehaviourView);

        Assert.Equal("behaviour-view", feature.Key);
        Assert.Equal(AppFeatureStatus.Beta, feature.Status);
        Assert.True(feature.EnabledByDefault);
        Assert.Equal(AppFeatureGroup.Domain, feature.Group);
    }

    /// <summary>Events is a product area still being built (local ADR 0101): marked Dev and
    /// off until a person asks for it, so nothing of it shows by default. The key is a
    /// persisted value and is pinned as a literal.</summary>
    [Fact]
    public void Events_is_a_dev_product_area_that_starts_off()
    {
        var feature = Assert.Single(AppFeatures.All, feature => feature.Key == Backlog.Modules.Events.Contracts.EventsFeatures.Events);

        Assert.Equal("events", feature.Key);
        Assert.Equal("Events", feature.Name);
        Assert.Equal(AppFeatureStatus.Dev, feature.Status);
        Assert.False(feature.EnabledByDefault);
        Assert.Equal(AppFeatureGroup.Domain, feature.Group);
    }

    [Theory]
    [InlineData(DevbookFeatures.Editing)]
    [InlineData(DevbookFeatures.Status)]
    public void A_devbook_viewer_switch_stays_off_until_it_is_asked_for(string key)
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.False(store.IsEnabled(key));

        store.SetEnabled(key, enabled: true);

        Assert.True(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(key));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-backlog-offers-its-tools-pane-only-once-switched-on</remarks>
    [Fact]
    public void Settings_from_an_earlier_build()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        // An earlier build kept a feature on by default in neither list while it was left on.
        File.WriteAllText(path, """{ "disabledFeatures": [], "enabledFeatures": [] }""");

        Assert.False(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(DevPcFeatures.SystemTools));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-backlog-offers-its-tools-pane-only-once-switched-on</remarks>
    [Fact]
    public void Switched_on_and_restarted()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);
        Assert.False(store.IsEnabled(DevPcFeatures.SystemTools));

        store.SetEnabled(DevPcFeatures.SystemTools, enabled: true);

        Assert.True(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(DevPcFeatures.SystemTools));
    }

    [Fact]
    public void Usage_metrics_stays_off_until_it_is_asked_for()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.False(store.IsEnabled(AppFeatures.UsageMetrics));

        store.SetEnabled(AppFeatures.UsageMetrics, enabled: true);

        Assert.True(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(AppFeatures.UsageMetrics));
    }

    [Fact]
    public void An_unfinished_opt_in_feature_stays_off_until_it_is_asked_for()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");
        const string weeklyReview = Backlog.Modules.Work.Contracts.Goals.GoalsFeatures.WeeklyReview;

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.False(store.IsEnabled(weeklyReview));

        store.SetEnabled(weeklyReview, enabled: true);

        Assert.True(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(weeklyReview));
    }

    [Fact]
    public void An_opt_in_feature_stays_off_for_settings_written_before_it_existed()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        // A file saved by an older build knows nothing about usage metrics;
        // silence must not read as consent.
        File.WriteAllText(path, JsonSerializer.Serialize(new { disabledFeatures = Array.Empty<string>() }));

        Assert.False(new AppFeatureSettingsStore(AppFeatures.All, path).IsEnabled(AppFeatures.UsageMetrics));
    }

    [Fact]
    public void Switching_an_opt_in_feature_back_off_forgets_it_again()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);
        store.SetEnabled(AppFeatures.UsageMetrics, enabled: true);
        store.SetEnabled(AppFeatures.UsageMetrics, enabled: false);

        var restarted = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.False(restarted.IsEnabled(AppFeatures.UsageMetrics));
        Assert.Empty(restarted.Current.EnabledFeatures);
    }

    [Fact]
    public void Unknown_keys_are_ignored_when_loaded()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            disabledFeatures = new[]
            {
                TasksFeatures.GitHubIntegration,
                "retired-feature",
                "updates",
                "repositories"
            }
        }));

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.Equal([TasksFeatures.GitHubIntegration], store.Current.DisabledFeatures);
    }

    /// <summary>
    /// The C4 switches are retired: the architecture surface is always on, the only
    /// reading of the C4 model (local ADR 0090 §1). So is <c>"archify-diagrams"</c>, with
    /// Archify itself (local ADR 0091 §1). A file written while any of them was on still
    /// loads, the choices beside them keep, and the next save carries no retired key.
    /// </summary>
    [Fact]
    public void Stored_c4_switch_choices_are_dropped_on_the_next_save()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            enabledFeatures = new[] { "c4-diagrams", "c4-zoom", "archify-diagrams", DevbookFeatures.LobesAtlas }
        }));

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.Equal([DevbookFeatures.LobesAtlas], store.Current.EnabledFeatures);

        store.SetEnabled(AppFeatureKeys.CopilotCli, enabled: false);

        var saved = File.ReadAllText(path);
        Assert.Contains(DevbookFeatures.LobesAtlas, saved);
        Assert.DoesNotContain("archify-diagrams", saved);
        Assert.DoesNotContain("c4-diagrams", saved);
        Assert.DoesNotContain("c4-zoom", saved);
    }

    /// <summary>
    /// The always-on switches are retired: the roadmap, the Devbook, the dashboard,
    /// additional repositories, feedback reporting, the copy button and the Inbox are
    /// permanent, and the backlog never was switchable. A file that switched any of them off
    /// still loads, the choice beside them keeps, and the next save carries none of
    /// the retired keys.
    /// </summary>
    [Fact]
    public void Stored_choices_for_retired_switches_are_dropped_on_the_next_save()
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");
        string[] retired =
            ["roadmap", "repository-devbook", "dashboard", "additional-repositories", "feedback-reporting", "copy-entries", "backlog", "inbox-pane"];

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            disabledFeatures = retired.Append(TasksFeatures.GitHubIntegration).ToArray()
        }));

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.Equal([TasksFeatures.GitHubIntegration], store.Current.DisabledFeatures);

        store.SetEnabled(AppFeatureKeys.CopilotCli, enabled: false);

        var saved = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path))
            .GetProperty("disabledFeatures").EnumerateArray().Select(key => key.GetString()).ToList();
        Assert.Equal([AppFeatureKeys.CopilotCli, TasksFeatures.GitHubIntegration], saved);
    }

    /// <summary>
    /// The Inbox's flag is retired: <c>inbox-pane</c> left the catalog with its key
    /// unrenamed. A file that switched it on, or off, still loads, every other choice
    /// in it keeps, and the next save writes the key in neither list.
    /// </summary>
    [Theory]
    [InlineData("enabledFeatures")]
    [InlineData("disabledFeatures")]
    public void A_stored_inbox_pane_choice_loads_and_is_dropped_on_the_next_save(string list)
    {
        using var temp = new TemporaryDirectory("backlog-feature-tests");
        var path = temp.Combine("features.json");
        const string weeklyReview = Backlog.Modules.Work.Contracts.Goals.GoalsFeatures.WeeklyReview;

        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, string[]>
        {
            ["enabledFeatures"] = list == "enabledFeatures" ? ["inbox-pane", weeklyReview] : [weeklyReview],
            ["disabledFeatures"] = list == "disabledFeatures"
                ? ["inbox-pane", TasksFeatures.GitHubIntegration]
                : [TasksFeatures.GitHubIntegration],
        }));

        var store = new AppFeatureSettingsStore(AppFeatures.All, path);

        Assert.True(store.IsEnabled(weeklyReview));
        Assert.False(store.IsEnabled(TasksFeatures.GitHubIntegration));
        Assert.DoesNotContain("inbox-pane", store.Current.EnabledFeatures);
        Assert.DoesNotContain("inbox-pane", store.Current.DisabledFeatures);

        store.SetEnabled(AppFeatureKeys.CopilotCli, enabled: false);

        Assert.DoesNotContain("inbox-pane", File.ReadAllText(path), StringComparison.Ordinal);
        var reloaded = new AppFeatureSettingsStore(AppFeatures.All, path);
        Assert.True(reloaded.IsEnabled(weeklyReview));
        Assert.False(reloaded.IsEnabled(TasksFeatures.GitHubIntegration));
    }

    /// <summary>
    /// The feature flags include Sync. A Debug head that read the installed app's
    /// file would come up with Sync on because the installed app has it on, so
    /// the default path sits under the same isolated folder as the workspace.
    /// Read-only: the store creates the folder and reads the file, and writes
    /// nothing until a flag is set.
    /// </summary>
    [Fact]
    public void The_default_file_sits_under_the_default_app_data_folder()
    {
        var store = new AppFeatureSettingsStore(AppFeatures.All);

        Assert.Equal(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                WorkspaceSettingsStore.DefaultAppDataFolderName,
                "features.json"),
            store.SettingsPath);
    }
}
