using System.Text;
using System.Text.Json.Nodes;
using Backlog.Infrastructure.Sessions;
using Backlog.Infrastructure.Sync.Notifications;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Tests;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Infrastructure.Sessions.UnitTests;

/// <summary>
/// The run's screenshots the validation question opens with
/// (<c>.devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</c>,
/// local ADR 0039 §7): up to six png, jpeg or webp files of at most 5 MB from every stage's
/// <c>scenarios[].evidence</c>, newest report first, named on the draft by a stat alone — the
/// owner's exchange reads, hashes and uploads them later, outside the run's gate.
/// </summary>
public sealed class ValidationQuestionScreenshotTests : IDisposable
{
    private const long FiveMegabytes = 5 * 1024 * 1024;

    private readonly TemporaryDirectory _worktree = new("backlog-validation-screenshots");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _worktree.Dispose();

    /// <summary>The requirement's worked example: eight png files under 5 MB, a 7 MB png and a
    /// webm. The six newest of the eight are named; the 7 MB file and the webm are not.</summary>
    [Fact]
    public void Eight_small_pngs_a_seven_megabyte_png_and_a_webm_give_the_six_newest_pngs()
    {
        var run = Run(
            Stage("Implement", completedAt: "2026-11-26T09:00:00.000Z", scenarios: Evidence("a1.png", "a2.png", "a3.png")),
            Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence("v1.png", "v2.png", "huge.png", "clip.webm")),
            Stage("Personal Validation", startedAt: "2026-11-26T11:00:00.000Z", scenarios: Evidence("p1.png", "p2.png", "p3.png")));
        foreach (var name in new[] { "a1.png", "a2.png", "a3.png", "v1.png", "v2.png", "p1.png", "p2.png", "p3.png", "clip.webm" }) Shot(name, 1_000);
        Shot("huge.png", 7 * 1024 * 1024);

        var images = ValidationQuestions.Images(run, _worktree.Path);

        Assert.Equal(["p3.png", "p2.png", "p1.png", "v2.png", "v1.png", "a3.png"], images.Select(image => image.Name));
        Assert.All(images, image => Assert.Equal("image/png", image.ContentType));
        Assert.All(images, image => Assert.Equal(1_000, image.SizeBytes));
        Assert.Equal(Path.Combine(_worktree.Path, "shots", "p3.png"), images[0].Path);
    }

    [Fact]
    public void A_file_of_exactly_five_megabytes_is_named_and_one_byte_more_is_not()
    {
        var run = Run(Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence("edge.png", "over.png")));
        Shot("edge.png", FiveMegabytes);
        Shot("over.png", FiveMegabytes + 1);

        Assert.Equal(["edge.png"], ValidationQuestions.Images(run, _worktree.Path).Select(image => image.Name));
    }

    [Fact]
    public void Jpeg_and_webp_screenshots_are_named_with_their_types()
    {
        var run = Run(Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence("one.jpg", "two.webp")));
        Shot("one.jpg", 10);
        Shot("two.webp", 10);

        Assert.Equal(["image/webp", "image/jpeg"], ValidationQuestions.Images(run, _worktree.Path).Select(image => image.ContentType));
    }

    [Fact]
    public void A_missing_file_a_repeated_path_and_a_path_outside_the_worktree_are_skipped()
    {
        var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(outside, [1]);
        try
        {
            var run = Run(Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence("kept.png", "gone.png", "kept.png", outside, "../escape.png")));
            Shot("kept.png", 10);

            Assert.Equal(["kept.png"], ValidationQuestions.Images(run, _worktree.Path).Select(image => image.Name));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void A_run_without_scenarios_names_no_screenshot()
    {
        Assert.Empty(ValidationQuestions.Images(Run(new JsonObject { ["name"] = "Implement" }), _worktree.Path));
    }

    /// <summary>The stage report that asks names the screenshots on the draft and returns:
    /// the draft carries no image reference, and the files are only looked at.</summary>
    [Fact]
    public async Task The_question_names_the_screenshots_on_its_draft_and_leaves_the_body_to_the_exchange()
    {
        var run = Run(
            Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence("board.png")),
            Stage("Personal Validation", startedAt: "2026-11-26T11:00:00.000Z"));
        Shot("board.png", 10);
        var notifications = new RecordingNotifications();

        await ValidationQuestions.OnStageAsync(
            run, "Personal Validation", "pending", "in_progress", "Check the board.", links: null,
            _worktree.Path, "run-58", () => notifications, NullLogger.Instance, cancellationToken: Cancellation);

        var draft = Assert.Single(notifications.Published).Draft;
        var image = Assert.Single(draft.Images!);
        Assert.Equal("board.png", image.Name);
        Assert.DoesNotContain("backlog-attachment:", draft.BodyMarkdown, StringComparison.Ordinal);
        Assert.DoesNotContain("board.png", draft.BodyMarkdown, StringComparison.Ordinal);
    }

    /// <summary>
    /// The scenario "A handoff longer than the body holds is cut to fit and ends with a line that
    /// says so", with screenshots: the handoff is cut with room for the six image lines the
    /// exchange puts ahead of it, so the body the phone reads still fits 32 KB, keeps every image
    /// and ends with the truncation line.
    /// </summary>
    [Fact]
    public async Task Six_screenshots_and_an_over_long_handoff_still_end_with_the_truncation_line_once_pushed()
    {
        var names = Enumerable.Range(1, 6).Select(n => $"{new string('é', 150)}-{n}.png").ToList();
        var run = Run(
            Stage("Verify", completedAt: "2026-11-26T10:00:00.000Z", scenarios: Evidence([.. names])),
            Stage("Personal Validation", startedAt: "2026-11-26T11:00:00.000Z"));
        foreach (var name in names) Shot(name, 10);
        var notifications = new RecordingNotifications();

        await ValidationQuestions.OnStageAsync(
            run, "Personal Validation", "pending", "in_progress", new string('x', 40 * 1024), links: null,
            _worktree.Path, "run-58", () => notifications, NullLogger.Instance, cancellationToken: Cancellation);

        var draft = Assert.Single(notifications.Published).Draft;
        var listed = draft.Images!.Select(image => new AttachmentMetadata(
            Guid.CreateVersion7(), image.Name, image.ContentType, image.SizeBytes, new string('a', 64))).ToList();

        var pushed = NotificationAttachments.Compose(listed, draft.BodyMarkdown);

        Assert.Equal(6, listed.Count);
        Assert.True(Encoding.UTF8.GetByteCount(pushed) <= NotificationAttachments.BodyBytes);
        Assert.EndsWith("*The handoff was truncated to fit; the full text is on the run's Personal Validation stage.*", pushed, StringComparison.Ordinal);
        Assert.All(listed, image => Assert.Contains(NotificationAttachments.LinkFor(image.Id), pushed, StringComparison.Ordinal));
    }

    private void Shot(string name, long size)
    {
        var path = Path.Combine(_worktree.Path, "shots", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        file.SetLength(size);
    }

    private static JsonArray Evidence(params string[] names) =>
        [new JsonObject
        {
            ["name"] = "scenario",
            ["status"] = "pass",
            ["evidence"] = new JsonArray([.. names.Select(name => (JsonNode)JsonValue.Create(Path.IsPathFullyQualified(name) || name.StartsWith("..", StringComparison.Ordinal) ? name : $"shots/{name}")!)]),
        }];

    private static JsonObject Stage(string name, string? completedAt = null, string? startedAt = null, JsonArray? scenarios = null) =>
        new() { ["name"] = name, ["completedAt"] = completedAt, ["startedAt"] = startedAt, ["scenarios"] = scenarios };

    private static JsonObject Run(params JsonObject[] stages) =>
        new() { ["title"] = "notifications:12 - Screenshots", ["stages"] = new JsonArray([.. stages]) };
}
