using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals.FileSystem;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.UI.Goals;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The person's iteration length kept between runs
/// (<c>.devbook/domain/work/requirements.goals.md#requirement-the-iteration-length-is-the-persons-own</c>):
/// each run composes the Goals view over the real <c>iteration-settings.json</c> in a
/// temporary folder, as a host composes it, with the rest of the Goals module in memory.
/// </summary>
public sealed class GoalsViewReopeningTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("goals-view-reopening-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 19, 9, 0, 0, TimeSpan.Zero));

    public GoalsViewReopeningTests() => _time.SetLocalTimeZone(TimeZoneInfo.Utc);

    public void Dispose() => _temp.Dispose();

    private string SettingsFile => _temp.Combine("data", IterationSettingsStore.FileName);

    /// <summary>One run of the app: its own settings read from the file, and the view.</summary>
    private BunitContext Run(out IIterationSettings settings)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        settings = new IterationSettings(new IterationSettingsStore(SettingsFile, _time));
        context.Services.AddSingleton<TimeProvider>(_time);
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        context.Services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        context.Services.AddSingleton<IImpedimentRepository>(new InMemoryImpedimentRepository());
        context.Services.AddSingleton<IImpedimentReads>(sp => new AggregateImpedimentReads(sp.GetRequiredService<IImpedimentRepository>()));
        context.Services.AddSingleton<GoalTasks>(new FakeTaskSource());
        context.Services.AddSingleton<IGoalPullRequestReader>(new FakePullRequests());
        context.Services.AddGoalsModule();
        return context;
    }

    /// <summary>Requirements scenario "Reopening the app".</summary>
    [Fact]
    public void Reopening_the_app()
    {
        // Given the person chose 2 weeks
        using (var first = Run(out var chosen))
        {
            chosen.SetTwoWeekStart(new DateOnly(2026, 10, 5));
            chosen.SetLength(IterationLength.TwoWeeks, new DateOnly(2026, 10, 19));
        }

        // When they reopen the app
        using var reopened = Run(out _);
        var view = reopened.Render<GoalsHost>();

        // Then the Goals view reads by 2 weeks
        view.WaitForAssertion(() =>
        {
            Assert.Equal("true", view.Find("[data-testid='goals-board-iteration-twoweeks']").GetAttribute("aria-checked"));
            Assert.Equal("5–18 Oct → 19 Oct – 1 Nov", view.Find("[data-testid='goals-board-window']").TextContent.Trim());
        });
    }
}
