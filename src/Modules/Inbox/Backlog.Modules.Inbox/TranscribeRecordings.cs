using System.Text.RegularExpressions;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Inbox;

/// <summary>The <c>TranscribeRecordings</c> use case: its command and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class TranscribeRecordings
{
    /// <summary>Transcribes the meeting recordings on one note, and repairs the ones already
    /// transcribed (local ADR 0095 §8).</summary>
    [OutsideUnitOfWork("Each recording is sent to a transcription model, and its transcript saved, one at a time.")]
    public sealed record Command(Guid NoteId);

    /// <summary>How many recordings the run wrote or repaired.</summary>
    public sealed record Response(int Written);

    /// <summary>
    /// A note's recordings, from download to removal (local ADR 0095 §7), kept as the write-back a later
    /// transcriber meets: nothing calls it while no transcriber is bound (local ADR 0095 §6). A recording whose
    /// sha256 is not yet transcribed is sent; the note is read again after the answer, the sections appended,
    /// the recording taken off in the same save, the sha256 recorded and the local copy deleted, best effort.
    /// A failure changes nothing and counts toward the three-attempt budget per file; a recording already
    /// transcribed is repaired, not sent. One recording at a time, in the note's order. Answers how many it
    /// wrote or repaired; never fails, because a background caller has nobody to tell.
    /// </summary>
    public sealed partial class Handler(
        IInboxItemRepository items,
        TimeProvider clock,
        IInboxTranscriptionRecords? records = null,
        IInboxRecordingTranscriber? transcriber = null,
        IInboxAttachmentFiles? files = null,
        ILogger<Handler>? logger = null)
        : ICommandHandler<Command, Result<Response>>
    {
        private readonly ILogger _logger = logger ?? NullLogger<Handler>.Instance;

        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Without a place to record what was sent, nothing may be sent: it would be sent again.
            if (records is null) return new Response(0);

            var item = await items.GetAsync(command.NoteId, cancellationToken).ConfigureAwait(false);
            if (item is null || !item.IsNote || item.Status is InboxStatus.Archived) return new Response(0);

            var written = 0;
            foreach (var recording in item.Attachments.Where(attachment => attachment.IsRecording).ToList())
            {
                var record = await records.FindAsync(recording.Sha256, cancellationToken).ConfigureAwait(false);
                if (record is not null)
                {
                    if (await WriteAsync(command.NoteId, recording.Id, record.SectionsMd, cancellationToken).ConfigureAwait(false))
                    {
                        written++;
                        await RemoveLocalCopyAsync(recording.LocalPath, recording.Id, command.NoteId, cancellationToken).ConfigureAwait(false);
                    }

                    continue;
                }

                // Stop at the first new recording that is not written: a later file of a rolled-over
                // recording written before it would take its part number, and its audio would be
                // gone before the order could be put right. A file that failed three times is not
                // sent again, and holds back the files after it all the same.
                var failure = await records.FindFailureAsync(recording.Sha256, cancellationToken).ConfigureAwait(false);
                if (failure is { WaitsForRetry: true }) break;

                if (!await TranscribeAsync(command.NoteId, recording, records, cancellationToken).ConfigureAwait(false)) break;
                written++;
            }

            return new Response(written);
        }

        private async Task<bool> TranscribeAsync(Guid noteId, InboxAttachment recording, IInboxTranscriptionRecords records, CancellationToken cancellationToken)
        {
            if (transcriber is not { IsAvailable: true } || files is null || !recording.IsDownloaded) return false;

            // Held from here: once the note is saved without the recording, the path is nowhere else.
            var localPath = recording.LocalPath!;
            var audio = await files.ReadAsync(localPath, cancellationToken).ConfigureAwait(false);
            if (audio is null)
            {
                LogUnreadable(_logger, recording.Id, noteId);
                await CountFailureAsync(records, recording, UnreadableReason, cancellationToken).ConfigureAwait(false);
                return false;
            }

            var answer = await transcriber.TranscribeAsync(new InboxRecordingDto(audio, recording.ContentType), cancellationToken).ConfigureAwait(false);
            return answer switch
            {
                Ok<InboxRecordingTranscriptDto>(var transcript) => await WrittenAsync(transcript).ConfigureAwait(false),
                Failure { Error: var error } => await FailedAsync(error).ConfigureAwait(false),
            };

            async Task<bool> FailedAsync(Error error)
            {
                LogFailed(_logger, recording.Id, noteId, error.Code);
                await CountFailureAsync(records, recording, error.Message, cancellationToken).ConfigureAwait(false);
                return false;
            }

            async Task<bool> WrittenAsync(InboxRecordingTranscriptDto transcript)
            {
                // Read again: the person may have edited the note while the recording was out, and
                // the transcript is appended to that body, not to the one read before sending.
                var current = await items.GetAsync(noteId, cancellationToken).ConfigureAwait(false);
                if (current is null || current.Attachments.All(attachment => attachment.Id != recording.Id)) return false;

                // The copy to delete is the one the saved note names: the intake may have downloaded
                // the recording again, under a moved workspace, while it was out.
                localPath = current.Attachments.First(attachment => attachment.Id == recording.Id).LocalPath ?? localPath;

                var sections = Sections(current.BodyMd, transcript);
                try
                {
                    if (!await WriteAsync(current, recording.Id, sections, cancellationToken).ConfigureAwait(false)) return false;
                }
                catch (Exception failure) when (IsFileFailure(failure))
                {
                    // Counted, then thrown on as before: the caller logs it, and the sha256 is not
                    // marked transcribed, so the next take-up sends the file again.
                    await CountFailureAsync(records, recording, SaveFailedReason, cancellationToken).ConfigureAwait(false);
                    throw;
                }

                await records.SaveAsync(
                    new InboxTranscriptionRecordDto(recording.Sha256, noteId, recording.Id, sections, clock.GetUtcNow()),
                    cancellationToken).ConfigureAwait(false);

                // Best effort: the recording is written and recorded, which is what keeps it from
                // being sent again; a failure record left behind is hidden from Settings by the
                // success after it, and a later one replaces it.
                try
                {
                    await records.ClearFailureAsync(recording.Sha256, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception failure) when (IsFileFailure(failure))
                {
                    LogFailureRecordUnwritable(_logger, failure, recording.Id);
                }

                await RemoveLocalCopyAsync(localPath, recording.Id, noteId, cancellationToken).ConfigureAwait(false);

                LogWritten(_logger, recording.Id, noteId);
                return true;
            }
        }

        /// <summary>Deletes the recording's copy on this machine once the note does not name it.
        /// Best effort, for the reason clearing the failure record is: the transcript is written and
        /// recorded, and a file left behind costs disk space, not a second transcription.</summary>
        private async Task RemoveLocalCopyAsync(string? localPath, Guid recordingId, Guid noteId, CancellationToken cancellationToken)
        {
            if (files is null || string.IsNullOrWhiteSpace(localPath)) return;

            try
            {
                await files.RemoveFileAsync(localPath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure) when (IsFileFailure(failure))
            {
                LogLocalCopyUndeletable(_logger, failure, recordingId, noteId);
            }
        }

        internal const string UnreadableReason = "The recording could not be read on this machine.";

        internal const string SaveFailedReason = "The note could not be saved with its transcript.";

        private static bool IsFileFailure(Exception failure) => failure is IOException or UnauthorizedAccessException;

        /// <summary>Counts one attempt, never throwing: a failure store that cannot be written
        /// must not turn a failed attempt into a different outcome, or replace the exception the
        /// save threw.</summary>
        private async Task CountFailureAsync(IInboxTranscriptionRecords records, InboxAttachment recording, string reason, CancellationToken cancellationToken)
        {
            try
            {
                await records.CountFailureAsync(recording.Sha256, reason, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure) when (IsFileFailure(failure))
            {
                LogFailureRecordUnwritable(_logger, failure, recording.Id);
            }
        }

        private async Task<bool> WriteAsync(Guid noteId, Guid recordingId, string sections, CancellationToken cancellationToken)
        {
            var current = await items.GetAsync(noteId, cancellationToken).ConfigureAwait(false);
            return current is not null && await WriteAsync(current, recordingId, sections, cancellationToken).ConfigureAwait(false);
        }

        private async Task<bool> WriteAsync(InboxItem note, Guid recordingId, string sections, CancellationToken cancellationToken)
        {
            var appended = note.AppendTranscript(recordingId, sections, clock.GetUtcNow()) switch
            {
                Ok<bool> changed => changed.Value,
                Failure => false,
            };
            if (!appended) return false;

            await items.SaveAsync(note, cancellationToken).ConfigureAwait(false);
            return true;
        }

        /// <summary>The two sections for one recording, numbered after the transcripts the body
        /// already holds, so a rolled-over recording's second file reads as part 2.</summary>
        internal static string Sections(string body, InboxRecordingTranscriptDto transcript)
        {
            var part = TranscriptHeading().Matches(body).Count + 1;
            var suffix = part == 1 ? string.Empty : $" (part {part})";

            return $"## Transcript{suffix}\n\n{transcript.TranscriptMd.Trim()}\n\n## Summary{suffix}\n\n{transcript.SummaryMd.Trim()}";
        }

        [GeneratedRegex(@"^## Transcript( \(part \d+\))?[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
        private static partial Regex TranscriptHeading();

        [LoggerMessage(Level = LogLevel.Information, Message = "Wrote the transcript of recording {AttachmentId} onto note {NoteId} and removed the recording.")]
        private static partial void LogWritten(ILogger logger, Guid attachmentId, Guid noteId);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not transcribe recording {AttachmentId} of note {NoteId} ({Code}); it stays on the note and is tried again.")]
        private static partial void LogFailed(ILogger logger, Guid attachmentId, Guid noteId, string code);

        [LoggerMessage(Level = LogLevel.Warning, Message = "The failed attempts at recording {AttachmentId} could not be written; its attempt count is not current.")]
        private static partial void LogFailureRecordUnwritable(ILogger logger, Exception exception, Guid attachmentId);

        [LoggerMessage(Level = LogLevel.Warning, Message = "The local copy of recording {AttachmentId} of note {NoteId} could not be deleted; its transcript is written and it is not sent again.")]
        private static partial void LogLocalCopyUndeletable(ILogger logger, Exception exception, Guid attachmentId, Guid noteId);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Recording {AttachmentId} of note {NoteId} is marked downloaded but could not be read.")]
        private static partial void LogUnreadable(ILogger logger, Guid attachmentId, Guid noteId);
    }
}
