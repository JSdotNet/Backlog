namespace Backlog.Infrastructure.AzureFoundry.UnitTests;

/// <summary>
/// A recorded file as the parts the transcription deployment is sent, whatever its framing
/// (local ADR 0049 §3): a file that cannot be read as AAC answers no parts and a reason,
/// never an exception.
/// </summary>
public sealed class AacRecordingPartsTests
{
    [Fact]
    public void An_empty_file_has_no_parts_and_no_reason()
    {
        var parts = AacRecordingParts.Split([], out var unreadable);

        Assert.Empty(parts);
        Assert.Null(unreadable);
    }

    [Fact]
    public void An_m4a_whose_frame_outlasts_a_part_answers_a_reason_instead_of_throwing()
    {
        var m4a = Mp4AacReaderTests.Classic(delta: 0xFFFF_FFFF, chunkOffset: null);

        var parts = AacRecordingParts.Split(m4a, out var unreadable);

        Assert.Empty(parts);
        Assert.Equal(Mp4AacReader.NotMp4, unreadable);
    }

    [Fact]
    public void A_readable_m4a_is_cut_into_parts()
    {
        var m4a = Mp4AacReaderTests.Classic(delta: 1024, chunkOffset: null);

        var parts = AacRecordingParts.Split(m4a, out var unreadable);

        Assert.Null(unreadable);
        Assert.NotEmpty(parts);
    }
}
