using Backlog.Infrastructure.Claude.Transcripts;

namespace Backlog.Infrastructure.Claude.UnitTests;

/// <summary>
/// What a Claude transcript says about a session's work, over lines in the shapes Claude
/// really writes them.
/// </summary>
public sealed class ClaudeTranscriptWorkTests
{
    /// <summary>A <c>pr-link</c> line is a pull request the session linked; the same link
    /// written again is the same pull request, dated by its first line.</summary>
    [Fact]
    public void Pull_request_links_are_read_once_each()
    {
        var work = Observed(
            """{"type":"pr-link","sessionId":"s","prNumber":142,"prUrl":"https://github.com/JSdotNet/ai-plugins/pull/142","prRepository":"JSdotNet/ai-plugins","timestamp":"2026-09-14T19:58:28.742Z"}""",
            """{"type":"pr-link","sessionId":"s","prNumber":142,"prUrl":"https://github.com/JSdotNet/ai-plugins/pull/142","prRepository":"JSdotNet/ai-plugins","timestamp":"2026-09-15T08:00:00.000Z"}""",
            """{"type":"pr-link","sessionId":"s","prNumber":"not a number","prUrl":"https://x","prRepository":"a/b"}""");

        var pr = Assert.Single(work.PullRequests);
        Assert.Equal(new ClaudePullRequestLink("JSdotNet/ai-plugins", 142, "https://github.com/JSdotNet/ai-plugins/pull/142", DateTimeOffset.Parse("2026-09-14T19:58:28.742Z")), pr);
    }

    /// <summary>Usage is summed once per message and per model: the lines of one message
    /// repeat its usage, a sidechain's spend is its own agent's, and a synthetic line is
    /// bookkeeping.</summary>
    [Fact]
    public void Tokens_are_summed_per_message_and_per_model()
    {
        var work = Observed(
            Assistant("m1", "claude-opus-5-5", input: 10, output: 100),
            Assistant("m1", "claude-opus-5-5", input: 10, output: 100),
            Assistant("m2", "claude-opus-5-5", input: 5, output: 50, cacheRead: 1000),
            Assistant("m3", "claude-sonnet-5", input: 1, output: 2),
            Assistant("m4", "claude-sonnet-5", input: 999, output: 999, sidechain: true),
            Assistant("m5", "<synthetic>", input: 0, output: 0));

        Assert.Equal(
            [
                new ClaudeModelUsage("claude-opus-5-5", 15, 150, 0, 1000),
                new ClaudeModelUsage("claude-sonnet-5", 1, 2, 0, 0)
            ],
            work.ModelUsage);
    }

    /// <summary>The entrypoint is the first one a line names.</summary>
    [Fact]
    public void The_entrypoint_is_the_first_named()
    {
        var work = Observed(
            """{"type":"user","entrypoint":"claude-desktop","sessionId":"s"}""",
            """{"type":"user","entrypoint":"cli","sessionId":"s"}""");

        Assert.Equal("claude-desktop", work.Entrypoint);
    }

    /// <summary>The context now is the last main-chain message's input plus cache read plus
    /// cache creation; a message's lines count once at their last usage, and sidechain and
    /// synthetic messages are not the session's context. The peak is the fullest message.</summary>
    [Fact]
    public void The_context_is_the_last_main_chain_message_and_the_peak_its_fullest()
    {
        var work = Observed(
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 1000, cacheCreation: 200),
            Assistant("m2", "claude-opus-5-5", input: 5, output: 1, cacheRead: 5000, cacheCreation: 300),
            Assistant("m3", "claude-opus-5-5", input: 7, output: 1, cacheRead: 4000, cacheCreation: 100),
            Assistant("m3", "claude-opus-5-5", input: 8, output: 9, cacheRead: 4000, cacheCreation: 100),
            Assistant("m4", "claude-sonnet-5", input: 90_000, output: 1, sidechain: true),
            Assistant("m5", "<synthetic>", input: 0, output: 0));

        var context = Assert.IsType<ClaudeContextReading>(work.Context);
        Assert.Equal(4108, context.CurrentTokens);
        Assert.Equal(5305, context.PeakTokens);
        Assert.Equal(0, context.Compactions);
        Assert.Null(context.LastCompactionTrigger);
        Assert.Null(context.LastCompactionPreTokens);
    }

    /// <summary>A transcript with no main-chain usage has no context reading — never one
    /// of zero.</summary>
    [Fact]
    public void No_main_chain_usage_is_no_context_reading()
    {
        var work = Observed(
            """{"type":"user","entrypoint":"cli","sessionId":"s"}""",
            Assistant("m4", "claude-sonnet-5", input: 90_000, output: 1, sidechain: true),
            Assistant("m5", "<synthetic>", input: 0, output: 0));

        Assert.Null(work.Context);
    }

    /// <summary>A <c>compact_boundary</c> line is one compaction, with its trigger and the size
    /// before it; the context after it is the next message's, not the compacted one's.</summary>
    [Fact]
    public void Compactions_are_counted_and_the_context_after_one_is_the_next_message()
    {
        var work = Observed(
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 200_000),
            Boundary("manual", 150_000),
            Assistant("m2", "claude-opus-5-5", input: 10, output: 1, cacheRead: 230_000),
            Boundary("auto", 235_302),
            Boundary("auto", 999_999, sidechain: true),
            Assistant("m3", "claude-opus-5-5", input: 5, output: 1, cacheRead: 27_000, cacheCreation: 381));

        var context = Assert.IsType<ClaudeContextReading>(work.Context);
        Assert.Equal(27_386, context.CurrentTokens);
        Assert.Equal(230_010, context.PeakTokens);
        Assert.Equal(2, context.Compactions);
        Assert.Equal("auto", context.LastCompactionTrigger);
        Assert.Equal(235_302, context.LastCompactionPreTokens);
    }

    /// <summary>A read resumed from a clone gives the same reading as one pass, and leaves
    /// the original as it was.</summary>
    [Fact]
    public void A_resumed_read_gives_the_same_context_as_one_pass()
    {
        string[] lines =
        [
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 9000),
            Boundary("auto", 9010),
            Assistant("m2", "claude-opus-5-5", input: 3, output: 1, cacheRead: 100),
            Assistant("m2", "claude-opus-5-5", input: 4, output: 1, cacheRead: 100)
        ];

        var whole = Observed(lines);

        var first = Observed(lines[..3]);
        var before = first.Context;
        var resumed = first.Clone();
        foreach (var line in lines[3..]) resumed.Observe(line);

        Assert.Equal(whole.Context, resumed.Context);
        Assert.Equal(before, first.Context);
        Assert.Equal(103, before!.CurrentTokens);
        Assert.Equal(104, resumed.Context!.CurrentTokens);
    }

    /// <summary>A transcript that ends on a compaction is not as full as the message before
    /// it: the context now is the size the boundary says it was compacted to, and the peak
    /// stays the fullest message's.</summary>
    [Fact]
    public void A_transcript_ending_on_a_compaction_reads_the_compacted_size_as_now()
    {
        var work = Observed(
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 230_000),
            Boundary("auto", 230_010, postTokens: 21_474),
            Boundary("auto", 999_999, sidechain: true, postTokens: 1));

        var context = Assert.IsType<ClaudeContextReading>(work.Context);
        Assert.Equal(21_474, context.CurrentTokens);
        Assert.Equal(230_010, context.PeakTokens);
        Assert.Equal(1, context.Compactions);
    }

    /// <summary>A trailing compaction that states no size after it leaves the context now
    /// unknown — never the size before it — while the peak and the compaction stand.</summary>
    [Fact]
    public void A_trailing_compaction_with_no_size_after_it_leaves_now_unknown()
    {
        var work = Observed(
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 230_000),
            Boundary("manual", 230_010, postTokens: null));

        var context = Assert.IsType<ClaudeContextReading>(work.Context);
        Assert.Null(context.CurrentTokens);
        Assert.Equal(230_010, context.PeakTokens);
        Assert.Equal("manual", context.LastCompactionTrigger);
    }

    /// <summary>A read resumed after a trailing compaction carries it, and the next message
    /// replaces the compacted size as the context now.</summary>
    [Fact]
    public void A_read_resumed_after_a_trailing_compaction_carries_it_until_the_next_message()
    {
        string[] lines =
        [
            Assistant("m1", "claude-opus-5-5", input: 10, output: 1, cacheRead: 230_000),
            Boundary("auto", 230_010, postTokens: 21_474),
            Assistant("m2", "claude-opus-5-5", input: 6, output: 1, cacheRead: 22_000)
        ];

        var first = Observed(lines[..2]);
        var resumedEmpty = first.Clone();
        Assert.Equal(21_474, resumedEmpty.Context!.CurrentTokens);

        var resumed = first.Clone();
        resumed.Observe(lines[2]);

        Assert.Equal(Observed(lines).Context, resumed.Context);
        Assert.Equal(22_006, resumed.Context!.CurrentTokens);
        Assert.Equal(21_474, first.Context!.CurrentTokens);
    }

    private static ClaudeTranscriptWork Observed(params string[] lines)
    {
        var work = new ClaudeTranscriptWork();

        foreach (var line in lines) work.Observe(line);

        return work;
    }

    private static string Assistant(string id, string model, long input, long output, long cacheRead = 0, bool sidechain = false, long cacheCreation = 0) =>
        $$"""{"type":"assistant","isSidechain":{{(sidechain ? "true" : "false")}},"message":{"id":"{{id}}","model":"{{model}}","usage":{"input_tokens":{{input}},"output_tokens":{{output}},"cache_creation_input_tokens":{{cacheCreation}},"cache_read_input_tokens":{{cacheRead}}""" + "}}}";

    private static string Boundary(string trigger, long preTokens, bool sidechain = false, long? postTokens = 27381) =>
        $$"""{"parentUuid":null,"isSidechain":{{(sidechain ? "true" : "false")}},"type":"system","subtype":"compact_boundary","content":"Conversation compacted","level":"info","compactMetadata":{"trigger":"{{trigger}}","preTokens":{{preTokens}}""" + (postTokens is { } post ? $",\"postTokens\":{post}" : "") + "}}";
}
