using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The architecture surface's navigation marks remarks as the Devbook menu does: a
/// chapter or record line with open remarks carries the open count, one whose remarks are
/// all resolved the quiet ring; a chapter that holds a list — 05, 09, 11 — carries what
/// is folded under it, and a fold standing in for a missing chapter carries its list's.
/// </summary>
public sealed class Arc42SurfaceNavigationRemarkTests
{
    private static readonly Arc42SurfaceChapter Introduction = new(".arc42/01-introduction-and-goals.md", "01", "Introduction and goals", 0);
    private static readonly Arc42SurfaceChapter BuildingBlockView = new(".arc42/05-building-block-view.md", "05", "Building block view", 0);
    private static readonly Arc42SurfaceChapter Sync = new(".arc42/building-blocks/sync.md", null, "Building Block: Sync", 0) { BuildingBlock = true };
    private static readonly Arc42SurfaceChapter Decisions = new(".arc42/09-architecture-decisions.md", "09", "Architecture decisions", 0);
    private static readonly Arc42SurfaceRecord Blazor = new(".arc42/adr/0001-use-blazor.md", "0001", "Use Blazor", false, false, null);
    private static readonly Arc42SurfaceRecord Cosmos = new(".arc42/adr/0002-use-cosmos.md", "0002", "Use Cosmos", false, false, null);
    private static readonly Arc42SurfaceRecord Cache = new(".arc42/tdr/0001-cache.md", "0001", "Cache", false, false, null);

    [Fact]
    public void A_chapter_with_open_remarks_carries_the_count_and_one_with_resolved_remarks_the_ring()
    {
        using var context = new BunitContext();

        var navigation = Render(context, new()
        {
            [Introduction.Path] = new(2, 1),
            [Sync.Path] = new(0, 1)
        });

        Assert.Equal(("open", ", 2 open remarks"), MarkOf(Line(navigation, "Introduction and goals")));
        Assert.Equal(("resolved", ", remarks resolved"), MarkOf(Line(navigation, "Sync")));
        Assert.Null(MarkOf(Line(navigation, "Architecture decisions")));
    }

    [Fact]
    public void A_chapter_holding_a_list_carries_the_remarks_folded_under_it()
    {
        using var context = new BunitContext();

        var navigation = Render(context, new()
        {
            [Decisions.Path] = new(1, 0),
            [Blazor.Path] = new(1, 0),
            [Cosmos.Path] = new(2, 0),
            [Sync.Path] = new(0, 1)
        });

        Assert.Equal(("open", ", 4 open remarks"), MarkOf(Line(navigation, "Architecture decisions")));
        Assert.Equal(("resolved", ", remarks resolved"), MarkOf(Line(navigation, "Building block view")));
    }

    [Fact]
    public void A_record_line_carries_its_own_remarks()
    {
        using var context = new BunitContext();

        var navigation = Render(context, new() { [Cosmos.Path] = new(1, 0) });

        var records = navigation.FindAll("[data-testid='arc42-surface-record']");
        Assert.Equal(("open", ", 1 open remark"), MarkOf(records.Single(line => line.TextContent.Contains("Use Cosmos", StringComparison.Ordinal))));
        Assert.Null(MarkOf(records.Single(line => line.TextContent.Contains("Use Blazor", StringComparison.Ordinal))));
    }

    [Fact]
    public void A_fold_standing_in_for_a_missing_chapter_says_its_lists_remarks()
    {
        using var context = new BunitContext();

        // No chapter 11 in the folder: its debt fold takes its place.
        var navigation = Render(context, new() { [Cache.Path] = new(1, 0) });

        var fold = navigation.Find("[data-testid='arc42-surface-debt']");
        Assert.EndsWith(", 1 open remark", fold.GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.NotNull(fold.QuerySelector("[data-testid='devbook-remark-mark']"));
    }

    private static IRenderedComponent<Arc42SurfaceNavigation> Render(BunitContext context, Dictionary<string, DevbookRemarkTally> remarks) =>
        context.Render<Arc42SurfaceNavigation>(parameters => parameters
            .Add(navigation => navigation.Chapters, [Introduction, BuildingBlockView, Sync, Decisions])
            .Add(navigation => navigation.Decisions, [Blazor, Cosmos])
            .Add(navigation => navigation.Debt, [Cache])
            .Add(navigation => navigation.RemarksOf, path => remarks.TryGetValue(path, out var tally) ? tally : DevbookRemarkTally.None));

    private static AngleSharp.Dom.IElement Line(IRenderedComponent<Arc42SurfaceNavigation> navigation, string label) =>
        navigation.FindAll("[data-testid='arc42-surface-chapter']")
            .Single(line => string.Equals(line.QuerySelector(".arc42-surface-nav__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    private static (string? State, string Spoken)? MarkOf(AngleSharp.Dom.IElement line) =>
        line.QuerySelector("[data-testid='devbook-remark-mark']") is { } mark
            ? (mark.GetAttribute("data-state"), mark.QuerySelector(".sr-only")!.TextContent)
            : null;
}
