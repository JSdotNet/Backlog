using System.Text.Json;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.PushNotifications;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.UnitTests;

/// <summary>
/// A notification whose body opens with the run's screenshots names them in its envelope
/// (local ADR 0039 §7), and the service stores it only once every image it names is in the
/// attachment store under the owner, with the size and digest it claims — the capture's rule
/// (ADR 0014). The refusal is per notification: the rest of the batch is still stored.
/// </summary>
public class PushNotificationsAttachmentTests
{
    private static readonly OwnerScope Desktop = new(
        new OwnerId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new DeviceId(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001")));

    private static readonly OwnerId Stranger = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private static readonly Guid Instance = Guid.Parse("7f3a0000-0000-0000-0000-00000000000a");

    private const string Digest = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_notification_naming_uploaded_screenshots_is_stored_with_its_list()
    {
        var store = new InMemoryAttachmentStore();
        var image = Image(Guid.Parse("0e000000-0000-0000-0000-000000000001"));
        await Upload(store, Desktop.OwnerId, image, image.SizeBytes, Digest);
        var replica = new InMemoryNotificationReplica();
        var change = Published() with { Attachments = [image] };

        var response = await Push(replica, store, change);

        Assert.Equal(1, response.Accepted);
        Assert.Null(response.AttachmentsMissing);
        var page = await replica.ReadChanges(Desktop.OwnerId, null, 10, Cancellation);
        Assert.Equal([image.Id], page.Changes.Single().Change.Attachments!.Select(a => a.Id));
    }

    [Fact]
    public async Task A_notification_naming_a_screenshot_never_uploaded_is_refused_and_the_rest_of_the_batch_is_stored()
    {
        var store = new InMemoryAttachmentStore();
        var replica = new InMemoryNotificationReplica();
        var refused = Published() with { Attachments = [Image(Guid.Parse("0e000000-0000-0000-0000-000000000002"))] };
        var plain = Published();

        var response = await Push(replica, store, refused, plain);

        Assert.Equal(1, response.Accepted);
        Assert.Equal([refused.Id], response.AttachmentsMissing!);
        var page = await replica.ReadChanges(Desktop.OwnerId, null, 10, Cancellation);
        Assert.Equal([plain.Id], page.Changes.Select(record => record.Change.Id));
    }

    [Theory]
    [InlineData(1000, Digest)]
    [InlineData(1234, "0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task A_notification_whose_screenshot_was_stored_with_another_size_or_hash_is_refused(long storedSize, string storedDigest)
    {
        var store = new InMemoryAttachmentStore();
        var image = Image(Guid.Parse("0e000000-0000-0000-0000-000000000003"));
        await Upload(store, Desktop.OwnerId, image, storedSize, storedDigest);
        var change = Published() with { Attachments = [image] };

        var response = await Push(new InMemoryNotificationReplica(), store, change);

        Assert.Equal(0, response.Accepted);
        Assert.Equal([change.Id], response.AttachmentsMissing!);
    }

    /// <summary>The lookup starts from the token's owner, so another account's blob under the
    /// same id counts as not uploaded.</summary>
    [Fact]
    public async Task A_screenshot_stored_under_another_owner_counts_as_missing()
    {
        var store = new InMemoryAttachmentStore();
        var image = Image(Guid.Parse("0e000000-0000-0000-0000-000000000004"));
        await Upload(store, Stranger, image, image.SizeBytes, Digest);
        var change = Published() with { Attachments = [image] };

        var response = await Push(new InMemoryNotificationReplica(), store, change);

        Assert.Equal([change.Id], response.AttachmentsMissing!);
    }

    [Fact]
    public void A_notification_naming_more_than_six_screenshots_is_refused_at_the_edge()
    {
        var change = Published() with
        {
            Attachments = [.. Enumerable.Range(1, 7).Select(n => Image(new Guid(n, 0, 0, new byte[8])))],
        };

        Assert.NotNull(NotificationRecordLimits.WhyRefused(change));
    }

    [Fact]
    public void A_notification_naming_six_screenshots_passes_the_edge()
    {
        var change = Published() with
        {
            Attachments = [.. Enumerable.Range(1, 6).Select(n => Image(new Guid(n, 0, 0, new byte[8])))],
        };

        Assert.Null(NotificationRecordLimits.WhyRefused(change));
    }

    private static async Task<PushNotificationsResponse> Push(INotificationReplica replica, IAttachmentStore store, params NotificationChange[] changes)
    {
        var handler = new PushNotificationsCommandHandler(
            replica,
            store,
            new NoNotificationNudgeChannel(),
            new NoNotificationPushChannel(),
            TimeProvider.System,
            NullLogger<PushNotificationsCommandHandler>.Instance);

        return Assert.IsType<Ok<PushNotificationsResponse>>(
            (await handler.Handle(new PushNotificationsCommand(Desktop, changes), Cancellation)).Value).Value;
    }

    private static async Task Upload(InMemoryAttachmentStore store, OwnerId owner, AttachmentMetadata image, long size, string digest)
    {
        using var bytes = new MemoryStream(new byte[size]);
        var staged = await store.Stage(owner, image.Id, bytes, Cancellation);
        await staged.Commit(new StoredAttachment(image.Id, image.ContentType, size, digest), Cancellation);
    }

    private static AttachmentMetadata Image(Guid id) => new(id, "board.png", "image/png", 1234, Digest);

    private static NotificationChange Published() =>
        new(
            Guid.CreateVersion7(),
            Instance,
            NotificationStates.Open,
            new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero),
            JsonSerializer.SerializeToElement(new { title = "Approve the validation of run-58?" }));
}
