using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Quality;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Quality tab: per boundary — Architecture first, then each bounded context —
/// how many claims block the repository's next testing level; a boundary's summary
/// of kinds by level, shape and ladder; its claims grouped by what blocks them, each
/// leading to its chapter with the Proof fold open. Read from the chapters joined with
/// the trace on <c>evidence/main</c>; without a trace, ran, passed and proven stay hidden.
/// </summary>
public sealed class DevbookQualityViewTests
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

        ### Requirement: Refund returns the money

        ```meta
        type: requirement
        tests: [unit:dotnet:Orders.Tests.RefundTests.Refund_returns_the_money]
        ```

        The system SHALL return the money on a refund.
        """;

    private const string Trace = """
        {
          "version": 1, "branch": "main", "commit": "3f9c2e1aa0b", "ranAt": "2026-12-06T10:00:00Z", "depth": "full", "testingLevel": 1,
          "rows": [
            { "chapter": ".devbook/domain/orders/requirements.md#requirement-guest-pays", "kind": "requirement", "expected": ["seam", "integration", "e2e"], "linked": ["seam", "e2e"], "result": "passed", "proof": "PROVEN", "flags": [] },
            { "chapter": ".devbook/domain/orders/requirements.md#requirement-invoice-follows-payment", "kind": "requirement", "expected": ["seam", "integration", "e2e"], "linked": [], "result": null, "proof": null, "flags": [ { "flag": "no test linked", "severity": "warning" } ] },
            { "chapter": ".devbook/domain/orders/requirements.md#requirement-refund-returns-the-money", "kind": "requirement", "expected": ["seam", "integration", "e2e"], "linked": ["unit"], "result": "passed", "proof": null, "flags": [ { "flag": "wrong level", "severity": "warning" }, { "flag": "no run", "severity": "warning" } ] }
          ]
        }
        """;

    private static DevbookTraceTable Traced() =>
        DevbookTraceTable.Parse(Trace)! with { EvidenceRef = DevbookEvidence.DefaultRef };

    [Fact]
    public void The_menu_lists_Architecture_first_then_each_context_with_its_blocking_count()
    {
        using var context = new BunitContext();
        var board = Render(context, Read(Traced()));

        var rows = board.FindAll("[data-testid='devbook-quality-nav'] [data-testid^='devbook-quality-nav-']")
            .Select(row => row.GetAttribute("data-testid")!)
            .Where(id => !id.EndsWith("-count", StringComparison.Ordinal) && !id.EndsWith("-ungrouped", StringComparison.Ordinal));
        Assert.Equal(["devbook-quality-nav-architecture", "devbook-quality-nav-Orders", "devbook-quality-nav-Billing"], rows);
        Assert.Equal("0", board.Find("[data-testid='devbook-quality-nav-architecture-count']").TextContent.Trim());
        Assert.Equal("2", board.Find("[data-testid='devbook-quality-nav-Orders-count']").TextContent.Trim());
        Assert.Equal("0", board.Find("[data-testid='devbook-quality-nav-Billing-count']").TextContent.Trim());

        // It opens on the first boundary that holds a claim.
        Assert.Equal("Orders", board.Find("[data-testid='devbook-quality-page']").GetAttribute("data-boundary"));
    }

    [Fact]
    public void A_boundary_opens_on_its_blocking_count_kinds_by_level_shape_and_ladder()
    {
        using var context = new BunitContext();
        var board = Render(context, Read(Traced()));

        var headline = board.Find("[data-testid='devbook-quality-headline']");
        Assert.Equal("2", headline.GetAttribute("data-count"));
        Assert.Equal("2 claims block L2 Traceable", headline.TextContent.Trim());

        var bar = board.Find("[data-testid='devbook-quality-kind-requirement']");
        Assert.Single(bar.QuerySelectorAll(".metric-breakdown-bar__segment--hatched"));
        Assert.Single(bar.QuerySelectorAll(".metric-breakdown-bar__segment--fault"));
        Assert.Contains("unit · below its level", bar.TextContent, StringComparison.Ordinal);
        Assert.Contains("no test", bar.TextContent, StringComparison.Ordinal);

        Assert.Contains("Shape:", board.Find("[data-testid='devbook-quality-shape']").TextContent, StringComparison.Ordinal);

        var steps = board.FindAll("[data-testid='devbook-quality-ladder-step']");
        Assert.Equal(["current", "next", "ahead", "ahead"], steps.Select(step => step.GetAttribute("data-state")));
        var next = steps[1].QuerySelector("[data-testid='devbook-quality-ladder-blockers']")!.TextContent;
        Assert.Contains("no test linked (1)", next, StringComparison.Ordinal);
        Assert.Contains("wrong level (1)", next, StringComparison.Ordinal);
    }

    [Fact]
    public void Claims_are_grouped_by_their_first_blocking_flag_each_row_with_its_parts_and_level_tagged_flags()
    {
        using var context = new BunitContext();
        var board = Render(context, Read(Traced()));

        var groups = board.FindAll("[data-testid='devbook-quality-group']");
        Assert.Equal(["no test linked", "wrong level", "none"], groups.Select(group => group.GetAttribute("data-flag")));
        Assert.Contains("Nothing blocks the next level", groups[2].TextContent, StringComparison.Ordinal);

        var refund = groups[1].QuerySelector("[data-testid='devbook-quality-claim']")!;
        Assert.Equal("requirement", refund.QuerySelector("[data-testid='devbook-quality-claim-kind']")!.TextContent.Trim());
        Assert.Equal("Refund returns the money", refund.QuerySelector("[data-testid='devbook-quality-claim-title']")!.TextContent.Trim());
        Assert.Equal(["unit"], refund.QuerySelectorAll("[data-testid='devbook-quality-claim-level']").Select(level => level.TextContent.Trim()));
        Assert.NotNull(refund.QuerySelector("[data-testid='devbook-quality-claim-below']"));
        Assert.Equal("passed", refund.QuerySelector("[data-testid='devbook-proof-mark']")!.GetAttribute("data-rung"));
        Assert.Equal(
            ["L2 · wrong level", "L3 · no run"],
            refund.QuerySelectorAll("[data-testid='devbook-proof-flag']").Select(flag => flag.TextContent.Trim()));
        Assert.Equal("Proof on the chapter →", refund.QuerySelector("[data-testid='devbook-quality-claim-proof']")!.TextContent.Trim());
    }

    [Fact]
    public void Without_a_trace_the_claims_keep_their_links_and_check_flags_and_hide_ran_passed_proven()
    {
        using var context = new BunitContext();
        var board = Render(context, Read(trace: null));

        Assert.StartsWith("No trace on evidence/main", board.Find("[data-testid='devbook-quality-source']").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(3, board.FindAll("[data-testid='devbook-quality-claim']").Count);
        Assert.Empty(board.FindAll("[data-testid='devbook-proof-mark']"));
        Assert.Equal(
            ["linked", "linked", "no test"],
            board.FindAll("[data-testid='devbook-quality-claim-untraced']").Select(mark => mark.TextContent.Trim()).Order(StringComparer.Ordinal));

        var flags = board.FindAll("[data-testid='devbook-proof-flag']").Select(flag => flag.TextContent.Trim()).ToList();
        Assert.Contains("L2 · no test linked", flags);
        Assert.Contains("L2 · wrong level", flags);
    }

    [Fact]
    public void A_claims_title_and_proof_link_open_its_chapter()
    {
        using var context = new BunitContext();
        var opened = new List<DevbookQualityClaim>();
        var board = Render(context, Read(Traced()), opened.Add);

        var row = board.FindAll("[data-testid='devbook-quality-claim']").Single(claim => claim.TextContent.Contains("Invoice follows payment", StringComparison.Ordinal));
        row.QuerySelector("[data-testid='devbook-quality-claim-title']")!.Click();
        board.FindAll("[data-testid='devbook-quality-claim']").Single(claim => claim.TextContent.Contains("Invoice follows payment", StringComparison.Ordinal))
            .QuerySelector("[data-testid='devbook-quality-claim-proof']")!.Click();

        Assert.Equal(2, opened.Count);
        var link = DevbookQualityReading.LinkFor(opened[0])!;
        Assert.Equal("domain", link.AreaKey);
        Assert.Equal("orders/requirements.md", link.RelativePath);
        Assert.Equal("requirement-invoice-follows-payment", link.Anchor);
    }

    [Fact]
    public void A_claim_opened_from_Quality_opens_its_Proof_fold_and_every_other_stays_folded()
    {
        using var context = new BunitContext();
        var claim = Read(Traced()).Boundaries.Single(boundary => boundary.Key == "Orders").Claims[1];

        var view = context.Render<CascadingValue<DevbookProofOpening>>(parameters => parameters
            .Add(cascade => cascade.Value, new DevbookProofOpening(claim.Address, 1))
            .Add(cascade => cascade.ChildContent, (RenderFragment)(builder =>
            {
                builder.OpenComponent<FileView>(0);
                builder.AddComponentParameter(1, nameof(FileView.Name), "requirements.md");
                builder.AddComponentParameter(2, nameof(FileView.Body), Body);
                builder.AddComponentParameter(3, nameof(FileView.DevbookDocumentPath), Document);
                builder.AddComponentParameter(4, nameof(FileView.ChapterInsert), DevbookProofInsert.For(new OneRepository(), "backlog", Document, Body, Traced(), null));
                builder.CloseComponent();
            })));

        var toggles = view.FindAll("[data-testid='devbook-proof-fold-toggle']");
        Assert.Equal(["false", "true", "false"], toggles.Select(toggle => toggle.GetAttribute("aria-expanded")));
        Assert.Equal(claim.Address, toggles[1].GetAttribute("data-chapter"));
    }

    [Fact]
    public void A_fold_stays_folded_when_no_claim_was_opened()
    {
        using var context = new BunitContext();
        var view = context.Render<FileView>(parameters => parameters
            .Add(v => v.Name, "requirements.md")
            .Add(v => v.Body, Body)
            .Add(v => v.DevbookDocumentPath, Document)
            .Add(v => v.ChapterInsert, DevbookProofInsert.For(new OneRepository(), "backlog", Document, Body, Traced(), null)));

        Assert.All(view.FindAll("[data-testid='devbook-proof-fold-toggle']"), toggle => Assert.Equal("false", toggle.GetAttribute("aria-expanded")));
    }

    private static DevbookQualityReading Read(DevbookTraceTable? trace)
    {
        var testingLevel = trace?.TestingLevel ?? 1;
        var read = DevbookQualityReading.ClaimsOf(Document, Body, "Orders", "domain", trace, null, DevbookFolderSetting.Defaults(), testingLevel).ToList();
        return new DevbookQualityReading(
            DevbookQuality.Boundaries(read.Select(entry => entry.Claim), testingLevel, ["Orders", "Billing"]),
            testingLevel,
            trace)
        {
            Rows = read.Where(entry => entry.Row is not null).ToDictionary(entry => entry.Claim.Address, entry => entry.Row!)
        };
    }

    private static IRenderedComponent<DevbookQualityBoard> Render(BunitContext context, DevbookQualityReading reading, Action<DevbookQualityClaim>? open = null)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render<DevbookQualityBoard>(parameters => parameters
            .Add(board => board.Reading, reading)
            .Add(board => board.OnOpenClaim, (DevbookQualityClaim claim) => open?.Invoke(claim)));
    }

    // Differs from StubFolderSource: resolves every alias to JSdotNet/Backlog.
    private sealed class OneRepository : IDevbookFolderSource
    {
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
