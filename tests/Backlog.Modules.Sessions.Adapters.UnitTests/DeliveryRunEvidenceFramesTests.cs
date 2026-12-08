using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Adapters;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Sessions.Adapters.UnitTests;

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
    }

    [Fact]
    public async Task A_stage_naming_a_published_manifest_draws_its_screenshots_from_the_evidence_ref()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("abc1234/capture/03-paid.png", Png);
        var folders = new EvidenceFolders(Evidence());

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken);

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

        var frames = await new DeliveryRunEvidenceFrames(folders).FramesAsync(run, 0, TestContext.Current.CancellationToken);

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

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken);

        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), frames!.Images[Shot]);
    }

    [Fact]
    public async Task Two_items_of_one_file_name_and_no_source_match_neither()
    {
        Publish("abc1234/manifest.json", Manifest(("journeys/a/03-paid.png", null), ("capture/03-paid.png", null)));
        Publish("abc1234/journeys/a/03-paid.png", Png);
        Publish("abc1234/capture/03-paid.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken);

        Assert.Empty(frames!.Images);
    }

    [Fact]
    public async Task An_item_outside_the_evidence_is_not_drawn()
    {
        Publish("abc1234/manifest.json", Manifest(("../../outside/03-paid.png", null)));

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken);

        Assert.Empty(frames!.Images);
    }

    [Fact]
    public async Task A_stage_naming_no_manifest_never_asks_for_the_evidence()
    {
        var folders = new EvidenceFolders(Evidence());

        Assert.Null(await new DeliveryRunEvidenceFrames(folders).FramesAsync(Run(Shot), 0, TestContext.Current.CancellationToken));
        Assert.Null(folders.AskedFor);
    }

    [Fact]
    public async Task A_manifest_on_another_ref_or_missing_from_the_ref_resolves_nothing()
    {
        Publish("abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        var sut = new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence()));

        Assert.Null(await sut.FramesAsync(Run(Shot, "evidence/staging:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken));
        Assert.Null(await sut.FramesAsync(Run(Shot, "evidence/main:fff0000/manifest.json"), 0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_repository_without_an_evidence_ref_or_a_host_without_devbook_resolves_nothing()
    {
        Assert.Null(await new DeliveryRunEvidenceFrames(new EvidenceFolders(null)).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(null).FramesAsync(Run(Shot, "evidence/main:abc1234/manifest.json"), 0, TestContext.Current.CancellationToken));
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

    [Fact]
    public async Task A_branch_with_a_published_manifest_is_found_from_the_index_alone()
    {
        Publish("branches/claude-guest-checkout/abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("branches/claude-other/def5678/manifest.json", Manifest());
        var folders = new EvidenceFolders(Evidence());

        var found = await new DeliveryRunEvidenceFrames(folders).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal(["branches/claude-guest-checkout/abc1234/manifest.json"], found.Manifests);
        Assert.Equal("JSdotNet/Backlog", folders.AskedFor);
        Assert.Empty(folders.Fetched);
    }

    [Fact]
    public async Task A_branch_with_no_published_manifest_has_no_evidence()
    {
        Publish("main/abc1234/manifest.json", Manifest());
        Publish("branches/claude-guest-checkout/abc1234/capture/03-paid.png", Png);
        var sut = new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence()));

        Assert.Null(await sut.BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
        Assert.Null(await sut.BranchEvidenceAsync("JSdotNet/Backlog", "main", TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(new EvidenceFolders(null)).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
        Assert.Null(await new DeliveryRunEvidenceFrames(null).BranchEvidenceAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_branch_s_frames_come_from_its_latest_run_failures_first()
    {
        Publish("branches/claude-guest-checkout/aaa1111/manifest.json", Manifest("2026-12-01T10:00:00Z", ("capture/old.png", null, "passed")));
        Publish("branches/claude-guest-checkout/aaa1111/capture/old.png", Png);
        Publish("branches/claude-guest-checkout/bbb2222/manifest.json", Manifest(
            "2026-12-02T10:00:00Z",
            ("capture/01-cart.png", "before", "passed"),
            ("tests/red.trx", null, "failed"),
            ("capture/02-fail.png", null, "failed")));
        Publish("branches/claude-guest-checkout/bbb2222/capture/01-cart.png", Png);
        Publish("branches/claude-guest-checkout/bbb2222/capture/02-fail.png", Png);
        var folders = new EvidenceFolders(Evidence());

        var frames = await new DeliveryRunEvidenceFrames(folders).BranchFramesAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal("branches/claude-guest-checkout/bbb2222/manifest.json", frames.Manifest);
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
        // claude/guest-checkout and claude-guest/checkout share a folder name.
        Publish("branches/claude-guest-checkout/abc1234/manifest.json", Manifest(("capture/03-paid.png", null)));
        Publish("branches/claude-guest-checkout/abc1234/capture/03-paid.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).BranchFramesAsync("JSdotNet/Backlog", "claude-guest/checkout", TestContext.Current.CancellationToken);

        Assert.Null(frames);
    }

    [Fact]
    public async Task A_branch_s_frames_stop_at_six_and_skip_what_lies_outside_the_evidence()
    {
        var items = Enumerable.Range(1, 8).Select(n => ($"capture/{n:00}.png", (string?)null, (string?)"passed")).Append(("../../../outside.png", null, "failed")).ToArray();
        Publish("branches/claude-guest-checkout/abc1234/manifest.json", Manifest(null, items));
        foreach (var n in Enumerable.Range(1, 8)) Publish($"branches/claude-guest-checkout/abc1234/capture/{n:00}.png", Png);

        var frames = await new DeliveryRunEvidenceFrames(new EvidenceFolders(Evidence())).BranchFramesAsync("JSdotNet/Backlog", "claude/guest-checkout", TestContext.Current.CancellationToken);

        Assert.NotNull(frames);
        Assert.Equal(DeliveryBranchFrames.MaxFrames, frames.Frames.Count);
        Assert.Equal("capture/01.png", frames.Frames[0].Path);
    }

    [Theory]
    [InlineData("claude/guest-checkout", "claude-guest-checkout")]
    [InlineData("Feature/Guest_Checkout", "Feature-Guest_Checkout")]
    [InlineData("feature/guest_checkout", "feature-guest-checkout")]
    public void A_branch_matches_the_folder_its_slug_names(string branch, string folder) =>
        Assert.True(DeliveryRunEvidenceFrames.IsBranchFolder(folder, branch));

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

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
        {
            AskedFor = repositoryAlias;
            return Task.FromResult(evidence);
        }

        public Task PrepareEvidenceFilesAsync(DevbookEvidence evidence, IReadOnlyCollection<string> fullPaths, CancellationToken cancellationToken = default)
        {
            Fetched.AddRange(fullPaths);
            return Task.CompletedTask;
        }
    }
}
