extern alias DesktopHarness;

using Backlog.Infrastructure.Sqlite.Progress;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;
using Backlog.Tests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Create plan from the Inbox is one change set (local ADR 0071 §2), in the desktop
/// harness's own composition: the item, the tasks the plan's import creates and the roadmap
/// plan document it lays out all land in the journal under the one person "Triage of
/// &lt;title&gt;" set the decision opens, so a restore takes the item and the plan it became
/// back together.
/// <para>
/// Only the drafter is a double, since the harness's own asks a model: it answers a fixed
/// plan under the tag the command hands it.
/// </para>
/// </summary>
[Collection(RoadmapImportCollection.Name)]
public sealed class CreatePlanChangeSetTests
{
    private const string Title = "Plan the journal";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_plan_from_an_item_is_one_change_set_holding_the_item_the_tasks_and_the_roadmap_plan()
    {
        using var harness = new Harness();
        using var scope = harness.Services.CreateScope();
        var inbox = scope.ServiceProvider.GetRequiredService<IInboxItems>();
        var databasePath = scope.ServiceProvider.GetRequiredService<RootedSqliteGoalRepository>().DatabasePath;

        var item = Assert.IsType<Ok<InboxItemDto>>((await inbox.CaptureAsync(Title, "What the plan is about.", cancellationToken: Ct)).Value).Value;
        Assert.IsType<Ok>((await inbox.AssignRepositoriesAsync(item.Id, ["backlog"], Ct)).Value);
        var before = (await JournalRows.ReadAsync(databasePath, Ct)).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

        var routed = Assert.IsType<Ok<InboxRoutedDto>>((await inbox.CreatePlanAsync(item.Id, cancellationToken: Ct)).Value).Value;
        Assert.Equal(2, routed.TaskIds.Count);

        // The harness's own background passes write beside the command, so the rows after
        // the snapshot are not all its: its set is the one the item's revision names.
        var after = (await JournalRows.ReadAsync(databasePath, Ct)).Where(row => row.Sequence > before).ToList();
        var itemRow = Assert.Single(after, row => row.DocumentKind == "inbox-item" && row.DocumentId.Equals(item.Id.ToString("D"), StringComparison.OrdinalIgnoreCase));
        var rows = after.Where(row => row.ChangeSetId == itemRow.ChangeSetId).ToList();

        Assert.All(rows, row => Assert.Equal($"Triage of {Title}", row.Label));
        Assert.All(rows, row => Assert.Equal("person", row.ActorKind));
        Assert.Equal(
            routed.TaskIds.Select(id => id.ToString("D")).Order(StringComparer.OrdinalIgnoreCase),
            rows.Where(row => row.DocumentKind == "task").Select(row => row.DocumentId).Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        Assert.Single(rows, row => row.DocumentKind == "roadmap-plan");
        // Every write the command made to the item and the tasks it routed to is in that set:
        // none went to a set of its own, an import's or an unknown writer's. Held on those
        // documents alone, so a background pass writing elsewhere in the window is not counted.
        var documents = routed.TaskIds.Select(id => id.ToString("D")).Append(item.Id.ToString("D")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var commandRows = after.Where(row => documents.Contains(row.DocumentId) || row.DocumentKind == "roadmap-plan").ToList();
        Assert.All(commandRows, row => Assert.Equal(itemRow.ChangeSetId, row.ChangeSetId));
        Assert.DoesNotContain(after, row => row.Label is { } label && label.StartsWith("Import of", StringComparison.Ordinal));
    }

    private sealed class Harness : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IAppFeatureSettings>(new AllFeaturesOn());
                services.AddSingleton<IInboxPlanDrafter>(new FixedDrafter());
            });
    }

    /// <summary>Answers a two-prompt plan with a <c>plan</c> entry, under the tag asked for,
    /// in the item's one repository.</summary>
    private sealed class FixedDrafter : IInboxPlanDrafter
    {
        public bool IsAvailable => true;

        public string? UnavailableReason => null;

        public Task<Result<InboxPlanDraftDto>> DraftAsync(InboxPlanDraftRequestDto request, CancellationToken cancellationToken = default)
        {
            var tag = request.PlanTag;
            var plan =
                $"# {Title}\n`plan` `+{tag}` `id:the-item` `repo:backlog`\n\nWhat the plan is about.\n\n"
                + $"# First prompt\n`prompt` `+{tag}` `id:first` `effort:3`\n\n"
                + $"# Second prompt\n`prompt` `+{tag}` `id:second` `after:first` `effort:2`\n";

            return Task.FromResult(Result.Success(new InboxPlanDraftDto(plan)));
        }
    }
}
