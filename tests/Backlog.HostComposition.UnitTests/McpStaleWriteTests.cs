using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The <c>expectedUpdatedAt</c> refusal over the harness's real <c>/mcp</c> endpoint (the
/// stale-write risk of <c>.devbook/architecture/11-risks-and-technical-debt.md</c>, R11): a session
/// reads an entry with <c>read_item</c>, another writer saves it, and the session's write
/// handed the version it read is answered <c>tasks.stale_write</c> and writes nothing — not
/// to the entry, and not to the change journal.
/// <para>
/// <c>TrackerToolsTests</c> holds the refusal against a port double; this holds it end to
/// end, through the real store's version check, the tool filters and the wire.
/// </para>
/// </summary>
public sealed class McpStaleWriteTests
{
    private const string StaleWrite = "tasks.stale_write";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_write_on_a_version_another_save_replaced_is_refused_and_writes_nothing_and_one_on_a_fresh_read_lands()
    {
        await using var harness = new McpHarness();
        using var client = harness.CreateClient();
        using var scope = harness.Services.CreateScope();
        var tasks = new ModuleTasks(scope.ServiceProvider);
        var databasePath = scope.ServiceProvider.GetRequiredService<RootedSqliteGoalRepository>().DatabasePath;

        var created = Assert.IsType<Ok<SaveTaskFromText.Response>>((await tasks.SaveFromTextAsync(null, "# Shared\n`task`\n", 0, cancellationToken: Ct)).Value).Value;
        var id = created.Entry.Id;

        var read = await CallToolAsync(client, "read_item", new { id });
        Assert.DoesNotContain("\"isError\":true", read, StringComparison.Ordinal);
        var version = UpdatedAtOf(read);

        // Another writer saves the entry after the session's read.
        Assert.IsType<Ok<SaveTaskFromText.Response>>((await tasks.SaveFromTextAsync(id, "# Shared\n`task`\n\nEdited elsewhere.\n", created.Entry.Order, cancellationToken: Ct)).Value);
        var held = await tasks.GetUpdatedAtAsync(id, Ct);
        var journalled = (await JournalRows.ReadAsync(databasePath, Ct)).Where(row => row.DocumentId.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase)).ToList();

        var refused = await CallToolAsync(client, "comment", new { id, text = "A note from the session.", expectedUpdatedAt = version, sessionId = "sess-stale" });

        Assert.Contains("\"isError\":true", refused, StringComparison.Ordinal);
        Assert.Contains(StaleWrite, refused, StringComparison.Ordinal);
        Assert.Equal(held, await tasks.GetUpdatedAtAsync(id, Ct));
        var entry = await tasks.GetAsync(id, Ct);
        Assert.NotNull(entry);
        Assert.Contains("Edited elsewhere.", entry.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("A note from the session.", entry.Body, StringComparison.Ordinal);
        Assert.Equal(
            journalled,
            (await JournalRows.ReadAsync(databasePath, Ct)).Where(row => row.DocumentId.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase)).ToList());

        // The same write on a fresh read lands: the version survives the wire, so the check
        // refuses only a version another save replaced, not every one.
        var reread = await CallToolAsync(client, "read_item", new { id });
        var landed = await CallToolAsync(client, "comment", new { id, text = "A note from the session.", expectedUpdatedAt = UpdatedAtOf(reread), sessionId = "sess-stale" });

        Assert.DoesNotContain("\"isError\":true", landed, StringComparison.Ordinal);
        Assert.NotEqual(held, await tasks.GetUpdatedAtAsync(id, Ct));
        var commented = await tasks.GetAsync(id, Ct);
        Assert.NotNull(commented);
        Assert.Contains("A note from the session.", commented.Body, StringComparison.Ordinal);
        Assert.Contains("Edited elsewhere.", commented.Body, StringComparison.Ordinal);
    }

    /// <summary>The <c>updatedAt</c> a <c>read_item</c> answered.</summary>
    private static string UpdatedAtOf(string body)
    {
        var updatedAt = McpToolCalls.Payload(body)["updatedAt"]?.GetValue<string>();

        Assert.False(string.IsNullOrEmpty(updatedAt), $"read_item answered no updatedAt. Body:\n{body}");
        return updatedAt;
    }

    private static Task<string> CallToolAsync(HttpClient client, string name, object arguments) =>
        McpToolCalls.CallToolAsync(client, name, arguments, Ct);
}
