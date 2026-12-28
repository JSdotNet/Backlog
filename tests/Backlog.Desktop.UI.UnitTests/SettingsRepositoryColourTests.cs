using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Repositories.UI;
using Backlog.Modules.Repositories.Contracts.Services;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The one place a repository's colour is chosen.
/// <para>
/// Asserted against the settings store rather than against what the swatches are
/// showing, because the store is what every other surface reads — a picker that lit up
/// the right swatch and wrote nothing would leave the filter, the list and the roadmap
/// exactly as they were.
/// </para>
/// <para>
/// Every test in here runs with the identity-hue visualization off, because off is what
/// a fresh workspace gets and this picker is the one control the gate must never reach:
/// its subject <em>is</em> the colour, so a picker gated with the rest of them would be
/// a control that could not show what it was for.
/// </para>
/// </summary>
public sealed class SettingsRepositoryColourTests
{
    [Fact]
    public void ChoosingAColourStoresItStraightAway()
    {
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);

        settings.Component.Find("[data-testid='repo-colour-3']").Click();

        // No save button, the way every other choice on this screen works.
        Assert.Equal(3, settings.GitHub.Current.Find("backlog")!.Colour);
    }

    [Fact]
    public void Giving_the_choice_back()
    {
        // Given
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);
        settings.Component.Find("[data-testid='repo-colour-3']").Click();

        // When
        settings.Component.Find("[data-testid='repo-colour-reset']").Click();

        // Then
        Assert.Null(settings.GitHub.Current.Find("backlog")!.Colour);

        // "Default" is a hue picked for you, not the absence of one.
        Assert.Equal(1, settings.GitHub.Current.ColourFor("backlog"));
    }

    [Fact]
    public void ResetIsOfferedOnlyWhenThereIsAChoiceToGiveBack()
    {
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);

        Assert.True(settings.Component.Find("[data-testid='repo-colour-reset']").HasAttribute("disabled"));

        settings.Component.Find("[data-testid='repo-colour-2']").Click();

        settings.Component.WaitForAssertion(() =>
            Assert.False(settings.Component.Find("[data-testid='repo-colour-reset']").HasAttribute("disabled")));
    }

    [Fact]
    public void ExactlyTheSanctionedFiveAreOffered()
    {
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);

        for (var colour = 1; colour <= RepositoryColours.Available; colour++)
        {
            Assert.NotNull(settings.Component.Find($"[data-testid='repo-colour-{colour}']"));
        }

        // A sixth swatch would be product code inventing a colour, which
        // .devbook/design/color-scheme.md does not let it do.
        Assert.Empty(settings.Component.FindAll($"[data-testid='repo-colour-{RepositoryColours.Available + 1}']"));
    }

    [Fact]
    public void TheChosenColourIsSaidInWordsAndInState()
    {
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);

        // The swatches are the only control on this screen carrying its meaning in
        // colour, so a reader who cannot see which one is ringed still has to be able
        // to tell what they have got.
        Assert.Contains("Default", settings.Component.Find("[data-testid='repo-colour-status']").TextContent);

        settings.Component.Find("[data-testid='repo-colour-4']").Click();

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal("true", settings.Component.Find("[data-testid='repo-colour-4']").GetAttribute("aria-checked"));
            Assert.Equal("false", settings.Component.Find("[data-testid='repo-colour-3']").GetAttribute("aria-checked"));
            Assert.Contains("Colour 4", settings.Component.Find("[data-testid='repo-colour-status']").TextContent);
        });
    }

    [Fact]
    public void TheSwatchesStillSayWhatWasChosenWithTheVisualizationOff()
    {
        using var settings = RenderSettings();
        OpenRepositoryCard(settings.Component);

        // Named rather than left implicit, because it is the whole of acceptance
        // criterion 4: the app-wide visualization is off here and the picker behaves
        // as it does with no visualization at all.
        Assert.False(settings.GitHub.Current.ShowRepositoryColours);
        Assert.Contains("Default", settings.Component.Find("[data-testid='repo-colour-status']").TextContent);

        settings.Component.Find("[data-testid='repo-colour-4']").Click();

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal("true", settings.Component.Find("[data-testid='repo-colour-4']").GetAttribute("aria-checked"));
            Assert.Contains("Colour 4", settings.Component.Find("[data-testid='repo-colour-status']").TextContent);
        });
    }

    [Fact]
    public void TheSummaryReadsTheRealChoiceWithTheVisualizationOn()
    {
        using var settings = RenderSettings();
        Assert.IsType<Ok>(settings.GitHub.SetShowRepositoryColours(true).Value);
        OpenRepositoryCard(settings.Component);

        // The other half of the criterion: turning the visualization on changes what the
        // rest of the app draws and nothing at all about this screen. The summary reads
        // the resolved colour either way, so an ungated answer is what it needs — a
        // gated one would have left it saying "Default — colour 0".
        Assert.Contains("colour 1", settings.Component.Find("[data-testid='repo-colour-status']").TextContent);

        settings.Component.Find("[data-testid='repo-colour-4']").Click();

        settings.Component.WaitForAssertion(() =>
            Assert.Contains("Colour 4", settings.Component.Find("[data-testid='repo-colour-status']").TextContent));
    }

    /// <summary>requirements.md#requirement-a-colour-nobody-chose-is-placed-automatically</summary>
    [Fact]
    public void Stepping_over_a_given_colour()
    {
        // Given: web is first in the registry with no colour of its own; app was given the first.
        using var settings = RenderSettings(repositories: "web = me/web\napp = me/app");
        Assert.IsType<Ok>(settings.GitHub.SetShowRepositoryColours(true).Value);
        Assert.IsType<Ok>(settings.GitHub.SetRepositoryColour("app", 1).Value);

        // When
        SettingsMenu.Open(settings.Component, "Repositories");
        SettingsMenu.EditRepository(settings.Component, "web");

        // Then
        Assert.Null(settings.GitHub.Current.Find("web")!.Colour);
        Assert.Equal(2, settings.GitHub.Current.ColourFor("web"));
        settings.Component.WaitForAssertion(() =>
            Assert.Contains("colour 2", settings.Component.Find("[data-testid='repo-colour-status']").TextContent, StringComparison.Ordinal));
    }

    internal static void OpenRepositoryCard(IRenderedComponent<Settings> component) =>
        SettingsMenu.OpenRepository(component);

    internal static SettingsRenderContext RenderSettings(ILocalGitRepositoryService? localGit = null, string repositories = "JSdotNet/Backlog", Action<IServiceCollection>? configure = null)
    {
        var temp = new TemporaryDirectory("backlog-settings-colour-tests");
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        _ = features.SetEnabled(TasksFeatures.GitHubIntegration, false);
        _ = features.SetEnabled(AppFeatures.UsageMetrics, false);

        var githubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (parsed, errors) = GitHubSettings.ParseText(repositories);
        Assert.Empty(errors);
        Assert.IsType<Ok>(githubSettings.SetRepositories(parsed).Value);

        var context = new BunitContext();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IWorkingHoursSettings>(
            new WorkingHoursSettingsStore(Path.Combine(root, "working-hours", "working-hours.json")));
        context.Services.AddSingleton<IUsageResetSettings>(
            new Backlog.Modules.Insights.FileSystem.UsageResetSettingsStore(Path.Combine(root, "usage-reset", "usage-reset.json")));
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton(new ClaudeSettingsStore(Path.Combine(root, "claude", "claude.json")));
        context.Services.AddSingleton(new GitHubIntegration(githubSettings, new StubGitHubClient(), new StubProbe()));
        context.Services.AddSingleton<FeedbackReporter>();
        context.Services.AddSingleton(localGit ?? new LocalGitRepositoryService());
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(githubSettings, store));
        context.Services.AddSingleton(new DevbookSourceSelection(githubSettings, new StubBranchCatalog()));

        context.Services.AddRepositoriesSettings();

        context.Services.AddTransient<IRepositoryFollowers>(sp => new ShellRepositoryFollowers(sp));
        configure?.Invoke(context.Services);

        return new SettingsRenderContext(temp, context, context.Render<Settings>(), githubSettings);
    }

    internal sealed record SettingsRenderContext(
        TemporaryDirectory Temp,
        BunitContext TestContext,
        IRenderedComponent<Settings> Component,
        GitHubSettingsStore GitHub) : IDisposable
    {
        public string Root => Temp.Path;

        public void Dispose()
        {
            TestContext.Dispose();
            Temp.Dispose();
        }
    }
}
