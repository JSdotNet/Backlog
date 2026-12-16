using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.DomainModels;
using Backlog.Modules.Notifications.Services;

using Microsoft.Extensions.Time.Testing;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// The screenshots a question opens with (local ADR 0039 §7): at most six, each a png, jpeg or
/// webp of at most 5 MB, named by the file on the owner's disk. The notification keeps them as
/// published, so the exchange can upload them and the owner's centre can draw them.
/// </summary>
public sealed class NotificationImageTests
{
    private static readonly string Shots = Path.Combine(Path.GetTempPath(), "run-58", "shots");

    private static readonly NotificationImage Board = new("board.png", "image/png", 120_000, Path.Combine(Shots, "board.png"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary><paramref name="count"/> screenshots, each its own file.</summary>
    private static IEnumerable<NotificationImage> Files(int count) =>
        Enumerable.Range(1, count).Select(n => Board with { Name = $"shot-{n}.png", Path = Path.Combine(Shots, $"shot-{n}.png") });

    [Fact]
    public void A_question_keeps_its_screenshots_in_the_order_published()
    {
        var second = Board with { Name = "detail.webp", ContentType = "image/webp", Path = Path.Combine(Shots, "detail.webp") };

        var question = Published(Question() with { Images = [Board, second] });

        Assert.Equal([Board, second], question.Images);
    }

    [Fact]
    public void A_notification_published_without_screenshots_has_none()
    {
        Assert.Empty(Published(Question()).Images);
    }

    /// <summary>The same file named twice is one screenshot: the second is dropped, so the
    /// exchange never names one attachment twice.</summary>
    [Fact]
    public void The_same_file_named_twice_is_kept_once()
    {
        var question = Published(Question() with { Images = [Board, Board with { Name = " board.png " }] });

        Assert.Equal([Board], question.Images);
    }

    [Theory]
    [InlineData("shot[1].png", "shot[1).png")]
    [InlineData("a[b.png", "a[b.png")]
    [InlineData("two\r\nlines.png", "two  lines.png")]
    public void A_screenshots_alt_text_keeps_its_name_without_anything_that_would_end_it(string name, string alt)
    {
        Assert.Equal(alt, NotificationImage.AltText(name));
    }

    [Fact]
    public void Six_screenshots_are_taken()
    {
        var question = Published(Question() with { Images = [.. Files(6)] });

        Assert.Equal(6, question.Images.Count);
    }

    [Fact]
    public void More_than_six_screenshots_are_refused()
    {
        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Images = [.. Files(7)] }, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid", result);
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("video/webm")]
    [InlineData("")]
    public void A_screenshot_of_a_type_off_the_list_is_refused(string contentType)
    {
        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Images = [Board with { ContentType = contentType }] }, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid", result);
    }

    [Fact]
    public void A_screenshot_over_five_megabytes_is_refused()
    {
        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Images = [Board with { SizeBytes = 5 * 1024 * 1024 + 1 }] }, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid", result);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("board.png", false)]
    public void A_screenshot_without_a_name_or_an_absolute_path_is_refused(string name, bool absolute)
    {
        var path = absolute ? Board.Path : Path.Combine("shots", "board.png");

        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Images = [Board with { Name = name, Path = path }] }, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid", result);
    }

    [Theory]
    [InlineData("board.png", true)]
    [InlineData(" board.png ", true)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void A_screenshots_name_is_not_blank(string? name, bool allowed)
    {
        Assert.Equal(allowed, NotificationImage.IsAllowedName(name));
    }

    /// <summary>A line feed, and the line breaks NTFS takes in a file name: next line, and the
    /// line and paragraph separators. Publishing refuses each by the same rule.</summary>
    [Theory]
    [InlineData(0x0A)]
    [InlineData(0x85)]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    public void A_screenshots_name_is_one_line_and_publishing_refuses_another(int lineBreak)
    {
        var name = "two" + (char)lineBreak + "lines.png";

        Assert.False(NotificationImage.IsAllowedName(name));
        Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Images = [Board with { Name = name }] }, Now).Value);
    }

    [Fact]
    public void A_screenshots_name_holds_255_characters_and_no_more()
    {
        Assert.True(NotificationImage.IsAllowedName(new string('a', 255)));
        Assert.False(NotificationImage.IsAllowedName(new string('a', 256)));
    }

    /// <summary>Paths that differ in case are one file where the file system ignores case, and
    /// two where it does not.</summary>
    [Fact]
    public void Paths_that_differ_in_case_are_one_screenshot_only_where_the_file_system_ignores_case()
    {
        var shouted = Board with { Path = Path.Combine(Shots, "BOARD.png") };

        var question = Published(Question() with { Images = [Board, shouted] });

        Assert.Equal(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? 1 : 2, question.Images.Count);
    }

    [Theory]
    [InlineData("board.png", "image/png")]
    [InlineData("BOARD.PNG", "image/png")]
    [InlineData("shot.jpg", "image/jpeg")]
    [InlineData("shot.jpeg", "image/jpeg")]
    [InlineData("shot.webp", "image/webp")]
    [InlineData("clip.webm", null)]
    [InlineData("trace.zip", null)]
    [InlineData("noextension", null)]
    public void A_screenshots_type_follows_its_extension(string name, string? expected)
    {
        Assert.Equal(expected, NotificationImage.ContentTypeFor(name));
    }

    [Fact]
    public async Task The_exchange_reads_the_screenshots_off_the_stored_notification()
    {
        var time = new FakeTimeProvider(Now);
        var store = new InMemoryNotificationRepository();
        using var owner = new OwnerNotifications(store, new StubDeviceIdentity(new(Owner, "WORKSTATION-01")), new AnswerDelivery([], store, time), time);
        var replication = new NotificationSnapshots(store);

        var id = Assert.IsType<Ok<Guid>>((await owner.PublishAsync(Question() with { Images = [Board] }, Ct)).Value).Value;

        Assert.Equal([Board], (await replication.GetAsync(id, Ct))!.Images!);
    }

    [Fact]
    public async Task The_owners_centre_hands_the_screenshots_to_its_screens()
    {
        var time = new FakeTimeProvider(Now);
        var store = new ObservedNotificationRepository(new InMemoryNotificationRepository());
        using var owner = new OwnerNotifications(store, new StubDeviceIdentity(new(Owner, "WORKSTATION-01")), new AnswerDelivery([], store, time), time);
        using var centre = new NotificationCentre(store, owner, new StubDeviceIdentity(new(Owner, "WORKSTATION-01")), time);

        await owner.PublishAsync(Question() with { Images = [Board] }, Ct);

        Assert.Equal([Board], Assert.Single(await centre.ListAsync(Ct)).Images!);
    }
}
