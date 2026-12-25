using Backlog.Desktop.Composition.Shell;
using Backlog.Desktop.UI.Changes;
using Backlog.Desktop.UI.Devbook;
using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Modules.Repositories.UI.PullRequests;
using Backlog.Desktop.UI.Review;
using Backlog.Desktop.UI.Shell;
using Backlog.Desktop.UI.ShellGoals;
using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.DevPc.UI;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Events.UI;
using Backlog.Modules.Factory.UI;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Insights.UI.Extensions;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Sessions.UI;
using Backlog.Modules.Work.UI.Goals;
using Backlog.Modules.Work.UI.Goals.WeeklyReview;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What <c>AddDesktopComposition</c> registers for the shell's surfaces (local ADR
/// 0098 §2 and §5), for the tests that render <c>Home</c> with a container of their own:
/// the five views' surfaces and the Devbook's, what the views read beside the list,
/// the catalog, the window's navigator, the task titles a Brain note draws, the window
/// scope a Devbook opened with no scope reads, and the repositories a window offers.
/// </summary>
internal static class ShellSurfaceTestServices
{
    public static IServiceCollection AddShellSurfaces(this IServiceCollection services)
    {
        services.AddTasksSurfaces();
        services.AddCalendarSurface();
        services.AddRoadmapSurface();
        services.AddGoalsSurface();
        services.AddChangesSurface();
        services.AddDevbookSurface();
        services.AddBrainSurface();
        services.AddDevbookDemoSurface();
        services.AddInboxSurface();
        services.AddFactorySurface();
        services.AddEventsSurface();
        services.AddWeeklyReviewSurface();
        services.AddSessionsSurface();
        services.AddPullRequestsSurface();
        services.AddInsightsSurface();
        services.AddInsightsUseCases();
        services.AddNotificationsSurface();
        services.AddToolsSurface();
        // The use cases the tools pane sends (AddDevPcModule registers them in the composition).
        services.AddDevPcUseCases();
        services.AddAtlasSurface();
        services.AddScoped<ITasksViewPreferences>(sp => new ShellTasksViewPreferences(sp.GetRequiredService<ShellNavigationStore>()));
        services.AddSingleton<ICalendarViewPreferences>(sp => new ShellCalendarViewPreferences(sp.GetRequiredService<ShellNavigationStore>()));
        services.AddScoped(sp => new ShellGoalsViewSource(sp));
        services.AddScoped<IGoalsViewSource>(sp => sp.GetRequiredService<ShellGoalsViewSource>());
        services.AddScoped<IWeeklyReviewSource>(sp => new ShellWeeklyReviewSource(sp));
        services.AddSingleton<ISurfaceCatalog, SurfaceCatalog>();
        services.AddSingleton<IShownRepositories>(sp => new GitHubShownRepositories(
            sp.GetRequiredService<GitHubSettingsStore>(),
            sp.GetService<IShowArchivedRepositories>()));
        services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
        services.AddScoped<IDevbookTaskTitles>(sp => new ShellBrainTaskTitles(sp.GetRequiredService<TasksDesktopState>()));
        services.AddScoped<IDevbookTaskReferences>(sp => new ShellDevbookTaskReferences(sp.GetRequiredService<TasksDesktopState>()));
        services.AddScoped<IDevbookWindowScope>(sp => new ShellDevbookWindowScope(sp.GetRequiredService<TasksDesktopState>()));
        services.AddScoped<Backlog.Modules.Calendar.Contracts.Services.ICalendarWindowScope>(sp => new ShellCalendarWindowScope(sp.GetRequiredService<TasksDesktopState>()));
        services.AddShellSurfaceWiring(ServiceLifetime.Scoped);
        return services;
    }
}
