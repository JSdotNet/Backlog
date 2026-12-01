using Backlog.SharedKernel.Changes;
using Backlog.UI.Components.Changes;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// What one restore did, in one sentence (local ADR 0071 §4): the documents restored,
/// the ones kept as they are, and — apart from both — the ones that could not be
/// written, which wear the error style because nobody chose to leave them.
/// </summary>
public sealed class ChangeSetRestoreOutcomeTests
{
    private const string Label = "Restore of transition";

    [Theory]
    [InlineData(2, 0, 0, "Restore of transition: 2 documents restored.")]
    [InlineData(1, 1, 0, "Restore of transition: 1 document restored, 1 kept as it is.")]
    [InlineData(2, 2, 1, "Restore of transition: 2 documents restored, 2 kept as they are, 1 could not be written.")]
    [InlineData(1, 0, 3, "Restore of transition: 1 document restored, 3 could not be written.")]
    [InlineData(0, 2, 0, "Nothing was restored: every document was kept as it is.")]
    [InlineData(0, 0, 1, "Nothing was restored: 1 document could not be written.")]
    [InlineData(0, 1, 2, "Nothing was restored: 2 documents could not be written, 1 kept as it is.")]
    public void It_names_restored_kept_and_failed_documents_apart(int restored, int kept, int failed, string expected)
    {
        var outcome = new RestoreOutcome(restored > 0 ? Guid.NewGuid() : null, Label, restored, kept, failed);

        Assert.Equal(expected, ChangeSetRestoreOutcome.Describe(outcome));
    }

    [Fact]
    public void A_restore_that_wrote_all_it_meant_to_is_a_status_note()
    {
        using var context = Context();

        var note = context.Render<ChangeSetRestoreOutcome>(parameters => parameters
            .Add(p => p.Outcome, new RestoreOutcome(Guid.NewGuid(), Label, 2, 1, 0)));

        var element = note.Find("[data-testid='change-restore-outcome']");
        Assert.Equal("status", element.GetAttribute("role"));
        Assert.Contains("2 documents restored, 1 kept as it is", element.TextContent, StringComparison.Ordinal);
        Assert.Empty(note.FindAll(".app-error-message"));
    }

    [Fact]
    public void A_restore_with_a_failed_write_is_an_alert()
    {
        using var context = Context();

        var alert = context.Render<ChangeSetRestoreOutcome>(parameters => parameters
            .Add(p => p.Outcome, new RestoreOutcome(Guid.NewGuid(), Label, 1, 0, 1))
            .Add(p => p.TestId, "outcome"));

        var element = alert.Find("[data-testid='outcome']");
        Assert.Equal("alert", element.GetAttribute("role"));
        Assert.Contains("1 could not be written", element.TextContent, StringComparison.Ordinal);
    }

    private static BunitContext Context()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }
}
