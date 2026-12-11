using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Layout;
using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The proof mark beside a requirement's or invariant's heading: how far its proof
/// reached — linked · ran · passed · proven — read from the trace table devbook's
/// check wrote to the repository's evidence source, its failing flags the tooltip,
/// and nothing at all where no table exists.
/// </summary>
public sealed class DevbookProofMarkTests : IDisposable
{
    private const string Document = ".domain/orders/requirements.md";

    private const string Body = """
        # Requirements

        ## Guest pays

        A guest can pay.

        ## Coupon expires

        An expired coupon is refused.

        ## Invoice follows payment

        The invoice is sent after payment.

        ## Total never negative

        An order total is never negative.

        ## Not traced

        No row.
        """;

    private const string Trace = """
        {
          "version": 1,
          "branch": "main",
          "commit": "3f9c2e1aa0b",
          "ranAt": "2026-12-06T10:00:00Z",
          "depth": "full",
          "testingLevel": 2,
          "rows": [
            { "chapter": ".devbook/domain/orders/requirements.md#guest-pays", "kind": "requirement", "expected": ["seam", "integration", "e2e"], "linked": ["e2e"], "result": "passed", "proof": null, "flags": [] },
            { "chapter": ".devbook/domain/orders/requirements.md#coupon-expires", "kind": "requirement", "expected": ["seam"], "linked": ["seam"], "result": "failed", "proof": null, "flags": [ { "flag": "name drift", "severity": "warning" }, { "flag": "failed", "severity": "error" } ] },
            { "chapter": ".devbook/domain/orders/requirements.md#invoice-follows-payment", "kind": "requirement", "expected": ["integration"], "linked": [], "result": null, "proof": null, "flags": [ { "flag": "no test linked", "severity": "error" } ] },
            { "chapter": ".devbook/domain/orders/requirements.md#total-never-negative", "kind": "invariant", "expected": ["unit"], "linked": ["unit"], "result": "passed", "proof": "PROVEN", "flags": [] },
            { "chapter": ".devbook/arc42/10-quality.md#search-is-fast", "kind": "quality", "expected": ["count", "bench"], "linked": ["bench"], "result": "skipped", "proof": null, "flags": [ { "flag": "skipped", "severity": "error" } ] }
          ]
        }
        """;

    private readonly List<string> _temps = [];

    [Fact]
    public void A_trace_table_is_read_with_every_row_its_rung_and_its_flags()
    {
        var table = DevbookTraceTable.Parse(Trace)!;

        Assert.Equal("3f9c2e1", table.ShortCommit);
        Assert.Equal(2, table.TestingLevel);
        Assert.Equal(
            [DevbookProofRung.Passed, DevbookProofRung.Ran, DevbookProofRung.Unlinked, DevbookProofRung.Proven, DevbookProofRung.Linked],
            table.Rows.Select(row => row.Rung));
        Assert.True(table.Rows[1].Flags.Single(flag => flag.Flag == "failed").Blocks);
        Assert.False(table.Rows[1].Flags.Single(flag => flag.Flag == "name drift").Blocks);

        // A test only linked, with no result, stands on the first rung.
        Assert.Equal(DevbookProofRung.Linked, new DevbookTraceRow("a#b", "invariant", ["unit"], ["unit"], null, null, []).Rung);
        // A skipped test never ran.
        Assert.Equal(DevbookProofRung.Linked, new DevbookTraceRow("a#b", "invariant", ["unit"], ["unit"], "skipped", null, []).Rung);
        // A proof without a passing test does not climb past "ran".
        Assert.Equal(DevbookProofRung.Ran, new DevbookTraceRow("a#b", "invariant", ["unit"], ["unit"], "failed", "PROVEN", []).Rung);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{ "version": 2, "rows": [] }""")]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("[]")]
    public void Anything_but_a_version_1_table_reads_as_none(string json) =>
        Assert.Null(DevbookTraceTable.Parse(json));

    [Fact]
    public void Requirement_invariant_and_quality_rows_of_the_document_are_marked()
    {
        var rows = DevbookTraceTable.Parse(Trace)!.ForDocument(Document);

        Assert.Equal(["coupon-expires", "guest-pays", "invoice-follows-payment", "total-never-negative"], rows.Keys.Order(StringComparer.Ordinal));

        var quality = DevbookTraceTable.Parse(Trace)!.ForDocument(".arc42/10-quality.md");
        Assert.Equal("search-is-fast", Assert.Single(quality).Key);
        Assert.True(quality["search-is-fast"].IsQuality);

        // A chapter that only links a test is no claim.
        var linkedOnly = DevbookTraceTable.Parse(Trace.Replace("\"kind\": \"invariant\"", "\"kind\": \"context\"", StringComparison.Ordinal))!;
        Assert.DoesNotContain("total-never-negative", linkedOnly.ForDocument(Document).Keys);
    }

    [Fact]
    public void Each_traced_heading_carries_its_trace_flags_beside_the_mark_a_blocking_one_first()
    {
        using var context = new BunitContext();
        var view = Render(context, new FakeVerdicts(), DevbookTraceTable.Parse(Trace));

        var coupon = view.FindAll(".md-chapter-head")
            .Single(head => head.TextContent.Contains("Coupon expires", StringComparison.Ordinal));
        var flags = coupon.QuerySelectorAll("[data-testid='devbook-proof-flag']");

        Assert.Equal(["failed", "name drift"], flags.Select(flag => flag.TextContent.Trim()));
        Assert.Equal("true", flags[0].GetAttribute("data-blocks"));
        Assert.Contains("badge--proof-failed", flags[0].ClassName);
        Assert.Contains("badge--proof-skipped", flags[1].ClassName);

        var mark = coupon.QuerySelector("[data-testid='devbook-proof-mark']")!;
        Assert.True(mark.CompareDocumentPosition(flags[0]).HasFlag(AngleSharp.Dom.DocumentPositions.Following));

        var guest = view.FindAll(".md-chapter-head")
            .Single(head => head.TextContent.Contains("Guest pays", StringComparison.Ordinal));
        Assert.Empty(guest.QuerySelectorAll("[data-testid='devbook-proof-flag']"));
    }

    [Fact]
    public void Each_traced_heading_carries_its_mark_beside_the_sync_verdict_badge()
    {
        var verdicts = new FakeVerdicts(new DevbookSyncVerdict(
            "JSdotNet/Backlog", Document, "guest-pays", "aligned", "Checkout matches.",
            $"{Document}#guest-pays", "feature", "aligned", "none", null,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "run-1"));

        using var context = new BunitContext();
        var view = Render(context, verdicts, DevbookTraceTable.Parse(Trace));
        var heads = view.FindAll(".md-chapter-head");
        string? Rung(string title) =>
            heads.Single(head => head.TextContent.Contains(title, StringComparison.Ordinal))
                .QuerySelector("[data-testid='devbook-proof-mark']")?.GetAttribute("data-rung");

        // Beside the badge, after it.
        var guest = heads.Single(head => head.TextContent.Contains("Guest pays", StringComparison.Ordinal));
        var adornment = guest.QuerySelector(".md-chapter-head__adornment")!;
        var badge = adornment.QuerySelector("[data-testid='devbook-sync-chapter-verdict']")!;
        var mark = adornment.QuerySelector("[data-testid='devbook-proof-mark']")!;
        Assert.True(badge.CompareDocumentPosition(mark).HasFlag(AngleSharp.Dom.DocumentPositions.Following));
        Assert.Equal("linked · ran · passed · proven", mark.TextContent.Trim());
        Assert.Contains("badge--proof-passed", mark.ClassName);
        Assert.Equal(3, mark.QuerySelectorAll(".devbook-proof-mark__rung--reached").Length);

        Assert.Equal("ran", Rung("Coupon expires"));
        Assert.Equal("unlinked", Rung("Invoice follows payment"));
        Assert.Equal("proven", Rung("Total never negative"));
        Assert.Null(Rung("Not traced"));
    }

    [Fact]
    public void The_failing_flag_is_the_tooltip_and_leads_it()
    {
        using var context = new BunitContext();
        var view = Render(context, new FakeVerdicts(), DevbookTraceTable.Parse(Trace));

        var coupon = view.FindAll(".md-chapter-head")
            .Single(head => head.TextContent.Contains("Coupon expires", StringComparison.Ordinal))
            .QuerySelector("[data-testid='devbook-proof-mark']")!;
        var title = coupon.GetAttribute("title")!;

        Assert.Contains("badge--proof-failed", coupon.ClassName);
        Assert.StartsWith("failed (blocks), name drift.", title, StringComparison.Ordinal);
        Assert.Contains("result failed", title, StringComparison.Ordinal);
        Assert.Contains("3f9c2e1", title, StringComparison.Ordinal);

        var invoice = view.FindAll(".md-chapter-head")
            .Single(head => head.TextContent.Contains("Invoice follows payment", StringComparison.Ordinal))
            .QuerySelector("[data-testid='devbook-proof-mark']")!;
        Assert.StartsWith("no test linked (blocks).", invoice.GetAttribute("title"), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_trace_table_no_mark_is_drawn()
    {
        using var context = new BunitContext();
        var verdicts = new FakeVerdicts(new DevbookSyncVerdict(
            "JSdotNet/Backlog", Document, "guest-pays", "aligned", null,
            $"{Document}#guest-pays", "feature", "aligned", "none", null,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "run-1"));

        var view = Render(context, verdicts, trace: null);

        Assert.Empty(view.FindAll("[data-testid='devbook-proof-mark']"));
        Assert.Single(view.FindAll("[data-testid='devbook-sync-unit-verdict']"));
        Assert.Null(DevbookSyncAdornment.For(new FakeVerdicts(), new OneRepository(), "backlog", Document, trace: null));
        Assert.Null(DevbookSyncAdornment.For(null, new OneRepository(), "backlog", ".domain/other.md", DevbookTraceTable.Parse(Trace)));
    }

    [Fact]
    public async Task The_store_reads_the_latest_trace_table_off_the_evidence_source()
    {
        var root = TempDir();
        Write(root, "a1b2c3d/trace.json", Trace.Replace("2026-12-06T10:00:00Z", "2026-12-01T10:00:00Z", StringComparison.Ordinal).Replace("3f9c2e1aa0b", "a1b2c3d", StringComparison.Ordinal));
        Write(root, "3f9c2e1/trace.json", Trace);
        var source = new EvidenceSource(new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1e2e3e4", root,
            ["a1b2c3d/manifest.json", "a1b2c3d/trace.json", "3f9c2e1/trace.json", "3f9c2e1/journeys/x/run.json"]));
        var store = new DevbookTraceStore(source);

        var table = await store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal("3f9c2e1aa0b", table?.Commit);
        Assert.Equal(2, source.Fetched.Count);
        Assert.Same(table, store.Peek("backlog"));
        Assert.Equal(DevbookEvidence.DefaultRef, table?.EvidenceRef);
        // The chosen run's folder lists no manifest: none is fetched, none is read.
        Assert.Null(table?.Manifest);
    }

    [Fact]
    public async Task The_store_reads_the_manifest_beside_the_chosen_table()
    {
        var root = TempDir();
        Write(root, "3f9c2e1/trace.json", Trace);
        Write(root, "3f9c2e1/manifest.json", """
            {
              "version": 1, "branch": "main", "commit": "3f9c2e1aa0b", "ranAt": "2026-12-06T10:00:00Z", "depth": "full",
              "items": [
                { "claim": ".devbook/domain/orders/requirements.md#guest-pays", "kind": "test", "path": "tests/guest.trx", "outcome": "passed" },
                { "claim": ".devbook/arc42/10-quality.md#search-is-fast", "kind": "perf", "path": "perf/search.json", "outcome": "failed", "value": 412, "budget": 300, "unit": "ms" }
              ]
            }
            """);
        var source = new EvidenceSource(new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1", root,
            ["3f9c2e1/trace.json", "3f9c2e1/manifest.json"]));

        var table = await new DevbookTraceStore(source).LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal(2, table?.Manifest?.Items.Count);
        Assert.Contains(source.Fetched, file => file.EndsWith("manifest.json", StringComparison.Ordinal));
        var perf = Assert.Single(table!.Manifest!.ForChapter(".devbook/arc42/10-quality.md#search-is-fast"));
        Assert.Equal((412d, 300d, "ms"), (perf.Value, perf.Budget, perf.Unit));
    }

    [Fact]
    public async Task Another_branchs_table_is_never_the_default_branchs()
    {
        var root = TempDir();
        Write(root, "3f9c2e1/trace.json", Trace);
        Write(root, "7b7b7b7/trace.json", Trace.Replace("\"main\"", "\"feature-y\"", StringComparison.Ordinal).Replace("2026-12-06", "2026-12-08", StringComparison.Ordinal).Replace("3f9c2e1aa0b", "7b7b7b7", StringComparison.Ordinal));
        var source = new EvidenceSource(new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1", root,
            ["3f9c2e1/trace.json", "7b7b7b7/trace.json"]));

        var table = await new DevbookTraceStore(source).LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal("3f9c2e1aa0b", table?.Commit);
    }

    [Fact]
    public async Task A_repository_without_evidence_or_without_a_table_has_none()
    {
        Assert.Null(await new DevbookTraceStore(new EvidenceSource(null)).LoadAsync("backlog", TestContext.Current.CancellationToken));

        var source = new EvidenceSource(new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1", TempDir(), ["3f9c2e1/manifest.json"]));
        Assert.Null(await new DevbookTraceStore(source).LoadAsync("backlog", TestContext.Current.CancellationToken));
        Assert.Empty(source.Fetched);
    }

    [Fact]
    public async Task A_peek_starts_a_read_and_announces_the_table_when_it_arrives()
    {
        var root = TempDir();
        Write(root, "3f9c2e1/trace.json", Trace);
        var store = new DevbookTraceStore(new EvidenceSource(new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1", root, ["3f9c2e1/trace.json"])));
        var arrived = new TaskCompletionSource();
        store.Changed += () => arrived.TrySetResult();

        Assert.Null(store.Peek("backlog"));
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("3f9c2e1aa0b", store.Peek("backlog")?.Commit);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private string TempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "devbook-trace-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        _temps.Add(path);
        return path;
    }

    private static void Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static IRenderedComponent<FileView> Render(BunitContext context, IDevbookSyncVerdicts verdicts, DevbookTraceTable? trace) =>
        context.Render<FileView>(parameters => parameters
            .Add(v => v.Name, "requirements.md")
            .Add(v => v.Body, Body)
            .Add(v => v.AllowChapterCopy, true)
            .Add(v => v.DevbookDocumentPath, Document)
            .Add(v => v.ChapterAdornment, DevbookSyncAdornment.For(verdicts, new OneRepository(), "backlog", Document, trace))
            .Add(v => v.TestId, "file"));

    private sealed class FakeVerdicts(params DevbookSyncVerdict[] verdicts) : IDevbookSyncVerdicts
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<DevbookSyncVerdict> For(string repository, string chapterPath, IReadOnlyList<DevbookFolderSetting>? folders = null) =>
            [.. verdicts.Where(verdict => string.Equals(verdict.ChapterPath, DevbookChapterKey.Canonical(chapterPath, folders), StringComparison.OrdinalIgnoreCase))];

        public IReadOnlyList<DevbookSyncVerdict> ForRepository(string repository) => verdicts;

        public Task RecordAsync(IReadOnlyList<DevbookSyncVerdict> recorded, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    // Differs from StubFolderSource: resolves every alias to JSdotNet/Backlog.
    private class OneRepository : IDevbookFolderSource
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

    // Differs from StubFolderSource: answers an evidence source and records what it fetched.
    private sealed class EvidenceSource(DevbookEvidence? evidence) : OneRepository, IDevbookFolderSource
    {
        public List<string> Fetched { get; } = [];

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(evidence);

        public Task PrepareEvidenceFilesAsync(DevbookEvidence prepared, IReadOnlyCollection<string> fullPaths, CancellationToken cancellationToken = default)
        {
            Fetched.AddRange(fullPaths);
            return Task.CompletedTask;
        }
    }
}
