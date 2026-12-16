namespace Backlog.UI.Components.UnitTests;

/// <summary>A run's stages drawn as steps a person opens, from the fence in a Markdown body.</summary>
public sealed class RunStagesTests : IDisposable
{
    private const string Fence = """
        ```run-stages
        Scope · done: No evidence was reported.
        Review · done: **No** findings, see `notes.md`.
        Verify · skipped: No runtime change.
        Build & Test · blocked: 2 tests fail.
        ```
        """;

    private readonly BunitContext _context = new();

    public void Dispose() => _context.Dispose();

    [Fact]
    public void A_stages_fence_draws_steps_with_the_blocked_and_the_evidence_free_ones_open()
    {
        var view = Render(Fence);

        Assert.Empty(view.FindAll("pre"));
        Assert.Equal(
            ["Scope", "Review", "Verify", "Build & Test"],
            view.FindAll("ol.flow-steps .flow-step__title").Select(title => title.TextContent));
        Assert.Equal(["Done", "Done", "Skipped", "Blocked"], view.FindAll(".flow-step__status").Select(status => status.TextContent));
        Assert.Equal(["true", "false", "false", "true"], Expanded(view));
        Assert.Equal([true, false, false, true], Shown(view));
    }

    [Fact]
    public void Opening_the_report_of_a_stage()
    {
        var view = Render(Fence);

        Toggles(view)[1].Click();

        // Any number may be open, so the two that started open stay so.
        Assert.Equal(["true", "true", "false", "true"], Expanded(view));
        Assert.Equal([true, true, false, true], Shown(view));

        Toggles(view)[1].Click();
        Assert.Equal(["true", "false", "false", "true"], Expanded(view));
        Assert.Equal([true, false, false, true], Shown(view));
    }

    [Fact]
    public void Each_step_controls_its_own_report_labelled_with_its_name_open_or_closed()
    {
        var view = Render(Fence);
        var names = new[] { "Scope", "Review", "Verify", "Build & Test" };

        foreach (var (index, toggle) in Toggles(view).Index())
        {
            var report = view.Find($"[id='{toggle.GetAttribute("aria-controls")}']");
            Assert.Equal(names[index], view.Find($"[id='{report.GetAttribute("aria-labelledby")}']").TextContent);
        }
    }

    [Fact]
    public void Two_fences_share_no_id()
    {
        var view = Render($"{Fence}\n\n{Fence}");

        var ids = view.FindAll("[id]").Select(element => element.Id).ToList();
        Assert.Equal(16, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void A_report_draws_its_inline_markdown_through_the_hosts_hook()
    {
        var view = _context.Render<MarkdownView>(parameters => parameters
            .Add(p => p.Blocks, MarkdownPreview.ParseDocument(Fence))
            .Add(p => p.HostInlineTarget, (target, _, kind) =>
                kind is MarkdownInlineKind.CodeSpan ? builder => builder.AddMarkupContent(0, $"<mark>{target}</mark>") : null));

        var output = Reports(view)[1].QuerySelector(".run-stages__output")!;
        Assert.Equal("<strong>No</strong> findings, see <mark>notes.md</mark>.", output.InnerHtml);
    }

    /// <summary>The phone's card parses its body on every render, so the blocks are new each time.</summary>
    [Fact]
    public void A_render_with_the_same_text_keeps_what_the_person_opened_and_closed()
    {
        var view = Render(Fence);
        Toggles(view)[0].Click();
        Toggles(view)[2].Click();

        view.Render(parameters => parameters.Add(p => p.Blocks, MarkdownPreview.ParseDocument(Fence)));

        Assert.Equal(["false", "false", "true", "true"], Expanded(view));
    }

    /// <summary>The centre hands the next notification to the same card.</summary>
    [Fact]
    public void A_render_with_other_text_starts_afresh()
    {
        var view = Render(Fence);
        Toggles(view)[0].Click();
        Toggles(view)[1].Click();

        view.Render(parameters => parameters.Add(
            p => p.Blocks,
            MarkdownPreview.ParseDocument(Fence.Replace("2 tests fail", "1 test fails", StringComparison.Ordinal))));

        Assert.Equal(["true", "false", "false", "true"], Expanded(view));
        Assert.Contains("1 test fails", Reports(view)[3].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fence_with_a_line_that_is_no_stage_draws_as_the_code_block_it_was()
    {
        var view = Render("```run-stages\nScope · done: Fine.\nsomething else\n```");

        Assert.Equal("""<div class="md-view"><pre class="md-code"><code>Scope · done: Fine.""" + "\n" + """something else</code></pre></div>""", view.Markup);
    }

    private IRenderedComponent<MarkdownView> Render(string markdown) =>
        _context.Render<MarkdownView>(parameters => parameters.Add(p => p.Blocks, MarkdownPreview.ParseDocument(markdown)));

    private static IReadOnlyList<AngleSharp.Dom.IElement> Toggles(IRenderedComponent<MarkdownView> view) =>
        view.FindAll("[data-testid='flow-step-toggle']");

    private static IReadOnlyList<AngleSharp.Dom.IElement> Reports(IRenderedComponent<MarkdownView> view) =>
        view.FindAll("[data-testid='run-stages-report']");

    private static IEnumerable<string?> Expanded(IRenderedComponent<MarkdownView> view) =>
        Toggles(view).Select(toggle => toggle.GetAttribute("aria-expanded"));

    private static IEnumerable<bool> Shown(IRenderedComponent<MarkdownView> view) =>
        Reports(view).Select(report => !report.HasAttribute("hidden"));
}
