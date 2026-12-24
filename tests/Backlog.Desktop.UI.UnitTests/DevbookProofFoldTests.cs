using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Scenarios;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Proof fold under a rule chapter: a claim's page is its chapter, so under a
/// requirement's, an invariant's or a quality scenario's heading the pane folds away
/// the linked tests with their results, the journey run with its screenshot, the proof
/// verdict and a quality scenario's value against its budget — read from the trace and
/// manifest on <c>evidence/main</c>, or from the run committed beside
/// <c>scenarios.md</c> when no trace is there, with a source line saying which.
/// </summary>
public sealed class DevbookProofFoldTests
{
    private const string Document = ".domain/orders/requirements.md";

    private const string Body = """
        # Requirements

        ## Checkout

        ```meta
        type: requirements
        ```

        ### Requirement: Guest pays

        ```meta
        type: requirement
        tests: [seam:dotnet:Orders.Tests.CheckoutTests.Guest_pays]
        ```

        The system SHALL let a guest pay.

        #### Scenario: A guest at the till

        Proved by: scenarios.md#pay

        ### Requirement: Invoice follows payment

        ```meta
        type: requirement
        ```

        The system SHALL send the invoice after payment.
        """;

    private const string Trace = """
        {
          "version": 1, "branch": "main", "commit": "3f9c2e1aa0b", "ranAt": "2026-12-06T10:00:00Z", "depth": "full", "testingLevel": 2,
          "rows": [
            { "chapter": ".devbook/domain/orders/requirements.md#requirement-guest-pays", "kind": "requirement", "expected": ["seam", "integration", "e2e"], "linked": ["seam", "e2e"], "result": "passed", "proof": "PROVEN", "flags": [] },
            { "chapter": ".devbook/domain/orders/requirements.md#requirement-invoice-follows-payment", "kind": "requirement", "expected": ["seam"], "linked": [], "result": null, "proof": null, "flags": [ { "flag": "no test linked", "severity": "error" } ] },
            { "chapter": ".devbook/arc42/10-quality.md#search-is-fast", "kind": "quality", "expected": ["count", "bench"], "linked": ["bench"], "result": "failed", "proof": null, "flags": [ { "flag": "failed", "severity": "error" } ] }
          ]
        }
        """;

    private const string Manifest = """
        {
          "version": 1, "branch": "main", "commit": "3f9c2e1aa0b", "ranAt": "2026-12-06T10:00:00Z", "depth": "full",
          "items": [
            { "claim": ".devbook/domain/orders/requirements.md#requirement-guest-pays", "kind": "test", "path": "tests/checkout.trx", "outcome": "passed" },
            { "claim": ".devbook/domain/orders/requirements.md#requirement-guest-pays", "kind": "proof", "path": "proof/guest.json", "outcome": "passed", "verdict": "PROVEN" },
            { "claim": ".devbook/arc42/10-quality.md#search-is-fast", "kind": "perf", "path": "perf/search.json", "outcome": "failed", "value": 412, "budget": 300, "unit": "ms" },
            { "claim": ".devbook/domain/orders/requirements.md#somewhere-else", "kind": "test", "path": "tests/other.trx", "outcome": "failed" }
          ]
        }
        """;

    private static DevbookTraceTable Traced(string evidenceRef = DevbookEvidence.DefaultRef) =>
        DevbookTraceTable.Parse(Trace)! with { Manifest = DevbookEvidenceManifest.Parse(Manifest), EvidenceRef = evidenceRef };

    [Fact]
    public void A_traced_requirement_folds_its_tests_results_journey_and_verdict_under_it()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, Traced(), Catalog(withRun: true));

        var folds = view.FindAll("[data-testid='devbook-proof-fold']");
        Assert.Equal(2, folds.Count);
        var fold = folds[0];

        Assert.Equal("evidence", fold.GetAttribute("data-source"));
        Assert.StartsWith("Proof from evidence/main · trace of 3f9c2e1", fold.QuerySelector("[data-testid='devbook-proof-fold-source']")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("testing level 2", fold.QuerySelector("[data-testid='devbook-proof-fold-source']")!.TextContent, StringComparison.Ordinal);

        var verdict = fold.QuerySelector("[data-testid='devbook-proof-fold-verdict']")!;
        Assert.Equal("proven", verdict.QuerySelector("[data-testid='devbook-proof-mark']")!.GetAttribute("data-rung"));
        Assert.Equal("proof PROVEN", verdict.QuerySelector("[data-testid='devbook-proof-fold-proof']")!.TextContent.Trim());

        Assert.Contains("Orders.Tests.CheckoutTests.Guest_pays", fold.QuerySelector("[data-testid='devbook-proof-fold-link']")!.TextContent, StringComparison.Ordinal);
        var result = Assert.Single(fold.QuerySelectorAll("[data-testid='devbook-proof-fold-result']"));
        Assert.Contains("tests/checkout.trx", result.TextContent, StringComparison.Ordinal);
        Assert.Equal("passed", result.QuerySelector("[data-testid='devbook-proof-fold-outcome']")!.TextContent.Trim());

        var journey = Assert.Single(fold.QuerySelectorAll("[data-testid='devbook-proof-fold-journey']"));
        Assert.Contains("Pay as a guest › Pay", journey.TextContent, StringComparison.Ordinal);
        Assert.Contains("passed", journey.TextContent, StringComparison.Ordinal);
        Assert.Equal("shown", journey.QuerySelector("[data-testid='devbook-scenario-shot']")!.GetAttribute("data-kind"));
    }

    [Fact]
    public void The_fold_is_closed_until_the_reader_opens_it()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, Traced(), Catalog(withRun: true));

        var toggle = view.FindAll("[data-testid='devbook-proof-fold-toggle']")[0];
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("Proof", toggle.QuerySelector(".fold__label")!.TextContent.Trim());
        Assert.True(view.FindAll(".fold__region")[0].HasAttribute("hidden"));

        toggle.Click();

        Assert.Equal("true", view.FindAll("[data-testid='devbook-proof-fold-toggle']")[0].GetAttribute("aria-expanded"));
        Assert.False(view.FindAll(".fold__region")[0].HasAttribute("hidden"));
    }

    [Fact]
    public void A_requirement_with_no_test_shows_the_traces_flag_and_no_links()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, Traced(), Catalog(withRun: true));

        var fold = view.FindAll("[data-testid='devbook-proof-fold']")[1];
        Assert.NotNull(fold.QuerySelector("[data-testid='devbook-proof-fold-no-links']"));
        var flag = Assert.Single(fold.QuerySelectorAll("[data-testid='devbook-proof-flag']"));
        Assert.Equal("no test linked", flag.TextContent.Trim());
        Assert.Equal("true", flag.GetAttribute("data-blocks"));
        Assert.Empty(fold.QuerySelectorAll("[data-testid='devbook-proof-fold-journey']"));
    }

    [Fact]
    public void Without_a_trace_the_run_committed_beside_scenarios_is_the_source_and_ran_passed_proven_are_hidden()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, trace: null, Catalog(withRun: true));

        var fold = view.FindAll("[data-testid='devbook-proof-fold']")[0];
        Assert.Equal("committed", fold.GetAttribute("data-source"));
        Assert.StartsWith("Proof from the run committed beside scenarios.md", fold.QuerySelector("[data-testid='devbook-proof-fold-source']")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("evidence/main holds no trace", fold.QuerySelector("[data-testid='devbook-proof-fold-source']")!.TextContent, StringComparison.Ordinal);

        // The links stay; what only a trace can say does not.
        Assert.NotNull(fold.QuerySelector("[data-testid='devbook-proof-fold-link']"));
        Assert.Null(fold.QuerySelector("[data-testid='devbook-proof-fold-verdict']"));
        Assert.Null(fold.QuerySelector("[data-testid='devbook-proof-mark']"));
        Assert.Null(fold.QuerySelector("[data-testid='devbook-proof-fold-results']"));
        Assert.Contains("committed beside scenarios.md", fold.QuerySelector("[data-testid='devbook-proof-fold-journey']")!.TextContent, StringComparison.Ordinal);
        Assert.Empty(view.FindAll(".md-chapter-head [data-testid='devbook-proof-mark']"));
    }

    [Fact]
    public void Without_a_trace_or_a_run_the_fold_shows_the_links_and_the_checks_flags()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, trace: null, Catalog(withRun: false));

        var folds = view.FindAll("[data-testid='devbook-proof-fold']");
        Assert.Equal("none", folds[0].GetAttribute("data-source"));
        Assert.StartsWith("No trace yet", folds[0].QuerySelector("[data-testid='devbook-proof-fold-source']")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(["no run"], folds[0].QuerySelectorAll("[data-testid='devbook-proof-flag']").Select(flag => flag.TextContent.Trim()));
        Assert.Contains("never run", folds[0].QuerySelector("[data-testid='devbook-proof-fold-journey']")!.TextContent, StringComparison.Ordinal);

        var flag = Assert.Single(folds[1].QuerySelectorAll("[data-testid='devbook-proof-flag']"));
        Assert.Equal("no test linked", flag.TextContent.Trim());
        Assert.Equal("false", flag.GetAttribute("data-blocks"));
    }

    [Theory]
    [InlineData(true, "evidence/release", "· evidence/release holds no trace")]
    [InlineData(true, null, "· the evidence source is turned off")]
    [InlineData(false, null, "The evidence source is turned off · ran, passed and proven stay hidden")]
    public void Without_a_trace_the_source_names_the_configured_ref_or_says_the_source_is_off(bool withRun, string? evidenceRef, string says)
    {
        using var context = new BunitContext();

        // The same text was read for the default ref first: a moved setting reads it again.
        var catalog = Catalog(withRun);
        Render(context, Document, Body, trace: null, catalog);
        var view = Render(context, Document, Body, trace: null, catalog, evidenceRef);

        var source = view.FindAll("[data-testid='devbook-proof-fold-source']")[0].TextContent;
        Assert.Contains(says, source, StringComparison.Ordinal);
        Assert.DoesNotContain(DevbookEvidence.DefaultRef, source, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_rule_chapter_carries_a_fold()
    {
        using var context = new BunitContext();
        var view = Render(context, Document, Body, Traced(), Catalog(withRun: true));

        var chapters = view.FindAll("[data-testid='devbook-proof-fold-toggle']").Select(toggle => toggle.GetAttribute("data-chapter"));
        Assert.Equal(
            [".domain/orders/requirements.md#requirement-guest-pays", ".domain/orders/requirements.md#requirement-invoice-follows-payment"],
            chapters);

        Assert.Null(DevbookProofInsert.For(new OneRepository(), "backlog", ".domain/orders/context.md", "# Orders\n\n## Order\n\n```meta\ntype: aggregate\n```\n", Traced(), null));
    }

    [Fact]
    public void A_quality_scenario_shows_its_value_against_its_budget()
    {
        const string quality = """
            # Quality Requirements

            ## Search is fast

            ```meta
            tests: [bench:dotnet:Search.Benchmarks.Query]
            ```

            Search answers within 300 ms.
            """;

        using var context = new BunitContext();
        var view = Render(context, ".arc42/10-quality.md", quality, Traced(), Catalog(withRun: false));

        var fold = Assert.Single(view.FindAll("[data-testid='devbook-proof-fold']"));
        var measurement = Assert.Single(fold.QuerySelectorAll("[data-testid='devbook-proof-fold-measurement']"));
        Assert.Contains("412 ms against a budget of 300 ms", measurement.TextContent, StringComparison.Ordinal);
        Assert.Contains("failed", measurement.TextContent, StringComparison.Ordinal);

        // The heading carries the quality scenario's mark and its flag.
        var head = view.FindAll(".md-chapter-head").Single(h => h.TextContent.Contains("Search is fast", StringComparison.Ordinal));
        Assert.Equal("ran", head.QuerySelector("[data-testid='devbook-proof-mark']")!.GetAttribute("data-rung"));
        Assert.Equal("failed", head.QuerySelector("[data-testid='devbook-proof-flag']")!.TextContent.Trim());
    }

    [Fact]
    public void A_quality_scenario_with_no_trace_is_known_by_its_bench_link()
    {
        var chapter = Backlog.UI.Components.Markdown.MarkdownChapters.Split("# Quality\n\n## Search is fast\n\n```meta\ntests: [bench:dotnet:Search.Benchmarks.Query]\n```\n\nFast.\n")[1];

        var proof = DevbookProof.For(".arc42/10-quality.md", chapter, trace: null, catalog: null)!;

        Assert.True(proof.IsQuality);
        Assert.False(proof.Traced);
        Assert.Equal(DevbookProofSource.None, proof.Source);
        Assert.Equal("bench", Assert.Single(proof.Links).Level);
        Assert.Null(DevbookProof.For(".arc42/08-concepts.md", chapter, trace: null, catalog: null));
    }

    [Fact]
    public void A_trace_with_no_row_for_the_chapter_says_so_rather_than_that_there_is_no_trace()
    {
        var chapter = Backlog.UI.Components.Markdown.MarkdownChapters.Split("# R\n\n## Requirement: Refunds\n\n```meta\ntype: requirement\n```\n\nRefund.\n")[1];

        var proof = DevbookProof.For(Document, chapter, Traced(), Catalog(withRun: true))!;

        Assert.False(proof.Traced);
        Assert.Equal(DevbookProofSource.None, proof.Source);
        Assert.StartsWith("The trace of 3f9c2e1 on evidence/main has no row for this chapter", proof.SourceLine, StringComparison.Ordinal);
    }

    [Fact]
    public void A_journey_the_catalog_does_not_hold_yet_raises_no_run_flag()
    {
        var chapter = Backlog.UI.Components.Markdown.MarkdownChapters.Split(Body)[2];

        var proof = DevbookProof.For(Document, chapter, trace: null, catalog: null)!;

        Assert.Equal("Requirement: Guest pays", proof.Title);
        Assert.Null(Assert.Single(proof.Journeys).Scenario);
        Assert.Empty(proof.Flags);
    }

    [Fact]
    public void The_c4_insert_and_the_proof_fold_share_a_heading()
    {
        Func<int, string, int, RenderFragment?> c4 = (position, _, _) => position == 2 ? builder => builder.AddMarkupContent(0, "<i data-testid='c4'></i>") : null;
        var proofs = DevbookProofInsert.For(new OneRepository(), "backlog", Document, Body, Traced(), null)!;

        var both = DevbookProofInsert.Combine(c4, proofs)!;

        using var context = new BunitContext();
        var rendered = context.Render(both(2, "Requirement: Guest pays", 3)!);
        Assert.Single(rendered.FindAll("[data-testid='c4']"));
        Assert.Single(rendered.FindAll("[data-testid='devbook-proof-fold']"));
        Assert.Null(both(0, "Requirements", 1));
        Assert.Same(proofs, DevbookProofInsert.Combine(null, proofs));
    }

    private static DevbookScenarioCatalog Catalog(bool withRun)
    {
        var file = ScenarioPageParser.ParseFile(
            "# Scenarios\n\n## Pay as a guest\n\n```meta\ntype: scenario\n```\n\n### Pay\n\n- **Given** a cart\n- **When** the guest pays\n- **Then** the order is paid\n\n![The paid order](shot:paid)\n",
            ".devbook/domain/orders/scenarios.md");
        var journey = file.Scenarios[0];
        var ranAt = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        var run = withRun
            ? new ScenarioRun(3, "abc12345", ranAt, null,
                [new ScenarioRunPart("Pay", "pay", ScenarioOutcome.Passed, 1200, null)],
                new Dictionary<string, ScenarioRunShot> { ["paid"] = new("paid", "paid.png", "pay", ranAt) })
            : null;

        return new DevbookScenarioCatalog(
        [
            new DevbookScenario(journey, "orders/scenarios.md", "abc12345", run,
                withRun ? ScenarioState.Passed : ScenarioState.NeverRun,
                Path.Combine(Path.GetTempPath(), "orders-scenarios", "pay-as-a-guest"))
        ]);
    }

    private static IRenderedComponent<FileView> Render(BunitContext context, string document, string body, DevbookTraceTable? trace, DevbookScenarioCatalog catalog, string? evidenceRef = DevbookEvidence.DefaultRef) =>
        context.Render<FileView>(parameters => parameters
            .Add(v => v.Name, Path.GetFileName(document))
            .Add(v => v.Body, body)
            .Add(v => v.AllowChapterCopy, true)
            .Add(v => v.DevbookDocumentPath, document)
            .Add(v => v.ChapterAdornment, DevbookSyncAdornment.For(null, new OneRepository(), "backlog", document, trace))
            .Add(v => v.ChapterInsert, DevbookProofInsert.For(new OneRepository(evidenceRef), "backlog", document, body, trace, new DevbookScenarioImages(null) { Catalog = catalog }))
            .Add(v => v.TestId, "file"));

    // Differs from StubFolderSource: resolves every alias to JSdotNet/Backlog.
    private sealed class OneRepository(string? evidenceRef = DevbookEvidence.DefaultRef) : IDevbookFolderSource
    {
        public string? EvidenceRef(string? repositoryAlias) => evidenceRef;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public string StorageDirectory => Path.GetTempPath();

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => DevbookFolderSetting.Defaults();

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            new(key, true, null, "JSdotNet/Backlog", null, null);

        public void NotifyContentChanged()
        {
        }
    }
}
