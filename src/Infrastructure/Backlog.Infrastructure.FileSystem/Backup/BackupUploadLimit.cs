namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// How close a backup is to the size GitHub refuses (local ADR 0010, local ADR 0071 §6).
/// <para>
/// A backup commits its copy through GitHub's Contents API, which carries the file
/// base64-encoded, so what GitHub receives is four bytes for every three started bytes of
/// the copy. GitHub blocks a file over 100 MiB. The Backup card warns once the encoded
/// upload is past <see cref="WarnAboveEncodedBytes"/>, which leaves room for weeks of
/// growth before backups start to fail.
/// </para>
/// </summary>
public static class BackupUploadLimit
{
    /// <summary>The file size GitHub refuses past: 100 MiB.</summary>
    public const long GitHubFileLimitBytes = 100L * 1024 * 1024;

    /// <summary>The encoded upload size above which the Backup card warns: 80 MiB.</summary>
    public const long WarnAboveEncodedBytes = 80L * 1024 * 1024;

    /// <summary>The base64 size of a copy of <paramref name="copyBytes"/>:
    /// 4·⌈n/3⌉.</summary>
    public static long EncodedBytes(long copyBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(copyBytes);
        return 4 * ((copyBytes + 2) / 3);
    }

    /// <summary>Whether a copy of <paramref name="copyBytes"/> uploads as more than
    /// <see cref="WarnAboveEncodedBytes"/>.</summary>
    public static bool IsNearLimit(long copyBytes) => EncodedBytes(copyBytes) > WarnAboveEncodedBytes;
}
