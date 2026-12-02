using Backlog.Desktop.UI.Changes;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Adapters.Goals.Sqlite;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The answer to an agent's restore proposal (local ADR 0071 §5), in the desktop harness's
/// own composition: the proposal is asked over the real <c>/mcp</c> endpoint, answered through
/// the notification centre, and handed by the real delivery to every handler the host
/// registers for the <c>mcp</c> source, with the real change journal and restore beside them.
/// Neither answer restores anything — Keep changes nothing, and Restore only opens the
/// Changes view, where the person still confirms — so the journal and the document read the
/// same after either.
/// <para>
/// Held here rather than against <see cref="RestoreProposalAnswers"/> alone, because a
/// handler on its own has no path to the store: a Keep that restored would need a
/// dependency the composition hands it, and only the composition can show it does not.
/// </para>
/// </summary>
public sealed class RestoreProposalAnswerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Keep_through_the_hosts_delivery_shows_nothing_and_leaves_the_journal_and_the_document_as_they_were()
    {
        await using var harness = new McpHarness();
        using var client = harness.CreateClient();
        var services = harness.Services;
        var (id, agent) = await SaveAsAgentAsync(services);
        var shown = AttachMainWindow(services);

        var notification = await ProposeAsync(client, agent.Id);
        var before = await StateAsync(services, id, agent.Id);

        await AnswerAsync(services, notification, RestoreProposals.KeepAnswer);

        Assert.Empty(shown);
        Assert.Equal(before, await StateAsync(services, id, agent.Id));
    }

    /// <summary>The control for the Keep test: the same delivery does reach the host's
    /// handler, which on Restore shows the confirmation panel and still restores nothing.</summary>
    [Fact]
    public async Task Restore_through_the_hosts_delivery_shows_the_confirmation_and_restores_nothing_yet()
    {
        await using var harness = new McpHarness();
        using var client = harness.CreateClient();
        var services = harness.Services;
        var (id, agent) = await SaveAsAgentAsync(services);
        var shown = AttachMainWindow(services);

        var notification = await ProposeAsync(client, agent.Id);
        var before = await StateAsync(services, id, agent.Id);

        await AnswerAsync(services, notification, RestoreProposals.RestoreAnswer);

        var request = Assert.Single(shown);
        Assert.Equal(ChangesSurfaceQuery.SurfaceId, request.SurfaceId);
        Assert.Equal(agent.Id.ToString("D"), request.Query[ChangesSurfaceQuery.RestoreKey]);
        Assert.Equal(before, await StateAsync(services, id, agent.Id));
    }

    /// <summary>An entry written under an agent's change set: what a proposal offers to restore.</summary>
    private static async Task<(Guid Id, ChangeSet Agent)> SaveAsAgentAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskItems>();
        var agent = ChangeSet.Start(ChangeActor.Agent, "an agent's run");
        using (ChangeContext.Enter(agent))
        {
            var saved = Assert.IsType<Ok<SavedTaskDto>>((await tasks.SaveFromTextAsync(null, "# Written by the agent\n`task`\n", 0, cancellationToken: Ct)).Value).Value;
            return (saved.Entry.Id, agent);
        }
    }

    private static async Task<Guid> ProposeAsync(HttpClient client, Guid changeSetId)
    {
        var body = await McpToolCalls.CallToolAsync(client, "propose_restore", new { changeSetId }, Ct);
        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);

        return Guid.Parse(McpToolCalls.Payload(body)["id"]!.GetValue<string>());
    }

    /// <summary>Answers from this device, through the one path every reply takes: the answer is
    /// stored, then handed to the source's handlers before the call returns.</summary>
    private static async Task AnswerAsync(IServiceProvider services, Guid notification, string choice)
    {
        var answered = await services.GetRequiredService<INotificationCentre>().AnswerAsync(notification, [choice], null, cancellationToken: Ct);
        Assert.IsType<Ok<NotificationAnswer>>(answered.Value);
    }

    private static List<SurfaceRequest> AttachMainWindow(IServiceProvider services)
    {
        var shown = new List<SurfaceRequest>();
        services.GetRequiredService<MainWindowSurfaces>().Attach(request =>
        {
            shown.Add(request);
            return Task.FromResult(true);
        });

        return shown;
    }

    /// <summary>What a restore would change: the journal's rows, whether the agent's change set
    /// reads restored, and the entry's version and text.</summary>
    private static async Task<string> StateAsync(IServiceProvider services, Guid id, Guid changeSetId)
    {
        using var scope = services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskItems>();
        var databasePath = scope.ServiceProvider.GetRequiredService<RootedSqliteGoalRepository>().DatabasePath;
        var entry = await services.GetRequiredService<IChangeJournal>().FindAsync(changeSetId, Ct);
        Assert.NotNull(entry);
        // A restore tombstones the entry the change set created, so a missing one is state too.
        var item = await tasks.GetAsync(id, Ct);

        var rows = (await JournalRows.ReadAsync(databasePath, Ct))
            .Where(row => row.ChangeSetId.Equals(changeSetId.ToString("D"), StringComparison.OrdinalIgnoreCase)
                || row.DocumentId.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase));

        return string.Join(
            '\n',
            [
                $"undone by {entry.ChangeSet.UndoneBy?.ToString("D") ?? "none"}, {entry.DocumentCount} documents",
                $"entry {await tasks.GetUpdatedAtAsync(id, Ct):O}: {item?.Body ?? "(gone)"}",
                .. rows.Select(row => row.ToString()),
            ]);
    }
}
