using Backlog.Modules.Work.Contracts.Tasks.Services;
using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// Requirement "A synced change waits for the editing to end",
/// .devbook/domain/work/requirements.task.md: a newer copy of the task being edited
/// arrives through a sync pull — written to the store by something other than this
/// list, then a reload asked for — while the person's caret is in its body.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class SyncedChangeMidEditTests
{
    private const string Typed = "First paragraph, being extended";

    private const string Synced = "Rewritten on the laptop.";

    [Fact]
    public async Task A_change_arrives_mid_edit()
    {
        // Given the person editing a task's body
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Draft the rollout\n`task` `!ready`\n\nFirst paragraph.\n");
        await host.OpenAsync(row);
        var pane = host.Render();
        await pane.Find("[data-testid='entry-body-editor'] textarea").InputAsync(new() { Value = Typed + "\n" });

        // When a newer copy of that task arrives
        await NewerCopyFromElsewhereAsync(host, row.Id!.Value);
        await host.State.ReloadFromStoreAsync();

        // Then the body under the caret is unchanged until the editing ends: the
        // typed text is what the open entry holds, the newer copy is not on it, and
        // the reload is owed rather than dropped
        var open = host.State.SelectedRow;
        Assert.NotNull(open);
        Assert.Contains(Typed, open!.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain(Synced, open.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain(Synced, pane.Find("[data-testid='entry-body-editor']").OuterHtml, StringComparison.Ordinal);
        Assert.True(host.State.ReloadIsDeferred);
    }

    /// <summary>The other device's copy, landed in the store: the same entry with a
    /// rewritten body, written through the module's use cases rather than this list.</summary>
    private static async Task NewerCopyFromElsewhereAsync(TasksPaneHost host, Guid id)
    {
        var entries = host.EntriesElsewhere();
        var entry = (await entries.ListAsync(TestContext.Current.CancellationToken)).Single(e => e.Id == id);
        var raw = EntryTextParser.ToRawText(entry);
        var saved = await entries.SaveFromTextAsync(
            entry.Id,
            EntryTextParser.ReplaceParentText(raw, $"# Draft the rollout\n`task` `!ready`\n\n{Synced}"),
            entry.Order,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(saved.Value);
    }
}
