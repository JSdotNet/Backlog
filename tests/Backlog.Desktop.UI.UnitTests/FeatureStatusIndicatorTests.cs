using Backlog.Infrastructure.AzureFoundry;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Capture.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A feature's maturity, in the two places it is drawn.
///
/// <para>The two are deliberately not the same rule, and that difference is most
/// of what these tests are for. The settings row <em>is</em> the switch, so it
/// says what the feature is whether or not it is on. Everywhere else is a way in
/// to something you can click, so a feature that is switched off has nothing to
/// flag — an indicator on a control nobody can reach would be noise about a
/// choice already made.</para>
/// </summary>
public sealed class FeatureStatusIndicatorTests
{
    /// <summary>The unfinished, opt-in feature these tests flag: Dev and off by default.</summary>
    private const string WeeklyReview = Backlog.Modules.Work.Abstractions.Goals.GoalsFeatures.WeeklyReview;

    [Fact]
    public void A_released_feature_says_nothing_anywhere()
    {
        // The default, and the reason the enum's first value is Released: a
        // feature nobody has classified is an ordinary feature.
        Assert.Equal(string.Empty, AppFeatureStatusBadge.Slug(AppFeatureStatus.Released));
        Assert.Null(AppFeatureStatusBadge.Title(AppFeatureStatus.Released));

        var released = Assert.Single(AppFeatures.All, feature => feature.Key == DevbookFeatures.Editing);
        Assert.Equal(AppFeatureStatus.Released, released.Status);
        Assert.Equal(string.Empty, AppFeatureStatusBadge.Slug(released.Status));
    }

    [Theory]
    [InlineData(AppFeatureStatus.Dev, "dev")]
    [InlineData(AppFeatureStatus.Beta, "beta")]
    public void An_unfinished_feature_maps_onto_one_badge_modifier_and_one_sentence(
        AppFeatureStatus status,
        string expectedSlug)
    {
        Assert.Equal(expectedSlug, AppFeatureStatusBadge.Slug(status));
        Assert.False(string.IsNullOrWhiteSpace(AppFeatureStatusBadge.Title(status)));
    }

    [Fact]
    public void An_entry_point_flags_an_unfinished_feature_only_while_it_is_switched_on()
    {
        using var features = NewFeatureStore();

        _ = features.Store.SetEnabled(WeeklyReview, true);
        Assert.Equal("dev", AppFeatureStatusBadge.SlugFor(AppFeatures.All, features.Store, WeeklyReview));
        Assert.NotNull(AppFeatureStatusBadge.TitleFor(AppFeatures.All, features.Store, WeeklyReview));

        _ = features.Store.SetEnabled(WeeklyReview, false);
        Assert.Equal(string.Empty, AppFeatureStatusBadge.SlugFor(AppFeatures.All, features.Store, WeeklyReview));
        Assert.Null(AppFeatureStatusBadge.TitleFor(AppFeatures.All, features.Store, WeeklyReview));
    }

    [Fact]
    public void An_enabled_released_feature_still_flags_nothing()
    {
        using var features = NewFeatureStore();

        // Devbook editing rather than GitHub integration: the latter moved to
        // Dev when the catalog was regrouped, and a test that quietly follows a
        // status change is testing nothing.
        _ = features.Store.SetEnabled(DevbookFeatures.Editing, true);

        Assert.Equal(
            AppFeatureStatus.Released,
            Assert.Single(AppFeatures.All, f => f.Key == DevbookFeatures.Editing).Status);
        Assert.Equal(
            string.Empty,
            AppFeatureStatusBadge.SlugFor(AppFeatures.All, features.Store, DevbookFeatures.Editing));
    }

    /// <summary>A decoration fails quietly. <c>IsEnabled</c> throws for a key no
    /// catalog defines and is the one that has to — a badge going missing is not
    /// worth taking the screen down for.</summary>
    [Fact]
    public void A_key_the_catalog_does_not_define_flags_nothing_rather_than_throwing()
    {
        using var features = NewFeatureStore();

        Assert.Equal(string.Empty, AppFeatureStatusBadge.SlugFor(AppFeatures.All, features.Store, "not-a-feature"));
        Assert.Null(AppFeatureStatusBadge.TitleFor(AppFeatures.All, features.Store, "not-a-feature"));
    }

    [Fact]
    public void The_settings_row_shows_the_status_of_a_feature_that_is_switched_off()
    {
        // Weekly review is Dev and ships off. The badge is what tells somebody looking at
        // the switch why they might not want to flip it.
        using var context = RenderSettings(features => features.SetEnabled(WeeklyReview, false));

        var badge = context.Component.Find($"[data-testid='feature-status-{WeeklyReview}']");

        Assert.Contains("badge--feature-dev", badge.ClassList);
        Assert.Equal("DEV", badge.TextContent.ToUpperInvariant());
    }

    [Fact]
    public void The_settings_rows_carry_one_badge_per_unfinished_feature_and_none_for_the_rest()
    {
        using var context = RenderSettings();

        foreach (var feature in AppFeatures.All)
        {
            var badges = context.Component.FindAll($"[data-testid='feature-status-{feature.Key}']");

            if (feature.Status == AppFeatureStatus.Released)
            {
                Assert.Empty(badges);
                continue;
            }

            var badge = Assert.Single(badges);
            Assert.Contains($"badge--feature-{AppFeatureStatusBadge.Slug(feature.Status)}", badge.ClassList);
            Assert.Equal(AppFeatureStatusBadge.Title(feature.Status), badge.GetAttribute("title"));
        }
    }

    /// <summary>The badge sits on the label's line rather than under the
    /// description, and outside the span the checkbox is named by — so the switch
    /// is still called "Weekly review" and not "Weekly review dev".</summary>
    [Fact]
    public void The_settings_badge_qualifies_the_name_without_becoming_part_of_it()
    {
        using var context = RenderSettings();

        var badge = context.Component.Find($"[data-testid='feature-status-{WeeklyReview}']");
        var row = badge.ParentElement!;

        Assert.Contains("feature-flag__title", row.QuerySelector(".feature-flag__title")!.ClassList);
        Assert.Equal("Weekly review", row.QuerySelector(".feature-flag__title")!.TextContent);
        Assert.DoesNotContain("dev", row.QuerySelector(".feature-flag__title")!.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_settings_screen_draws_one_card_per_section_with_its_own_switches()
    {
        using var context = RenderSettings();

        var cards = context.Component.FindAll(".feature-card");
        var headings = cards.Select(card => card.QuerySelector(".settings-card__title")!.TextContent.Trim());

        Assert.Equal(AppFeatures.Sections.Select(s => s.Title), headings);
        Assert.Equal(AppFeatures.Sections.Count, cards.Count);

        for (var i = 0; i < AppFeatures.Sections.Count; i++)
        {
            var section = AppFeatures.Sections[i];
            var titles = cards[i].QuerySelectorAll(".feature-flag__title").Select(t => t.TextContent.Trim());

            Assert.Equal(section.Description, cards[i].QuerySelector(".settings-card__description")!.TextContent.Trim());
            Assert.Equal(section.Features.Select(f => f.Name), titles);
        }
    }

    private static FeatureStore NewFeatureStore()
    {
        var temp = new TemporaryDirectory("backlog-feature-status-tests");

        return new FeatureStore(temp, new AppFeatureSettingsStore(AppFeatures.All, temp.Combine("features.json")));
    }

    internal static SettingsRenderContext RenderSettings(Action<AppFeatureSettingsStore>? configureFeatures = null)
    {
        var temp = new TemporaryDirectory("backlog-feature-status-tests");
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        configureFeatures?.Invoke(features);

        var githubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, _) = GitHubSettings.ParseText("JSdotNet/Backlog");
        _ = githubSettings.SetRepositories(repositories);

        var context = new BunitContext();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IWorkingHoursSettings>(
            new WorkingHoursSettingsStore(Path.Combine(root, "working-hours", "working-hours.json")));
        context.Services.AddSingleton<IUsageResetSettings>(
            new Backlog.Modules.Insights.Adapters.FileSystem.UsageResetSettingsStore(Path.Combine(root, "usage-reset", "usage-reset.json")));
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton(new AzureFoundrySettingsStore(Path.Combine(root, "azure", "azure-foundry.json")));
        context.Services.AddSingleton(new ClaudeSettingsStore(Path.Combine(root, "claude", "claude.json")));
        context.Services.AddSingleton(new GitHubIntegration(githubSettings, new StubGitHubClient(), new StubProbe()));
        context.Services.AddSingleton<FeedbackReporter>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(githubSettings, store));
        context.Services.AddSingleton(new DevbookSourceSelection(githubSettings, new StubBranchCatalog()));

        return new SettingsRenderContext(temp, context, context.Render<Settings>());
    }

    private sealed record FeatureStore(TemporaryDirectory Temp, AppFeatureSettingsStore Store) : IDisposable
    {
        public void Dispose() => Temp.Dispose();
    }

    internal sealed record SettingsRenderContext(
        TemporaryDirectory Temp,
        BunitContext TestContext,
        IRenderedComponent<Settings> Component) : IDisposable
    {
        public string Root => Temp.Path;

        public void Dispose()
        {
            TestContext.Dispose();
            Temp.Dispose();
        }
    }
}
