using System.Text.Json.Nodes;

using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// <c>import_plan</c> over the harness's real <c>/mcp</c> endpoint and SQLite: a plan brought in,
/// then a version that rewrites one step, drops one and adds one. Each call is one change set
/// (local ADR 0086 §7).
/// </summary>
[Collection(RoadmapImportCollection.Name)]
public sealed class McpImportPlanTests
{
    private const string Label = "Import of +mcpplan";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_later_version_keeps_the_ids_archives_the_dropped_step_and_is_one_change_set()
    {
        await using var harness = new McpHarness();
        using var client = harness.CreateClient();
        using var scope = harness.Services.CreateScope();
        var tasks = new ModuleTasks(scope.ServiceProvider);
        var databasePath = scope.ServiceProvider.GetRequiredService<RootedSqliteGoalRepository>().DatabasePath;

        var first = await ImportAsync(
            client,
            "# Keep\n`prompt` `+mcpplan` `id:keep`\n\nBefore.\n\n# Drop\n`prompt` `+mcpplan` `id:drop`\n");
        var ids = IdsOf(first, "created");
        var firstSet = Assert.Single(await ChangeSetsAsync(databasePath));

        var second = await ImportAsync(
            client,
            "# Kept\n`prompt` `+mcpplan` `id:keep`\n\nAfter.\n\n# New\n`prompt` `+mcpplan` `id:new` `after:keep`\n");

        Assert.Equal([ids[0]], IdsOf(second, "updated"));
        Assert.Equal([ids[1]], IdsOf(second, "archived"));
        var added = Assert.Single(IdsOf(second, "created"));

        var kept = await tasks.GetAsync(ids[0], Ct);
        Assert.Equal(("Kept", "After.", EntryStatus.Ready), (kept!.Title, kept.Body.Trim(), kept.Status));
        // Read back through the live read, so archived and not tombstoned.
        Assert.Equal(EntryStatus.Archived, (await tasks.GetAsync(ids[1], Ct))!.Status);
        Assert.Equal([ids[0].ToString()], (await tasks.GetAsync(added, Ct))!.DependsOn);

        var secondSet = Assert.Single(await ChangeSetsAsync(databasePath), set => set != firstSet);
        var written = (await JournalRows.ReadAsync(databasePath, Ct))
            .Where(row => row.ChangeSetId == secondSet && row.DocumentKind == "task")
            .ToList();
        Assert.Equal(new[] { ids[0], ids[1], added }.Order(), written.Select(row => Guid.Parse(row.DocumentId)).Order());
        Assert.All(written, row => Assert.Equal("agent", row.ActorKind, ignoreCase: true));
    }

    private static async Task<JsonNode> ImportAsync(HttpClient client, string rawText)
    {
        var body = await McpToolCalls.CallToolAsync(client, "import_plan", new { rawText, sessionId = "sess-import" }, Ct);

        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        return McpToolCalls.Payload(body);
    }

    private static List<Guid> IdsOf(JsonNode answer, string outcome) =>
        [.. answer[outcome]!["entries"]!.AsArray().Select(entry => entry!["id"]!.GetValue<Guid>())];

    private static async Task<List<string>> ChangeSetsAsync(string databasePath) =>
        [.. (await JournalRows.ReadAsync(databasePath, Ct))
            .Where(row => row.Label == Label)
            .Select(row => row.ChangeSetId)
            .Distinct()];
}
