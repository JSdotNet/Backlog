using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sync;

/// <summary>
/// The Inbox's attachment source over Sync's downloads (local ADR 0087 §9; local ADR 0085 §11): the
/// bytes pass through, any failure but a gone blob passes through, and a gone blob is said in the
/// words the person reads on the file row.
/// </summary>
public sealed class InboxAttachmentSyncSourceTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_downloaded_bytes_are_the_files()
    {
        var source = new InboxAttachmentSyncSource(new Downloads(Result.Success<byte[]>([1, 2, 3])));

        var fetched = await source.FetchAsync(Guid.NewGuid(), Cancellation);

        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.IsType<Ok<byte[]>>(fetched.Value).Value);
    }

    [Fact]
    public async Task A_gone_file_says_how_long_the_service_keeps_one()
    {
        var source = new InboxAttachmentSyncSource(new Downloads(Result.Failure<byte[]>(Error.NotFound("sync.attachment_not_found", "Not found."))));

        var fetched = await source.FetchAsync(Guid.NewGuid(), Cancellation);

        var error = Assert.IsType<Failure>(fetched.Value).Error;
        Assert.Equal(ErrorType.NotFound, error.Type);
        Assert.Equal(
            "The file is no longer on the sync service. It is kept for 30 days, or until another device has dealt with the capture.",
            error.Message);
    }

    [Fact]
    public async Task Any_other_failure_is_the_transports()
    {
        var unavailable = Error.Unexpected("sync.replica_unavailable", "Unavailable.");
        var source = new InboxAttachmentSyncSource(new Downloads(Result.Failure<byte[]>(unavailable)));

        var fetched = await source.FetchAsync(Guid.NewGuid(), Cancellation);

        Assert.Equal(unavailable, Assert.IsType<Failure>(fetched.Value).Error);
    }

    private sealed class Downloads(Result<byte[]> answer) : ISyncAttachmentDownloads
    {
        public Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);
    }
}
