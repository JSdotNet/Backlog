using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Modules.Repositories.UI.PullRequests;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.UI.Extensions;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.UI;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.UI;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The takeovers are their modules' surfaces (local ADR 0098 §2): each registers a
/// takeover-group <see cref="ShellSurface"/> behind the flag its header option has
/// always gated on, under the id its stored name now reads as (§2), with the query keys
/// a jump opens it on (§6). Only the Inbox keeps Escape for keys of its own.
/// </summary>
public sealed class TakeoverSurfaceRegistrationTests
{
    public static TheoryData<string, string, string?, string[]> Takeovers => new()
    {
        { "inbox", "Inbox", null, ["item"] },
        { "brain", "Brain", null, ["chapter"] },
        { "calendar", "Calendar", null, [] },
        { "events", "Events", EventsFeatures.Events, ["event"] },
        { "sessions", "Sessions", SessionFeatures.Sessions, ["session", "page", "schedule"] },
        { "pull-requests", "Pull requests", RepositoriesFeatures.PullRequests, ["pullRequest"] },
        { "insights", "Insights", null, ["tab"] },
        { "notifications", "Notifications", NotificationsFeatures.Notifications, ["notification"] },
        { "atlas", "Atlas", DevbookFeatures.LobesAtlas, ["layout", "scope"] },
    };

    [Fact]
    public void Only_the_devbook_brain_events_calendar_and_insights_are_served_into_their_windows()
    {
        var served = new ServiceCollection().AddShellSurfaces()
            .Select(descriptor => descriptor.ImplementationInstance)
            .OfType<ShellSurface>()
            .SelectMany(surface => surface.WhileOff is { } off ? new[] { surface, off } : [surface])
            .Where(surface => surface.Window.Served)
            .Select(surface => surface.Id)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["brain", "calendar", "devbook", "events", "insights"], served);
    }

    [Theory]
    [InlineData("calendar")]
    [InlineData("insights")]
    public void A_surface_with_a_scope_of_its_own_has_one_window_and_never_the_main_windows_screen(string id)
    {
        var window = Assert.Single(Registered(), surface => surface.Id == id).Window;

        Assert.Equal(new ShellSurfaceWindow(Single: true, RepositoryChips: true, ShowInMainWindow: false, Served: true, OwnScope: true), window);
    }

    [Fact]
    public void Only_the_calendar_and_insights_keep_a_scope_of_their_own()
    {
        Assert.Equal(["calendar", "insights"], Registered().Where(surface => surface.Window.OwnScope).Select(surface => surface.Id));
    }

    [Theory]
    [MemberData(nameof(Takeovers))]
    public void Each_takeover_registers_in_the_takeover_group_behind_its_flag(string id, string title, string? feature, string[] keys)
    {
        var surface = Assert.Single(Registered(), candidate => candidate.Id == id);

        Assert.Equal(title, surface.Title);
        Assert.Equal(ShellSurfaceGroup.Takeover, surface.Group);
        Assert.Equal(feature, surface.FeatureKey);
        Assert.Equal(keys, surface.QueryKeys ?? []);
        Assert.Equal(id != "inbox", surface.EscapeCloses);
    }

    [Fact]
    public void A_second_registration_adds_nothing()
    {
        var services = new ServiceCollection();
        for (var pass = 0; pass < 2; pass++)
        {
            services.AddInboxSurface();
            services.AddBrainSurface();
            services.AddCalendarSurface();
            services.AddEventsSurface();
            services.AddSessionsSurface();
            services.AddPullRequestsSurface();
            services.AddInsightsSurface();
            services.AddNotificationsSurface();
            services.AddAtlasSurface();
        }

        Assert.Equal(9, services.Count(descriptor => descriptor.ImplementationInstance is ShellSurface));
    }

    [Fact]
    public void The_takeovers_are_ordered_as_the_header_places_them()
    {
        var order = Registered()
            .Where(surface => surface.Group == ShellSurfaceGroup.Takeover)
            .OrderBy(surface => surface.Order)
            .Select(surface => surface.Id);

        // The demo window is opened from a demo and never drawn in the header, so it
        // orders after every takeover the header places.
        Assert.Equal(["inbox", "weekly-review", "devbook", "brain", "calendar", "events", "insights", "sessions", "pull-requests", "notifications", "atlas", "devbook-demo"], order);
    }

    /// <summary>The Factory's page is a tab of the Devbook (local ADR 0094 §23), so the header
    /// has no option for it, and a second registration supplies no second tab.</summary>
    [Fact]
    public void Factory_is_no_surface_of_its_own()
    {
        var services = new ServiceCollection().AddShellSurfaces().AddFactoryTab();

        Assert.DoesNotContain(Registered(), surface => surface.Id == "factory");
        var tab = Assert.Single(services.Select(descriptor => descriptor.ImplementationInstance).OfType<DevbookSuppliedTab>());
        Assert.Equal(("factory", "Factory", FactoryFeatures.Factory), (tab.Id, tab.Title, tab.FeatureKey));
    }

    /// <summary>The session list names the pull requests list by an id of its own, since
    /// neither module's screens reference the other's.</summary>
    [Fact]
    public void The_session_list_and_Repositories_name_the_pull_requests_list_by_one_id()
    {
        Assert.Equal(PullRequestsSurfaceRegistration.SurfaceId, SessionsSurfaceRegistration.PullRequestsSurfaceId);
    }

    private static List<ShellSurface> Registered() =>
        [.. new ServiceCollection()
            .AddShellSurfaces()
            .Select(descriptor => descriptor.ImplementationInstance)
            .OfType<ShellSurface>()];
}
