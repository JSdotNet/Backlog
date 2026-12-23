namespace Backlog.Infrastructure.FileSystem.UnitTests;

/// <summary>
/// The backup uploads its copy through GitHub's Contents API, base64-encoded, and
/// GitHub refuses a file past 100 MiB. So the warning measures the encoded upload,
/// not the copy, and starts above 80 MiB of it (local ADR 0086 §11).
/// </summary>
public sealed class BackupUploadLimitTests
{
    private const long MiB = 1024 * 1024;

    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(1L, 4L)]
    [InlineData(2L, 4L)]
    [InlineData(3L, 4L)]
    [InlineData(4L, 8L)]
    [InlineData(60L * MiB, 80L * MiB)]
    public void The_encoded_size_is_four_bytes_per_started_three(long copyBytes, long encoded) =>
        Assert.Equal(encoded, BackupUploadLimit.EncodedBytes(copyBytes));

    [Fact]
    public void The_limits_are_GitHubs_100_MiB_and_a_warning_above_80_MiB_encoded()
    {
        Assert.Equal(100L * MiB, BackupUploadLimit.GitHubFileLimitBytes);
        Assert.Equal(80L * MiB, BackupUploadLimit.WarnAboveEncodedBytes);
    }

    /// <summary>A 60 MiB copy encodes to exactly 80 MiB, which is not past the
    /// threshold; one byte more starts a fourth group and is.</summary>
    [Theory]
    [InlineData(60L * MiB, false)]
    [InlineData((60L * MiB) + 1, true)]
    [InlineData(80L * MiB, true)]
    [InlineData(50L * MiB, false)]
    public void A_copy_is_near_the_limit_once_its_encoded_upload_is_past_80_MiB(long copyBytes, bool near) =>
        Assert.Equal(near, BackupUploadLimit.IsNearLimit(copyBytes));
}
