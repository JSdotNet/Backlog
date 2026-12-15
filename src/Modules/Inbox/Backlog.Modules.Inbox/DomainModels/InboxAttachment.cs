using System.Globalization;
using Backlog.SharedKernel.Domain;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.DomainModels;

/// <summary>
/// One file an inbox item arrived with, and whether this machine has it.
/// <para>
/// Two halves with two lifetimes. The first five members are what the capture
/// said — the id the phone minted, the name, the type, the size and the digest
/// (local ADR 0014 §The capture document) — and they never change once the item
/// has recorded them. The last three are this desktop's own bookkeeping about
/// the local copy, and change on every fetch: a file is downloaded, or it is not
/// and the last attempt's reason is kept.
/// </para>
/// <para>
/// A value object, so a change is a new instance the aggregate swaps in; the
/// aggregate is the only thing that does, through
/// <see cref="InboxItem.MarkAttachmentDownloaded"/> and
/// <see cref="InboxItem.MarkAttachmentFailed"/>.
/// </para>
/// </summary>
public sealed record InboxAttachment : IValueObject
{
    private InboxAttachment(
        Guid id,
        string name,
        string contentType,
        long sizeBytes,
        string sha256,
        string? localPath,
        DateTimeOffset? downloadedAt,
        string? lastError)
    {
        Id = id;
        Name = name;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        LocalPath = localPath;
        DownloadedAt = downloadedAt;
        LastError = lastError;
    }

    public Guid Id { get; }

    /// <summary>The name the capture gave the file — what the row shows, and the
    /// basis of the name it is written under.</summary>
    public string Name { get; }

    public string ContentType { get; }

    public long SizeBytes { get; }

    /// <summary>Lowercase hex digest of the bytes, which a fetched file must
    /// match before it is kept.</summary>
    public string Sha256 { get; }

    /// <summary>Where the file is on this machine; null until it is.</summary>
    public string? LocalPath { get; }

    public DateTimeOffset? DownloadedAt { get; }

    /// <summary>Why the last fetch failed, or null when none has — including
    /// when none has been tried yet.</summary>
    public string? LastError { get; }

    /// <summary>On this machine: a path and the instant it was written, together.</summary>
    public bool IsDownloaded => LocalPath is not null && DownloadedAt is not null;

    /// <summary>Recorded and never fetched — the one state a replayed page may
    /// still fetch in; a failed file waits for a person's Retry.</summary>
    public bool IsWaiting => !IsDownloaded && LastError is null;

    /// <summary>A picture, by its declared type — the one question the pane and
    /// the kind detector ask of a file.</summary>
    public bool IsImage => ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The name the phone's recorder gives a file a killed app left behind.</summary>
    /// <remarks>Restates <c>RecordingNames.Interrupted</c> in <c>Backlog.Mobile.UI</c>, which
    /// the Inbox cannot reference; the two must stay equal.</remarks>
    internal const string InterruptedRecordingName = "Recording (interrupted)";

    /// <summary>How every other name the phone's recorder gives starts: "Recording · 12:34",
    /// "Recording · part 2 · 1:02:03" (<c>RecordingNames.Part</c>).</summary>
    internal const string RecordingNamePrefix = "Recording · ";

    /// <summary>Whether this is a meeting recording the app made: a name the recorder gives
    /// and one of the audio types local ADR 0048 lets a note carry. Only these are
    /// transcribed and removed (local ADR 0049 §1); an audio file a person picks keeps its
    /// own name, so it stays on the note as any file does.</summary>
    public bool IsRecording =>
        (string.Equals(Name, InterruptedRecordingName, StringComparison.Ordinal) || Name.StartsWith(RecordingNamePrefix, StringComparison.Ordinal))
        && ContentType.Trim().ToLowerInvariant() is "audio/aac" or "audio/mp4" or "audio/x-m4a";

    /// <summary>
    /// The file as a capture names it, waiting for its first fetch. Refuses what
    /// no fetch could ever honour: an empty id, a negative size, a digest that is
    /// not 64 hex characters. A blank name reads as the id, and a blank type as
    /// <c>application/octet-stream</c>, because a file with no name is still a
    /// file somebody sent.
    /// </summary>
    public static InboxAttachment Named(Guid id, string? name, string? contentType, long sizeBytes, string? sha256)
    {
        var digest = (sha256 ?? string.Empty).Trim().ToLowerInvariant();
        var verdict = UnfetchableFileIsRefused.Enforce((id, sizeBytes, digest));
        if (verdict is Error refused)
            throw new ArgumentException(refused.Message, nameof(sha256));
        if (verdict is Failure { Error: var firstRefused })
            throw new ArgumentException(firstRefused.Message, nameof(sha256));

        var named = new NamedFile(id, name?.Trim() ?? string.Empty, contentType?.Trim() ?? string.Empty);
        NamelessFileIsStillAFile.Apply(named, 0, static (file, _) =>
        {
            if (file.Name.Length == 0) file.Name = file.Id.ToString("D", CultureInfo.InvariantCulture);
            if (file.ContentType.Length == 0) file.ContentType = "application/octet-stream";
        });

        return new(
            id,
            named.Name,
            named.ContentType,
            sizeBytes,
            digest,
            localPath: null,
            downloadedAt: null,
            lastError: null);
    }

    /// <summary>
    /// A file named with an empty id, a negative size, or a sha256 that is not 64 hex characters
    /// is refused: no fetch could ask for it or check the bytes it got back (local ADR 0079).
    /// </summary>
    public static readonly Guard<(Guid Id, long SizeBytes, string Sha256)> UnfetchableFileIsRefused =
        Rule.Guard<(Guid Id, long SizeBytes, string Sha256)>(
            "inbox.item.unfetchable-file-is-refused",
            file => file.Id != Guid.Empty
                && file.SizeBytes >= 0
                && file.Sha256.Length == 64
                && file.Sha256.All(char.IsAsciiHexDigit),
            file => file.Id == Guid.Empty ? "An attachment needs an id."
                : file.SizeBytes < 0 ? "An attachment's size cannot be negative."
                : "An attachment's sha256 must be 64 hex characters.");

    /// <summary>A file with a blank name takes its id as its name, and one with a blank content type <c>application/octet-stream</c>.</summary>
    public static readonly Effect NamelessFileIsStillAFile = Rule.Effect("inbox.item.nameless-file-is-still-a-file");

    /// <summary>The name and type a capture gave a file, while <see cref="Named"/> settles them.</summary>
    private sealed class NamedFile(Guid id, string name, string contentType)
    {
        public Guid Id { get; } = id;

        public string Name { get; set; } = name;

        public string ContentType { get; set; } = contentType;
    }

    /// <summary>A stored row, as it was written. No rule, for the reason
    /// <see cref="InboxItem.LoadTags"/> gives none.</summary>
    public static InboxAttachment Load(
        Guid id,
        string name,
        string contentType,
        long sizeBytes,
        string sha256,
        string? localPath,
        DateTimeOffset? downloadedAt,
        string? lastError) =>
        new(id, name, contentType, sizeBytes, sha256, localPath, downloadedAt, lastError);

    // The capture's five members are copied unchanged by every step below; the
    // local copy and the error are cleared by the aggregate's
    // InboxItemRules.FileIsHereOrNot, which is what keeps them apart.

    internal InboxAttachment Downloaded(string localPath, DateTimeOffset at) =>
        new(Id, Name, ContentType, SizeBytes, Sha256, localPath, at, LastError);

    internal InboxAttachment Failed(string error) =>
        new(Id, Name, ContentType, SizeBytes, Sha256, LocalPath, DownloadedAt, error);

    internal InboxAttachment WithoutError() =>
        new(Id, Name, ContentType, SizeBytes, Sha256, LocalPath, DownloadedAt, lastError: null);

    internal InboxAttachment WithoutLocalCopy() =>
        new(Id, Name, ContentType, SizeBytes, Sha256, localPath: null, downloadedAt: null, LastError);
}
