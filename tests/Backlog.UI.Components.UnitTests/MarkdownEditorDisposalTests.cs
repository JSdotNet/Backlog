namespace Backlog.UI.Components.UnitTests;

public sealed class MarkdownEditorDisposalTests
{
    [Fact]
    public async Task An_unwatch_that_times_out_on_dispose_is_swallowed()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.SetupVoid("backlogMarkdownEditor.watch", _ => true).SetVoidResult();
        context.JSInterop.SetupVoid("backlogMarkdownEditor.unwatch", _ => true)
            .SetException(new TaskCanceledException("The JS call timed out."));

        var view = context.Render<MarkdownEditor>(parameters => parameters.Add(editor => editor.Value, "Hello"));

        // Disposed directly: DisposeComponentsAsync does not surface a cancelled disposal.
        await view.Instance.DisposeAsync();

        Assert.Single(context.JSInterop.Invocations["backlogMarkdownEditor.unwatch"]);
    }
}
