using Backlog.Desktop.Composition;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Repositories.UI;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Inbox routing rules, on the Inbox's own settings section: drawn whenever the
/// host keeps rules somewhere, kept when every line
/// reads, and refused whole — with the line named — when one does not.
/// <para>
/// The section is the Inbox's component, so most of these render it on its own;
/// the last two render the settings screen to prove the shell carries it only
/// through the section the Inbox registers, and holds no rules field of its own.
/// </para>
/// </summary>
public sealed class SettingsInboxRoutingRulesTests
{
    [Fact]
    public void Rules_typed_into_the_field_are_kept_and_counted()
    {
        using var section = RenderSection();

        Type(section.Component, "#design => JSdotNet/Design\n\n@alice => JSdotNet/Backlog");

        Assert.Equal(
            [new InboxRoutingRule("#design", "JSdotNet/Design"), new InboxRoutingRule("@alice", "JSdotNet/Backlog")],
            section.Rules.Current);
        Assert.Equal("2 rules are in use.", section.Component.Find("[data-testid='inbox-routing-rules-result']").TextContent.Trim());
    }

    [Fact]
    public void A_line_that_does_not_read_is_named_and_the_rules_in_use_stay()
    {
        using var section = RenderSection(existing: "#design => JSdotNet/Design");

        Type(section.Component, "#design => JSdotNet/Design\nyoutube JSdotNet/Watch");

        Assert.Equal([new InboxRoutingRule("#design", "JSdotNet/Design")], section.Rules.Current);
        Assert.StartsWith(
            "Line 2 has no \"=>\"",
            section.Component.Find("[data-testid='inbox-routing-rules-result']").TextContent.Trim(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_field_opens_with_the_rules_already_in_use()
    {
        using var section = RenderSection(existing: "youtube => JSdotNet/Watch");

        Assert.Equal("youtube => JSdotNet/Watch", section.Component.Find("[data-testid='inbox-routing-rules-input']").GetAttribute("value"));
        Assert.Equal("1 rule is in use.", section.Component.Find("[data-testid='inbox-routing-rules-result']").TextContent.Trim());
    }

    [Fact]
    public void The_field_is_described_by_the_line_under_it()
    {
        using var section = RenderSection();

        Assert.Equal(
            "inbox-routing-rules-result",
            section.Component.Find("[data-testid='inbox-routing-rules-input']").GetAttribute("aria-describedby"));
        Assert.Equal("inbox-routing-rules-result", section.Component.Find("[data-testid='inbox-routing-rules-result']").GetAttribute("id"));
    }

    /// <summary>The Inbox has no flag: with every feature at its default the
    /// screen offers its page under Product areas, never marked Off, and draws the
    /// field on it.</summary>
    [Fact]
    public void With_every_feature_at_its_default_the_inbox_page_is_offered_and_never_Off()
    {
        using var settings = RenderSettings(registerSection: true);

        Assert.Contains("Inbox", Tabs(settings.Component));
        Assert.NotEqual("Off", SettingsMenu.Badge(settings.Component, "inbox"));

        OpenTab(settings.Component, "Inbox");
        Assert.Empty(settings.Component.FindAll("[data-testid='settings-feature-off']"));
        Assert.Single(settings.Component.FindAll("[data-testid='inbox-routing-rules-input']"));
    }

    [Fact]
    public void Without_a_rules_store_the_field_is_not_drawn()
    {
        using var section = RenderSection(withRules: false);

        Assert.Empty(section.Component.FindAll("[data-testid='inbox-routing-rules-input']"));
    }

    [Fact]
    public void The_settings_screen_draws_the_rules_only_on_the_page_the_inbox_registers()
    {
        using var settings = RenderSettings(registerSection: true);

        OpenTab(settings.Component, "Repositories");
        Assert.Empty(settings.Component.FindAll("[data-testid='inbox-routing-rules-input']"));

        OpenTab(settings.Component, "Inbox");
        Type(settings.Component, "#design => JSdotNet/Design");

        Assert.Equal([new InboxRoutingRule("#design", "JSdotNet/Design")], settings.Rules.Current);
    }

    [Fact]
    public void Without_the_inbox_section_the_settings_screen_has_no_rules_field()
    {
        using var settings = RenderSettings(registerSection: false);

        foreach (var tab in Tabs(settings.Component))
        {
            OpenTab(settings.Component, tab);
            Assert.Empty(settings.Component.FindAll("[data-testid='inbox-routing-rules-input']"));
        }
    }

    /// <summary>The headline counts the rules in force, so a set refused for a line
    /// that does not read leaves it where it was.</summary>
    [Fact]
    public void The_headline_counts_the_rules_in_force()
    {
        using var settings = RenderSettings(registerSection: true);

        OpenTab(settings.Component, "Inbox");
        Assert.Equal("No routing rules yet; everything lands in the Inbox unsorted.", Headline(settings.Component));

        Type(settings.Component, "#design => JSdotNet/Design\n@alice => JSdotNet/Backlog");
        Assert.Equal("2 routing rules sort what lands in the Inbox.", Headline(settings.Component));

        Type(settings.Component, "#design => JSdotNet/Design\nyoutube JSdotNet/Watch");
        Assert.Equal("2 routing rules sort what lands in the Inbox.", Headline(settings.Component));

        Type(settings.Component, "#design => JSdotNet/Design");
        Assert.Equal("1 routing rule sorts what lands in the Inbox.", Headline(settings.Component));
    }

    /// <summary>One card, the one the Inbox's section declares, named by its heading
    /// and holding the field.</summary>
    [Fact]
    public void The_card_on_the_page_is_the_one_its_section_declares()
    {
        var section = new ServiceCollection().AddInboxSettings()
            .Select(descriptor => descriptor.ImplementationInstance).OfType<SettingsSection>().Single();

        using var page = RenderSection();

        Assert.Equal(["Inbox routing rules"], section.CardTitles!);
        Assert.Equal(section.CardTitles!, page.Component.FindAll(".settings-card__title").Select(title => title.TextContent.Trim()));

        var card = page.Component.Find("section.settings-card[data-testid='inbox-routing-rules-card']");
        Assert.Equal("inbox-routing-rules-title", card.GetAttribute("aria-labelledby"));
        Assert.NotNull(card.QuerySelector("[data-testid='inbox-routing-rules-input']"));
    }

    /// <summary>The page can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. It still counts the rules in force.</summary>
    [Fact]
    public async Task The_section_still_redraws_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        using var section = RenderSection(existing: "#design => JSdotNet/Design", window: window);
        Assert.Equal("1 rule is in use.", section.Component.Find("[data-testid='inbox-routing-rules-result']").TextContent.Trim());

        window.Close();
        Assert.Null(section.Rules.SetRules("#design => JSdotNet/Design\n@alice => JSdotNet/Backlog"));
        section.Component.Render();

        Assert.Equal("2 rules are in use.", section.Component.Find("[data-testid='inbox-routing-rules-result']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(section.TestContext);
    }

    private static string Headline(IRenderedComponent<Settings> component) =>
        component.Find("[data-testid='settings-headline']").TextContent.Trim();

    /// <summary>What typing does: an input per keystroke, then the change the
    /// field commits on when it loses focus.</summary>
    private static void Type<TComponent>(IRenderedComponent<TComponent> component, string text)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        component.Find("[data-testid='inbox-routing-rules-input']").Input(text);
        component.Find("[data-testid='inbox-routing-rules-input']").Change(text);
    }

    private static string[] Tabs(IRenderedComponent<Settings> component) =>
        SettingsMenu.Pages(component);

    private static void OpenTab(IRenderedComponent<Settings> component, string title) =>
        SettingsMenu.Open(component, title);

    private static SectionRenderContext RenderSection(bool withRules = true, string? existing = null, ClosingWindow? window = null)
    {
        var temp = new TemporaryDirectory("backlog-settings-routing-rules-tests");
        var root = temp.Path;

        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var rules = new InboxRoutingRulesStore(Path.Combine(root, "inbox", "inbox-routing-rules.json"));
        if (existing is not null) Assert.Null(rules.SetRules(existing));

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        if (withRules) context.Services.AddSingleton<IInboxRoutingRules>(rules);
        window?.Add<IInboxRoutingRules>(context.Services, rules);

        return new SectionRenderContext(temp, context, context.Render<InboxSettings>(), rules);
    }

    private static SettingsRenderContext RenderSettings(bool registerSection)
    {
        var temp = new TemporaryDirectory("backlog-settings-routing-rules-tests");
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        _ = features.SetEnabled(TasksFeatures.GitHubIntegration, false);
        _ = features.SetEnabled(AppFeatures.UsageMetrics, false);

        var githubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"), () => Path.Combine(root, "workspace"));
        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog\ndesign = JSdotNet/Design");
        Assert.Empty(errors);
        Assert.IsType<Ok>(githubSettings.SetRepositories(repositories).Value);

        var rules = new InboxRoutingRulesStore(Path.Combine(root, "inbox", "inbox-routing-rules.json"));

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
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
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(githubSettings, store));
        context.Services.AddSingleton(new DevbookSourceSelection(githubSettings, new StubBranchCatalog()));
        context.Services.AddSingleton<IInboxRoutingRules>(rules);
        if (registerSection) context.Services.AddInboxSettings();
        context.Services.AddRepositoriesSettings();

        return new SettingsRenderContext(temp, context, context.Render<Settings>(), rules);
    }

    private sealed record SectionRenderContext(
        TemporaryDirectory Temp,
        BunitContext TestContext,
        IRenderedComponent<InboxSettings> Component,
        InboxRoutingRulesStore Rules) : IDisposable
    {
        public void Dispose()
        {
            TestContext.Dispose();
            Temp.Dispose();
        }
    }

    private sealed record SettingsRenderContext(
        TemporaryDirectory Temp,
        BunitContext TestContext,
        IRenderedComponent<Settings> Component,
        InboxRoutingRulesStore Rules) : IDisposable
    {
        public void Dispose()
        {
            TestContext.Dispose();
            Temp.Dispose();
        }
    }
}
