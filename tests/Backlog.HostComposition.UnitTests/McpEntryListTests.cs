using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// <c>get_plan_items</c> over the harness's real <c>/mcp</c> endpoint: the status filter and
/// <c>includeBody</c> bind from the wire, and an argument the tool does not declare is ignored,
/// so a plugin that names a newer argument still gets an answer from an older app.
/// </summary>
public sealed class McpEntryListTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_filter_and_the_body_switch_bind_over_the_wire()
    {
        await using var harness = new McpHarness();
        using var client = harness.CreateClient();
        using var scope = harness.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskItems>();

        foreach (var (title, status) in new[] { ("Open step", "ready"), ("Finished step", "done") })
        {
            Assert.IsType<Ok<SavedTaskDto>>((await tasks.SaveFromTextAsync(null, $"# {title}\n`task` `{status}` `+wire`\n\nWhat to do.\n", 0, cancellationToken: Ct)).Value);
        }

        var all = McpToolCalls.Payload(await McpToolCalls.CallToolAsync(client, "get_plan_items", new { planId = "+wire", notAnArgument = true }, Ct));
        Assert.Equal(2, all["count"]!.GetValue<int>());
        Assert.All(all["entries"]!.AsArray(), entry => Assert.False(entry!.AsObject().ContainsKey("body")));

        var open = McpToolCalls.Payload(await McpToolCalls.CallToolAsync(
            client, "get_plan_items", new { planId = "+wire", status = new[] { "ready", "in_progress" }, includeBody = true }, Ct));
        var entry = Assert.Single(open["entries"]!.AsArray())!;
        Assert.Equal("Open step", entry["title"]!.GetValue<string>());
        Assert.Contains("What to do.", entry["body"]!.GetValue<string>(), StringComparison.Ordinal);
    }
}
