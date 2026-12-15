using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Adapters.AzureFoundry;
using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.TranscribeRecordings;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sqlite;

/// <summary>
/// A long browser recording through the desktop's transcription as it runs: the command
/// over the SQLite store, the transcription records and the attachment folder in a
/// temporary workspace, and the Foundry transcriber with only its two HTTP clients faked.
/// What it pins is that one downloaded M4A file of forty minutes goes out in parts of at
/// most five minutes and comes back as one <c>## Transcript</c> in order, an offset
/// heading each part.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed partial class TranscribeLongRecordingTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A part holds at most 4687 frames of 64 ms (299.97 s); eight of them are
    /// 39:59.7, the forty minutes the browser's recorder named.</summary>
    private const int FramesPerPart = 4687;

    private readonly TemporaryDirectory _temp = new("backlog-inbox-long-recording-tests");

    [Fact]
    public async Task A_40_minute_recording_from_the_browser()
    {
        // Given a note holding a downloaded 40-minute recording from the browser
        var inbox = Path.Combine(_temp.Path, "_inbox");
        var store = new SqliteInboxRepository(_temp.Path);
        var files = new WorkspaceInboxAttachmentFiles(() => inbox);
        var m4a = Assert.Single(AdtsRemuxer.Remux(Adts(8 * FramesPerPart), TimeSpan.FromHours(1))).M4a;

        var note = InboxItem.Capture("Planning", new InboxSource("mobile", Person: null), sourceUrl: null, ContentKind.Note, Noon, Noon, replicaBacked: true);
        note.EditNote("Planning", "Agenda: budget.", Noon);
        var recording = InboxAttachment.Named(Guid.CreateVersion7(), "Recording · 40:00", "audio/mp4", m4a.Length, Convert.ToHexStringLower(SHA256.HashData(m4a)));
        note.RecordAttachments([recording]);
        var path = await files.WriteAsync(note.Id, note.AttachmentFileName(recording.Id), m4a, TestContext.Current.CancellationToken);
        note.MarkAttachmentDownloaded(recording.Id, path, Noon);
        await store.SaveAsync(note, TestContext.Current.CancellationToken);

        var transcription = new FakeTranscription();
        var settings = new AzureFoundrySettingsStore(Path.Combine(_temp.Path, "foundry.json"));
        settings.SetConnection("https://foundry.example.com", "chat", "key", null);
        var transcriber = new AzureFoundryInboxRecordingTranscriber(
            transcription, new FakeSummary(), settings, NullLogger<AzureFoundryInboxRecordingTranscriber>.Instance);
        var handler = new TranscribeRecordingsCommandHandler(
            store, new FakeTimeProvider(Noon), new FileInboxTranscriptionRecords(() => inbox), transcriber, files);

        // When its recordings are transcribed
        var written = await handler.Handle(new TranscribeRecordingsCommand(note.Id), TestContext.Current.CancellationToken);

        // Then it goes out in eight parts and the transcript holds each, five minutes apart, below the note's own text
        Assert.Equal(1, Assert.IsType<Ok<int>>(written.Value).Value);
        Assert.Equal(8, transcription.Sent.Count);

        var body = (await store.GetAsync(note.Id, TestContext.Current.CancellationToken))!.BodyMd;
        var transcript = body[(body.IndexOf("## Transcript\n", StringComparison.Ordinal) + "## Transcript\n".Length)..body.IndexOf("## Summary", StringComparison.Ordinal)];
        var parts = PartHeading().Matches(transcript);

        Assert.Equal(Enumerable.Range(1, 8).Select(part => $"part {part} words"), parts.Select(part => part.Groups["text"].Value));
        var offsets = parts.Select(part => TimeSpan.ParseExact(part.Groups["offset"].Value, @"hh\:mm\:ss", CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(TimeSpan.Zero, offsets[0]);
        Assert.All(offsets.Zip(offsets.Skip(1)), pair =>
            Assert.InRange(pair.Second - pair.First, TimeSpan.FromSeconds(299), TimeSpan.FromMinutes(5)));
        Assert.StartsWith("Agenda: budget.", body, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    [GeneratedRegex(@"^\[(?<offset>\d\d:\d\d:\d\d)\] (?<text>.+)$", RegexOptions.Multiline)]
    private static partial Regex PartHeading();

    /// <summary>ADTS frames as AdtsRemuxerTests writes them: AAC-LC, 16 kHz, mono.</summary>
    private static byte[] Adts(int frames) => Enumerable.Range(0, frames).SelectMany(_ =>
    {
        const int length = 7 + 4;
        return new byte[] { 0xFF, 0xF1, 0x60, 0x40, (length >> 3) & 0xFF, ((length & 0x07) << 5) | 0x1F, 0xFC, 1, 2, 3, 4 };
    }).ToArray();

    private sealed class FakeTranscription : IAzureFoundryTranscriptionClient
    {
        public List<AzureFoundryTranscriptionRequest> Sent { get; } = [];

        public Task<AzureFoundryTranscriptionResult> TranscribeAsync(AzureFoundryTranscriptionRequest request, CancellationToken cancellationToken = default)
        {
            Sent.Add(request);
            return Task.FromResult(AzureFoundryTranscriptionResult.Success($"part {Sent.Count} words"));
        }
    }

    private sealed class FakeSummary : IAzureFoundrySummaryClient
    {
        public Task<string> SummarizeTranscriptAsync(string transcript, CancellationToken cancellationToken = default) =>
            Task.FromResult("Summary.\n\n- [ ] Send the budget");
    }
}
