namespace Backlog.Infrastructure.AzureFoundry;

/// <summary>
/// A recorded AAC file as the parts the transcription deployment is sent (local ADR 0049
/// §3), whatever its framing: an ADTS stream through <see cref="AdtsRemuxer"/>, an M4A
/// file — classic or fragmented — through <see cref="Mp4AacReader"/> and
/// <see cref="AacRemuxer"/>. Bytes in, parts out; what the parts are for is the caller's.
/// </summary>
public static class AacRecordingParts
{
    /// <summary>The file's parts; none and a reason instead when it cannot be read as AAC.
    /// An empty file has no parts and no reason.</summary>
    public static IReadOnlyList<RemuxedPart> Split(ReadOnlySpan<byte> audio, out string? unreadable)
    {
        unreadable = null;
        if (audio.IsEmpty) return [];

        if (AdtsRemuxer.LooksLikeAdts(audio)) return AdtsRemuxer.Remux(audio);

        // Already a container (audio/mp4, audio/x-m4a): its frames go through the same cut.
        if (!Mp4AacReader.TryRead(audio, out var track, out unreadable)) return [];
        return AacRemuxer.Remux(audio, track);
    }
}
