using Backlog.Infrastructure.Claude.Transcripts;

namespace Backlog.Infrastructure.Claude.UnitTests;

/// <summary>
/// What the facts fold reports about a session's context: the reading on a complete pass,
/// and none on a pass that was cut short.
/// </summary>
public sealed class ClaudeTranscriptFactsParserTests
{
    private const string Line =
        """{"type":"assistant","isSidechain":false,"message":{"id":"m1","model":"claude-opus-5-5","usage":{"input_tokens":10,"output_tokens":1,"cache_creation_input_tokens":20,"cache_read_input_tokens":300}}}""";

    /// <summary>A complete pass carries the context reading the work established.</summary>
    [Fact]
    public void A_complete_pass_carries_the_context_reading()
    {
        var parser = new ClaudeTranscriptFactsParser();
        parser.Observe(Line);

        Assert.Equal(new ClaudeContextReading(330, 330), parser.Facts().Context);
    }

    /// <summary>A read cut short is not a reading: the context it saw so far is left out.</summary>
    [Fact]
    public void An_interrupted_pass_carries_no_context_reading()
    {
        var parser = new ClaudeTranscriptFactsParser();
        parser.Observe(Line);

        Assert.Null(parser.Interrupted().Context);
    }
}
