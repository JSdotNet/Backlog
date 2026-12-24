using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// A finished run's screenshots read from the evidence manifest its stage names, on the
/// repository's evidence ref, instead of from the worktree the run left behind.
/// </summary>
public sealed class DeliveryRunEvidenceFramesTests : IDisposable
{
    private const string Commit = "abc1234def5678abc1234def5678abc1234def56";
    private const string Shot = ".qa-workspace/evidence/claude-guest-checkout/03-paid.png";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "run-evidence-" + Guid.NewGuid().ToString("N"));

    public DeliveryRunEvidenceFramesTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        if (Directory.Exists(BranchRoot(string.Empty))) Directory.Delete(BranchRoot(string.Empty), recursive: true);
    }

    [Fact]
    public async Task A_stage_naming_a_published_manifest_draws_its_screenshots_from_the_evidence_ref()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence());

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal("evidence/main", frames.Ref);
        Assert.Equal("abc1234", frames.ShortCommit);
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), frames.Images[Shot]);
        Assert.Equal("JSdotNet/Backlog", folders.AskedFor);

        // The manifest first, then the picture: nothing is read from the worktree.
        Assert.Equal(
            [Path.Combine(_root, "abc1234", "manifest.json"), Path.Combine(_root, "abc1234", "capture", "03-paid.png")],
            folders.Fetched);
    }

    [Fact]
    public async Task A_github_address_pinned_to_the_evidence_commit_names_the_repository_too()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence());
        var run = Run(Shot) with { Repository = null };
        run = run with
        {
            Stages = [run.Stages[0] with { Links = [new DeliveryStageLink("Evidence", $"https://github.com/JSdotNet/Backlog/blob/{Commit}/abc1234/manifest.json", null)] }]
        };

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(run, 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("JSdotNet/Backlog", folders.AskedFor);
        Assert.True(frames!.Images.ContainsKey(Shot));
    }

    [Fact]
    public async Task An_item_s_source_names_its_screenshot_before_any_file_name_does()
    {
        Publish("abc1234/manifest.json", Manifest(
            ("journeys/a/03-paid.png", ".devbook/scenarios/a/03-paid.png"),
            ("capture/03-paid.png", Shot)));
        Publish("abc1234/journeys/a/03-paid.png", [1]);
        Publish("abc1234/capture/03-paid.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), frames!.Images[Shot]);
    }

    [Fact]
    public async Task Two_items_of_one_file_name_and_no_source_match_neither()
    {
        Publish("abc1234/manifest.json", Manifest(("journeys/a/03-paid.png", null), ("capture/03-paid.png", null)));
        Publish("abc1234/journeys/a/03-paid.png", Png);
        Publish("abc1234/capture/03-paid.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(frames!.Images);
    }

    [Fact]
    public async Task An_item_outside_the_evidence_is_not_drawn()
    {
        Publish("abc1234/manifest.json", Manifest(("../../outside/03-paid.png", null)));

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(frames!.Images);
    }

    [Fact]
    public async Task A_stage_naming_no_manifest_never_asks_for_the_evidence()
    {
        var folders = new EvidenceFolders(Evidence());

        Assert.Null(await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot), 0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(folders.AskedFor);
    }

    [Fact]
    public async Task A_manifest_on_another_ref_or_missing_from_the_ref_resolves_nothing()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        var sut = new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence()));

        Assert.Null(await sut.FramesAsync(Run(Shot, "evidence/staging:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await sut.FramesAsync(Run(Shot, "evidence/main:fff0000/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_repository_without_an_evidence_ref_or_a_host_without_devbook_resolves_nothing()
    {
        Assert.Null(await new DeliveryRunEvidenceFrames(new EvidenceFolders(null)).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(null).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken));
    }

    // --- A feature branch's stage, published to its own evidence ref --------------------

    private const string BranchCommit = "fedcba9def5678abc1234def5678abc1234def56";

    [Theory]
    [InlineData("evidence/claude-guest-checkout:abc1234/manifest.json", null)]
    [InlineData("evidence/claude-guest-checkout:abc1234/manifest.json", "claude/guest-checkout")]
    [InlineData("evidence/claude-guest-checkout:abc1234/manifest.json", "HEAD")]
    [InlineData("evidence/claude-guest-checkout:abc1234/manifest.json", "main")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/evidence/claude-guest-checkout/abc1234/manifest.json", "main")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/evidence/claude-guest-checkout/abc1234/manifest.json", null)]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/0123456789abcdef0123456789abcdef01234567/abc1234/manifest.json", "claude/guest-checkout")]
    [InlineData("https://github.com/JSdotNet/Backlog/raw/abc1234/manifest.json", "claude/guest-checkout")]
    public async Task A_stage_published_to_its_branch_s_evidence_ref_draws_its_screenshots_from_there(string reference, string? branch)
    {
        PublishOnBranch();
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) with { Commit = BranchCommit } } };

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, reference), 0, branch, TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal((BranchRef, BranchCommit), (frames.Ref, frames.Commit));
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), frames.Images[Shot]);
    }

    [Fact]
    public async Task A_branch_s_evidence_is_drawn_while_the_configured_ref_was_never_published()
    {
        PublishOnBranch();
        var folders = new EvidenceFolders(null) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, $"{BranchRef}:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(BranchRef, frames?.Ref);
    }

    [Fact]
    public async Task The_configured_ref_is_read_before_the_run_s_branch()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        PublishOnBranch();
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(
            Run(Shot, $"https://github.com/JSdotNet/Backlog/blob/{Commit}/abc1234/manifest.json"), 0, "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.Equal("evidence/main", frames?.Ref);
        Assert.Empty(folders.BranchesAsked);
    }

    [Fact]
    public async Task A_stage_s_manifest_naming_another_branch_than_the_run_s_is_not_read()
    {
        // claude/guest-checkout and claude-guest/checkout share a slug, so an evidence ref.
        PublishOnBranch();
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        Assert.Null(await new DeliveryRunEvidenceFrames(folders).FramesAsync(
            Run(Shot, $"https://github.com/JSdotNet/Backlog/blob/{BranchCommit}/abc1234/manifest.json"), 0, "claude-guest/checkout", TestContext.Current.CancellationToken));
        Assert.Equal(("JSdotNet/Backlog", BranchRef), Assert.Single(folders.BranchesAsked));
    }

    /// <summary>A branch tip that is also a commit of main has a run folder on both refs.</summary>
    [Theory]
    [InlineData(BranchCommit, "claude/guest-checkout", true, "evidence/claude-guest-checkout")]
    [InlineData(BranchCommit, "claude/guest-checkout", false, "evidence/main")]
    [InlineData(BranchCommit, "main", true, "evidence/main")]
    [InlineData(BranchCommit, null, true, "evidence/main")]
    [InlineData(Commit, "claude/guest-checkout", true, "evidence/main")]
    public async Task A_run_folder_on_both_refs_is_read_from_the_one_its_branch_published(string commit, string? branch, bool branchPublished, string expected)
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)).Replace("claude/guest-checkout", "main", StringComparison.Ordinal));
        PublishOnBranch();
        var folders = new EvidenceFolders(Evidence());
        if (branchPublished) folders.Branches[BranchRef] = EvidenceOn(BranchRef);

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(
            Run(Shot, $"https://github.com/JSdotNet/Backlog/blob/{commit}/abc1234/manifest.json"), 0, branch, TestContext.Current.CancellationToken);

        Assert.Equal(expected, frames?.Ref);
    }

    [Fact]
    public async Task A_manifest_whose_branch_is_not_published_to_the_named_ref_is_not_read()
    {
        const string other = "evidence/claude-other";
        PublishOn(other, "abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        PublishOn(other, "abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence()) { Branches = { [other] = EvidenceOn(other) } };

        Assert.Null(await new DeliveryRunEvidenceFrames(folders).FramesAsync(
            Run(Shot, $"{other}:abc1234/manifest.json"), 0, "claude/other", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_permalink_to_an_earlier_commit_of_the_configured_ref_draws_the_run_it_still_holds()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("abc1234/capture/03-paid.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(
            Run(Shot, $"https://github.com/JSdotNet/Backlog/blob/{BranchCommit}/abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(("evidence/main", Commit), (frames?.Ref, frames?.Commit));
        Assert.True(frames!.Images.ContainsKey(Shot));
    }

    [Theory]
    [InlineData("release/1:abc1234/manifest.json", "claude/guest-checkout")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/main/docs/manifest.json", "claude/guest-checkout")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/evidence/../abc1234/manifest.json", "claude/guest-checkout")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/0123456789abcdef0123456789abcdef01234567/abc1234/manifest.json", null)]
    public async Task A_reference_that_names_no_evidence_ref_fetches_none(string reference, string? branch)
    {
        PublishOnBranch();
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        Assert.Null(await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, reference), 0, branch, TestContext.Current.CancellationToken));
        Assert.Empty(folders.BranchesAsked);
    }

    [Fact]
    public async Task An_item_outside_the_branch_s_evidence_is_not_drawn()
    {
        PublishOn(BranchRef, "abc1234/manifest.json", Manifest(("../../outside/03-paid.png", null)));
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, $"{BranchRef}:abc1234/manifest.json"), 0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(frames!.Images);
    }

    private void PublishOnBranch()
    {
        PublishOn(BranchRef, "abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        PublishOn(BranchRef, "abc1234/capture/03-paid.png", Png);
    }

    [Theory]
    [InlineData("evidence/main:abc1234/manifest.json", null, "evidence/main/abc1234/manifest.json")]
    [InlineData("https://github.com/JSdotNet/Backlog/blob/evidence/main/abc1234/manifest.json", "JSdotNet/Backlog", "evidence/main/abc1234/manifest.json")]
    [InlineData("https://github.com/JSdotNet/Backlog/raw/abc1234/manifest.json?plain=1", "JSdotNet/Backlog", "abc1234/manifest.json")]
    public void A_manifest_is_named_by_ref_and_path_or_by_its_github_address(string text, string? repository, string location)
    {
        Assert.Equal(new DeliveryEvidenceManifestRef(repository, location), DeliveryEvidenceManifestRef.Parse(text));
    }

    [Theory]
    [InlineData(@"C:\worktrees\x\manifest.json")]
    [InlineData("C:/worktrees/x/manifest.json")]
    [InlineData(".qa-workspace/evidence/x/manifest.json")]
    [InlineData("evidence/main:abc1234/not-a-manifest.json")]
    [InlineData("https://github.com/JSdotNet/Backlog/pull/12")]
    [InlineData("https://raw.githubusercontent.com/JSdotNet/Backlog/evidence/main/abc1234/manifest.json")]
    [InlineData("https://github.example.com/JSdotNet/Backlog/blob/evidence/main/abc1234/manifest.json")]
    [InlineData("")]
    public void A_worktree_path_or_any_other_text_is_no_manifest_reference(string text)
    {
        Assert.Null(DeliveryEvidenceManifestRef.Parse(text));
    }

    // --- A branch's published runs, for a pull request's row ---------------------------

    private const string BranchRef = "evidence/claude-guest-checkout";

    [Fact]
    public async Task A_branch_s_evidence_is_read_from_its_own_evidence_ref_from_the_index_alone()
    {
        PublishOn(BranchRef, "abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        PublishOn(BranchRef, "abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var found = await new DeliveryRunEvidenceFrames(folders).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal(BranchRef, found.Ref);
        Assert.Equal(["abc1234/manifest.json"], found.Manifests);
        Assert.Equal(("JSdotNet/Backlog", BranchRef), Assert.Single(folders.BranchesAsked));
        Assert.Null(folders.AskedFor);
        Assert.Empty(folders.Fetched);
    }

    [Fact]
    public async Task A_branch_folder_on_the_configured_evidence_ref_is_no_branch_s_evidence()
    {
        Publish("branches/claude-guest-checkout/abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("branches/claude-guest-checkout/abc1234/capture/03-paid.png", Png);
        var sut = new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence()));

        Assert.Null(await sut.BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
        Assert.Null(await sut.BranchFramesAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_branch_with_no_published_manifest_has_no_evidence()
    {
        PublishOn(BranchRef, "abc1234/capture/03-paid.png", Png);
        PublishOn(BranchRef, "nested/abc1234/manifest.json", Manifest());
        var sut = new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } });

        Assert.Null(await sut.BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
        Assert.Null(await sut.BranchEvidenceAsync("JSdotNet/Backlog", "claude/other", TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(new EvidenceFolders(null)).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(null).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("claude/guest-checkout", "evidence/claude-guest-checkout")]
    [InlineData("Feature/Guest_Checkout", "evidence/feature-guest-checkout")]
    [InlineData("Feature/Guest_Checkout", "evidence/Feature-Guest_Checkout")]
    public async Task A_branch_s_evidence_ref_is_found_by_either_slug(string branch, string evidenceRef)
    {
        PublishOn(evidenceRef, "abc1234/manifest.json", Manifest());
        var folders = new EvidenceFolders(Evidence()) { Branches = { [evidenceRef] = EvidenceOn(evidenceRef) } };

        var found = await new DeliveryRunEvidenceFrames(folders).BranchEvidenceAsync("JSdotNet/Backlog", branch, TestContext.Current.CancellationToken);

        Assert.Equal(evidenceRef, found?.Ref);
    }

    /// <summary>requirements.md#requirement-a-branchs-evidence-is-found-by-either-slug:
    /// the adapter over a published evidence folder, the row's chip being drawn for any
    /// evidence it finds (<c>PullRequestsPaneTests.A_branch_with_published_evidence_wears_the_chip_and_its_detail_draws_the_frames</c>).</summary>
    [Fact]
    public async Task A_branch_with_an_underscore()
    {
        // Given: backlog holds evidence/claude-guest_checkout and no evidence/claude-guest-checkout.
        const string underscored = "evidence/claude-guest_checkout";
        PublishOn(underscored, "abc1234/manifest.json", Manifest());
        var folders = new EvidenceFolders(Evidence()) { Branches = { [underscored] = EvidenceOn(underscored) } };

        // When
        var found = await new DeliveryRunEvidenceFrames(folders).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest_checkout", TestContext.Current.CancellationToken);

        // Then
        Assert.NotNull(found);
        Assert.Equal(underscored, found.Ref);
        Assert.Equal(["abc1234/manifest.json"], found.Manifests);
        Assert.Equal(
            [("JSdotNet/Backlog", "evidence/claude-guest-checkout"), ("JSdotNet/Backlog", underscored)],
            folders.BranchesAsked);
    }

    [Theory]
    [InlineData("claude/guest-checkout", new[] { "evidence/claude-guest-checkout" })]
    [InlineData("Feature/Guest_Checkout", new[] { "evidence/feature-guest-checkout", "evidence/Feature-Guest_Checkout" })]
    [InlineData("feature/guest_checkout", new[] { "evidence/feature-guest-checkout", "evidence/feature-guest_checkout" })]
    [InlineData("///", new string[0])]
    [InlineData("Claude/Guest-Checkout", new[] { "evidence/claude-guest-checkout" })]
    public void A_branch_s_evidence_refs_are_its_slugs_canonical_first(string branch, string[] refs) =>
        Assert.Equal(refs, DeliveryRunEvidenceFrames.BranchEvidenceRefs(branch));

    [Fact]
    public async Task A_branch_s_frames_come_from_its_latest_run_failures_first()
    {
        PublishOn(BranchRef, "aaa1111/manifest.json", Manifest("2026-12-01T10:00:00Z", ("capture/old.png", null, "passed")));
        PublishOn(BranchRef, "aaa1111/capture/old.png", Png);
        PublishOn(BranchRef, "bbb2222/manifest.json", Manifest(
            "2026-12-02T10:00:00Z",
            ("capture/01-cart.png", "before", "passed"),
            ("tests/red.trx", null, "failed"),
            ("capture/02-fail.png", null, "failed")));
        PublishOn(BranchRef, "bbb2222/capture/01-cart.png", Png);
        PublishOn(BranchRef, "bbb2222/capture/02-fail.png", Png);
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).BranchFramesAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal(BranchRef, frames.Ref);
        Assert.Equal("bbb2222/manifest.json", frames.Manifest);
        Assert.Equal(["capture/02-fail.png", "capture/01-cart.png"], frames.Frames.Select(frame => frame.Path));
        Assert.True(frames.Frames[0].Failed);
        Assert.Equal("before", frames.Frames[1].Role);
        Assert.Equal("ordering.checkout.guest-pays", frames.Frames[1].Claim);
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), frames.Frames[1].Image);
        Assert.DoesNotContain(folders.Fetched, file => file.EndsWith("old.png", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_manifest_naming_another_branch_is_not_this_branch_s()
    {
        // claude/guest-checkout and claude-guest/checkout share a slug, so an evidence ref.
        PublishOn(BranchRef, "abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        PublishOn(BranchRef, "abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).BranchFramesAsync("JSdotNet/Backlog", "claude-guest/checkout", TestContext.Current.CancellationToken);

        Assert.Null(frames);
    }

    [Fact]
    public async Task A_branch_s_frames_stop_at_six_and_skip_what_lies_outside_the_evidence()
    {
        var items = Enumerable.Range(1, 8).Select(n => ($"capture/{n:00}.png", (string?)null, (string?)"passed")).Append(("../../../outside.png", null, "failed")).ToArray();
        PublishOn(BranchRef, "abc1234/manifest.json", Manifest(null, items));
        foreach (var n in Enumerable.Range(1, 8)) PublishOn(BranchRef, $"abc1234/capture/{n:00}.png", Png);
        var folders = new EvidenceFolders(Evidence()) { Branches = { [BranchRef] = EvidenceOn(BranchRef) } };

        var frames = await new DeliveryRunEvidenceFrames(folders).BranchFramesAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal(DeliveryBranchFrames.MaxFrames, frames.Frames.Count);
        Assert.Equal("capture/01.png", frames.Frames[0].Path);
    }

    private static string Manifest(string? ranAt, params (string Path, string? Role, string? Outcome)[] items) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            version = 1,
            branch = "claude/guest-checkout",
            commit = "3f9c2e1",
            ranAt,
            items = items.Select(item => new { claim = "ordering.checkout.guest-pays", kind = "screenshot", path = item.Path, role = item.Role, outcome = item.Outcome })
        });

    private void Publish(string relative, string text) => Publish(relative, System.Text.Encoding.UTF8.GetBytes(text));

    private void Publish(string relative, byte[] bytes)
    {
        var full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    private DevbookEvidence Evidence() =>
        new("backlog", DevbookEvidence.DefaultRef, Commit, _root,
        [
            .. Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(_root, file).Replace(Path.DirectorySeparatorChar, '/'))
        ]);

    /// <summary>Where a branch's evidence ref lands on disk: its own snapshot, beside the
    /// configured ref's, never inside it.</summary>
    private string BranchRoot(string evidenceRef) =>
        Path.Combine(Path.GetDirectoryName(_root)!, Path.GetFileName(_root) + "-refs", evidenceRef.Replace('/', '_'));

    private void PublishOn(string evidenceRef, string relative, string text) => PublishOn(evidenceRef, relative, System.Text.Encoding.UTF8.GetBytes(text));

    private void PublishOn(string evidenceRef, string relative, byte[] bytes)
    {
        var full = Path.Combine(BranchRoot(evidenceRef), relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    private DevbookEvidence EvidenceOn(string evidenceRef)
    {
        var root = BranchRoot(evidenceRef);
        return new("backlog", evidenceRef, Commit, root,
        [
            .. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'))
        ]);
    }

    private static string Manifest(params (string Path, string? Source)[] items) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            version = 1,
            branch = "claude/guest-checkout",
            commit = "3f9c2e1",
            items = items.Select(item => new { claim = "ordering.checkout.guest-pays", kind = "screenshot", path = item.Path, source = item.Source })
        });

    private static DeliveryRun Run(params string[] evidence) =>
        new(
            Id: "run-1",
            Dashboard: "backlog",
            Worktree: "guest-checkout-1a2b3c4d",
            WorktreeName: "guest-checkout",
            EnvironmentId: "env",
            Environment: "Desk",
            SkillId: "flow-code",
            Title: "Guest checkout",
            Status: "done",
            ChangeKind: null,
            References: [],
            StartedAt: null,
            UpdatedAt: DateTimeOffset.UnixEpoch,
            Stages: [new DeliveryRunStage("Verify", "done", 1000, 1) { Scenarios = [new DeliveryScenario("Guest pays", "pass", null, evidence)] }],
            TokenUsage: null,
            Context: null,
            InsightsByCategory: [],
            InsightsByServer: [])
        {
            Repository = "JSdotNet/Backlog"
        };

    /// <summary>A folder source with one evidence source, already on disk, that records
    /// what was asked of it.</summary>
    // Differs from StubFolderSource: it answers an evidence source and records which repository and files were asked for; it resolves no folder.
    private sealed class EvidenceFolders(DevbookEvidence? evidence) : IDevbookFolderSource
    {
        public string? AskedFor { get; private set; }

        public List<string> Fetched { get; } = [];

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void NotifyContentChanged()
        {
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => [];

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            DevbookFolderLocation.Unavailable(key, "Not configured.");

        /// <summary>The branch evidence refs it holds, by ref.</summary>
        public Dictionary<string, DevbookEvidence> Branches { get; } = new(StringComparer.Ordinal);

        /// <summary>Every branch evidence ref asked for, with its repository, in order.</summary>
        public List<(string?, string)> BranchesAsked { get; } = [];

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
        {
            AskedFor = repositoryAlias;
            return Task.FromResult(evidence);
        }

        public Task<DevbookEvidence?> PrepareBranchEvidenceAsync(string? repositoryAlias, string evidenceRef, CancellationToken cancellationToken = default)
        {
            BranchesAsked.Add((repositoryAlias, evidenceRef));
            return Task.FromResult(Branches.GetValueOrDefault(evidenceRef));
        }

        public Task PrepareEvidenceFilesAsync(DevbookEvidence evidence, IReadOnlyCollection<string> fullPaths, CancellationToken cancellationToken = default)
        {
            Fetched.AddRange(fullPaths);
            return Task.CompletedTask;
        }
    }
}
