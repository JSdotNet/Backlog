using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;

using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Recordings;
using Backlog.Mobile.UI.TalkNotes;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;

using Microsoft.Extensions.Time.Testing;

using SkiaSharp;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// A note's outbox entry (.devbook/architecture/06-runtime-view.md#mobile-note-sync): the
/// files the edit added go up first, then the whole note document is pushed to the
/// task feed; a file the note already named is not sent again; and the payload reads
/// back as it was written.
/// </summary>
public sealed class NoteOutboxTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 9, 30, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly RecordingService _service = new();
    private readonly TalkNoteFiles _files = new(TestFolders.Create());
    private readonly DeviceOutbox _outbox;
    private readonly NoteViewProjection _notes;

    public NoteOutboxTests()
    {
        var sync = new CloudSyncClient(new HttpClient(_service) { BaseAddress = new Uri("https://sync.test") });
        _outbox = new DeviceOutbox(new InMemoryDeviceStore(), [new NoteOutboxKind(sync, _files)], _clock);
        _notes = new NoteViewProjection(new InMemoryNoteViewStore(), _outbox, sync, _clock);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _notes.Dispose();
        _outbox.Dispose();
    }

    [Fact]
    public async Task The_files_a_note_names_go_up_before_the_note_and_are_released_after()
    {
        var photo = await PlaceAsync("slide.jpg", "image/jpeg");

        await _notes.CreateAsync("Keynote", "notes", [photo], Cancellation);
        await _outbox.WhenIdleAsync();

        Assert.Equal(["PUT " + photo.Id, "POST note"], _service.Calls);
        var pushed = Assert.Single(_service.Pushed);
        Assert.Equal(photo, Assert.Single(pushed.Task.Attachments!));
        Assert.False(File.Exists(_files.OutboxPath(photo.Id)));
    }

    /// <summary>The phone reads no connection type: the outbox sends whenever the service
    /// answers, so mobile data needs no setup here, and a recording goes up like any file.</summary>
    [Fact]
    public async Task On_mobile_data()
    {
        // Given a sent note and a 12-minute recording placed on the phone
        var note = await _notes.CreateAsync("Standup", "notes", [], Cancellation);
        await _outbox.WhenIdleAsync();
        var recording = await PlaceAsync(RecordingNames.Part(1, TimeSpan.FromMinutes(12)), "audio/aac");
        _service.Calls.Clear();

        // When the recording is attached to the note and the outbox runs
        _clock.Advance(TimeSpan.FromMinutes(12));
        await _notes.AttachAsync(note.Id, [recording], Cancellation);
        await _outbox.WhenIdleAsync();

        // Then the recording goes up and the note is posted with it
        Assert.Equal(["PUT " + recording.Id, "POST note"], _service.Calls);
        Assert.Contains(Assert.Single(_service.Pushed.Skip(1)).Task.Attachments!, file => file.Id == recording.Id);
    }

    [Fact]
    public async Task A_phone_photo()
    {
        // Given a 4000 by 3000 phone photo carrying a GPS tag, prepared without sending originals
        var photo = PhonePhoto(4000, 3000);
        Assert.Contains(GpsInfoTag, ExifTags.Read(photo).Keys);
        var picked = await _files.StageAsync(new TestAttachmentPicker().File("IMG_0042.JPG", "image/jpeg", photo), 0, Cancellation);
        var prepared = await new TalkNoteComposer(_files, _outbox, _clock).PrepareAsync(picked, sendOriginals: false, Cancellation);

        // When a note is created with it and the outbox runs
        await _notes.CreateAsync("Whiteboard", null, [prepared], Cancellation);
        await _outbox.WhenIdleAsync();

        // Then a 1600-pixel JPEG goes up with only its orientation tag left
        Assert.Equal(["PUT " + prepared.Id, "POST note"], _service.Calls);
        var sent = _service.Uploads[prepared.Id.ToString()];
        using (var codec = SKCodec.Create(new MemoryStream(sent)))
        {
            Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
            Assert.Equal(1600, Math.Max(codec.Info.Width, codec.Info.Height));
        }

        Assert.Equal([ExifOrientation.Tag], ExifTags.Read(sent).Keys);
        Assert.Equal("image/jpeg", Assert.Single(_service.Pushed).Task.Attachments!.Single().ContentType);
    }

    [Fact]
    public async Task An_edit_uploads_only_the_file_it_added()
    {
        var first = await PlaceAsync("first.pdf", "application/pdf");
        var note = await _notes.CreateAsync("Handouts", null, [first], Cancellation);
        await _outbox.WhenIdleAsync();

        var second = await PlaceAsync("second.pdf", "application/pdf");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _notes.EditAsync(note.Id, "Handouts", "both", [second], Cancellation);
        await _outbox.WhenIdleAsync();

        Assert.Equal(["PUT " + first.Id, "POST note", "PUT " + second.Id, "POST note"], _service.Calls);
        Assert.Equal([first.Id, second.Id], _service.Pushed[^1].Task.Attachments!.Select(file => file.Id));
    }

    [Fact]
    public async Task A_failed_push_keeps_the_upload_it_already_made()
    {
        var photo = await PlaceAsync("slide.jpg", "image/jpeg");
        _service.FailPushes = 1;

        await _notes.CreateAsync("Keynote", null, [photo], Cancellation);
        await _outbox.WhenIdleAsync();

        var waiting = Assert.Single(_outbox.Entries);
        Assert.Equal([photo.Id], NoteOutboxKind.Read(waiting).Uploaded);

        _clock.Advance(DeviceOutbox.FirstRetryDelay);
        await _outbox.WhenIdleAsync();

        Assert.Equal(["PUT " + photo.Id, "POST note", "POST note"], _service.Calls);
        Assert.Empty(_outbox.Entries);
    }

    [Fact]
    public void The_payload_reads_back_as_it_was_written()
    {
        var change = NoteViewProjection.NewNote(Guid.CreateVersion7(), "Standup", "text", [], Now);
        var json = NoteOutboxKind.Write(new NoteOutboxPayload(change, [], []));
        var entry = new OutboxEntry(Guid.CreateVersion7(), NoteOutboxKind.Token, json, 0, null, Now);

        Assert.Equal(json, NoteOutboxKind.Write(NoteOutboxKind.Read(entry)));
        Assert.Contains("\"type\":\"note\"", json, StringComparison.Ordinal);
    }

    /// <summary>The EXIF tag that points at the GPS block.</summary>
    private const ushort GpsInfoTag = 0x8825;

    /// <summary>
    /// A JPEG of <paramref name="width"/> × <paramref name="height"/> carrying what a phone
    /// camera writes: an EXIF block with the orientation (6) and a GPS block naming where it
    /// was taken (38°42'N 9°8'W). Built here because the slide fixture is 3200 pixels wide.
    /// </summary>
    private static byte[] PhonePhoto(int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.SteelBlue);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = encoded.ToArray();

        // A little-endian TIFF: IFD0 (orientation, GPS pointer), the GPS IFD, its rationals.
        var tiff = new byte[140];
        var span = tiff.AsSpan();
        "II"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], 42);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 8);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], 2);
        Entry(span[10..], ExifOrientation.Tag, 3, 1, 6);
        Entry(span[22..], GpsInfoTag, 4, 1, 38);
        BinaryPrimitives.WriteUInt16LittleEndian(span[38..], 4);
        Entry(span[40..], 0x0001, 2, 2, 'N');
        Entry(span[52..], 0x0002, 5, 3, 92);
        Entry(span[64..], 0x0003, 2, 2, 'W');
        Entry(span[76..], 0x0004, 5, 3, 116);
        uint[] rationals = [38, 1, 42, 1, 0, 1, 9, 1, 8, 1, 0, 1];
        for (var index = 0; index < rationals.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[(92 + (index * 4))..], rationals[index]);
        }

        byte[] exif = [.. "Exif\0\0"u8.ToArray(), .. tiff];
        var length = (ushort)(exif.Length + 2);
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif, .. jpeg[2..]];

        static void Entry(Span<byte> at, ushort tag, ushort type, uint count, uint value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(at, tag);
            BinaryPrimitives.WriteUInt16LittleEndian(at[2..], type);
            BinaryPrimitives.WriteUInt32LittleEndian(at[4..], count);
            BinaryPrimitives.WriteUInt32LittleEndian(at[8..], value);
        }
    }

    private async Task<AttachmentMetadata> PlaceAsync(string name, string contentType)
    {
        Directory.CreateDirectory(_files.OutboxFolder);
        var id = Guid.CreateVersion7();
        var bytes = "bytes of "u8.ToArray().Concat(System.Text.Encoding.UTF8.GetBytes(name)).ToArray();
        await File.WriteAllBytesAsync(_files.OutboxPath(id), bytes, Cancellation);

        return new AttachmentMetadata(id, name, contentType, bytes.LongLength, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    /// <summary>The service's attachment upload and task push, recorded in the
    /// order they arrive.</summary>
    private sealed class RecordingService : HttpMessageHandler
    {
        private readonly Lock _lock = new();

        public List<string> Calls { get; } = [];

        /// <summary>The bytes each upload carried, by the attachment id it was sent under.</summary>
        public Dictionary<string, byte[]> Uploads { get; } = [];

        public List<TaskChange> Pushed { get; } = [];

        public int FailPushes { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Put)
            {
                var body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                lock (_lock)
                {
                    Calls.Add("PUT " + request.RequestUri!.Segments[^1]);
                    Uploads[request.RequestUri.Segments[^1]] = body;
                }

                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            var push = (await request.Content!.ReadFromJsonAsync<PushTasksRequest>(cancellationToken))!;

            lock (_lock)
            {
                Calls.Add("POST " + string.Join(",", push.Tasks.Select(change => change.Task.Type)));

                if (FailPushes > 0)
                {
                    FailPushes--;
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = JsonContent.Create(new { detail = "warming up" }) };
                }

                Pushed.AddRange(push.Tasks);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new PushTasksResponse(push.Tasks.Count)) };
        }
    }
}
