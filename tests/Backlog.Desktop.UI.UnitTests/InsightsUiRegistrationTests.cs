using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Insights.UI;
using Backlog.Modules.Insights.UI.Extensions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What stays with the pane once the provider adapters live beside their providers:
/// the Dashboard's page on the settings screen, which both desktop heads get through
/// this one call.
/// </summary>
public sealed class InsightsUiRegistrationTests
{
    /// <summary>The shell's own pages, which win a collision, and the Inbox's.</summary>
    private static readonly string[] TakenPageIds = ["features", "ai", "storage", "accounts", "repositories", "devices", "inbox"];

    [Fact]
    public void The_pane_registers_its_settings_page_and_no_machine_directory_of_its_own()
    {
        var services = new ServiceCollection();
        services.AddInsightsUi();

        // Sessions owns the Machine (local ADR 0073 §7, local ADR 0103): the filter reads its
        // registry, which Sessions' adapters register, so the pane registers nothing for it.
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(Backlog.Modules.Sessions.Abstractions.IMachineRegistry));

        Assert.Equal(typeof(SettingsSection), Assert.Single(services).ServiceType);
    }

    [Fact]
    public void The_pane_registers_its_settings_page_first_among_the_product_areas_behind_the_dashboard_switch()
    {
        var services = new ServiceCollection();
        services.AddInsightsUi();

        using var provider = services.BuildServiceProvider();
        var section = Assert.Single(provider.GetServices<SettingsSection>(), s => s.Id == "insights");
        Assert.Equal(typeof(InsightsSettings), section.Component);
        Assert.Equal("Insights", section.Title);
        Assert.DoesNotContain(section.Id, TakenPageIds);
        Assert.Equal(SettingsGroup.ProductAreas, section.Group);
        Assert.True(section.Order < InboxSettingsRegistration.Order);
        Assert.Null(section.FeatureKey);
    }

    /// <summary>The working week is Work's capacity (local ADR 0073 §1), read by the
    /// roadmap as well as the dashboard (ADR 0019), so the roadmap registers its page,
    /// with no switch, after the dashboard's own page — and the dashboard no longer
    /// does.</summary>
    [Fact]
    public void The_roadmap_registers_the_working_week_page_with_no_switch()
    {
        var dashboardOnly = new ServiceCollection();
        dashboardOnly.AddInsightsUi();
        using (var dashboard = dashboardOnly.BuildServiceProvider())
        {
            Assert.DoesNotContain(dashboard.GetServices<SettingsSection>(), s => s.Id == "working-week");
        }

        var services = new ServiceCollection();
        services.AddRoadmapSurface();

        using var provider = services.BuildServiceProvider();
        var section = Assert.Single(provider.GetServices<SettingsSection>(), s => s.Id == "working-week");
        Assert.Equal(typeof(WorkingWeekSettings), section.Component);
        Assert.Equal("Working week", section.Title);
        Assert.DoesNotContain(section.Id, TakenPageIds);
        Assert.Equal(SettingsGroup.ProductAreas, section.Group);
        Assert.True(section.Order > InsightsSettingsRegistration.Order);
        Assert.True(section.Order < InboxSettingsRegistration.Order);
        Assert.Null(section.FeatureKey);
    }
}
