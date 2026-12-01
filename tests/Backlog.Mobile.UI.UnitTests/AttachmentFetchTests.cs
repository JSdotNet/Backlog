using System.Net;

using Backlog.Mobile.UI.Services;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone fetches a notification's screenshot no larger than the notification lists it
/// (local ADR 0039 §7): a body that says it is larger is refused before a byte of it is read, one
/// that does not say is cut off once it passes the bound, and one that stalls after its headers
/// is given up at the client's own timeout — each a picture's name in its place, never an error.
/// </summary>
public sealed class AttachmentFetchTests
{
    private const long Bound = 1_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_body_of_exactly_the_listed_size_is_fetched()
    {
        var body = new CountingStream(Bound);

        var bytes = await Client(body, declared: Bound).GetAttachmentAsync(Guid.NewGuid(), Bound, Ct);

        Assert.Equal(Bound, bytes!.Length);
    }

    [Fact]
    public async Task A_body_that_says_it_is_larger_than_listed_is_refused_before_it_is_read()
    {
        var body = new CountingStream(50 * Bound);

        var bytes = await Client(body, declared: 50 * Bound).GetAttachmentAsync(Guid.NewGuid(), Bound, Ct);

        Assert.Null(bytes);
        Assert.Equal(0, body.BytesRead);
    }

    [Fact]
    public async Task A_body_that_does_not_say_its_size_is_cut_off_once_it_passes_the_listed_size()
    {
        var body = new CountingStream(1_000 * Bound);

        var bytes = await Client(body, declared: null).GetAttachmentAsync(Guid.NewGuid(), Bound, Ct);

        Assert.Null(bytes);
        // Read in copy-buffer chunks, so a little past the bound, never the whole body.
        Assert.InRange(body.BytesRead, Bound + 1, Bound + 256 * 1024);
    }

    [Fact]
    public async Task A_body_that_stalls_after_its_headers_is_given_up_at_the_clients_timeout()
    {
        var body = new CountingStream(Bound, stallAfter: 10);

        var bytes = await Client(body, declared: Bound, timeout: TimeSpan.FromMilliseconds(300)).GetAttachmentAsync(Guid.NewGuid(), Bound, Ct);

        Assert.Null(bytes);
    }

    [Fact]
    public async Task The_callers_own_cancellation_still_throws()
    {
        var body = new CountingStream(Bound, stallAfter: 10);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancelled.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(body, declared: Bound).GetAttachmentAsync(Guid.NewGuid(), Bound, cancelled.Token));
    }

    private static CloudSyncClient Client(CountingStream body, long? declared, TimeSpan? timeout = null) =>
        new(new HttpClient(new BodyHandler(body, declared))
        {
            BaseAddress = new Uri("https://sync.test"),
            Timeout = timeout ?? Timeout.InfiniteTimeSpan,
        });

    /// <summary>Answers every request with <paramref name="body"/>, saying its length or not.</summary>
    private sealed class BodyHandler(CountingStream body, long? declared) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new StreamContent(body);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            content.Headers.ContentLength = declared;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>A body of <c>length</c> bytes that counts how many were read, and — given
    /// <c>stallAfter</c> — stops answering after that many until cancelled.</summary>
    private sealed class CountingStream(long length, long? stallAfter = null) : Stream
    {
        private long _read;

        public long BytesRead => Interlocked.Read(ref _read);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (stallAfter is { } stall && _read >= stall) await Task.Delay(Timeout.Infinite, cancellationToken);

            var count = (int)Math.Min(buffer.Length, Math.Min(length - _read, stallAfter is { } limit ? Math.Max(limit - _read, 0) : long.MaxValue));
            buffer.Span[..count].Fill(0x89);
            Interlocked.Add(ref _read, count);
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
