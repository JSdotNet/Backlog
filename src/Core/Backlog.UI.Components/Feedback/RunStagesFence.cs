using System.Text.RegularExpressions;

namespace Backlog.UI.Components.Feedback;

/// <summary>One stage of a run as a <c>run-stages</c> fence states it.</summary>
/// <param name="Name">The stage's name.</param>
/// <param name="Tone">How it ended, as the step is drawn.</param>
/// <param name="Status">How it ended, in words.</param>
/// <param name="Output">What it reported: one line of inline Markdown.</param>
public sealed record RunStage(string Name, FlowStepTone Tone, string Status, string Output)
{
    /// <summary>Whether the stage needs the reader before they ask for it: it stopped, or it
    /// left no evidence.</summary>
    public bool NeedsAttention =>
        Tone is FlowStepTone.Blocked || string.Equals(Output, RunStagesFence.NoEvidence, StringComparison.Ordinal);
}

/// <summary>
/// Reads the fence a delivery run's approval question lists its earlier stages in: language
/// <c>run-stages</c>, and one line <c>Name · done|skipped|blocked: output</c> per stage. The
/// Sessions module writes it (<c>ValidationQuestions</c>); this library references no module, so
/// the language and the line shape are the whole contract between the two, and
/// <c>RunStagesContractTests</c> holds them together.
/// </summary>
public static partial class RunStagesFence
{
    /// <summary>The fence's language.</summary>
    public const string Language = "run-stages";

    /// <summary>What a stage that sent no output says instead.</summary>
    public const string NoEvidence = "No evidence was reported.";

    /// <summary>The stages in a fence, in the order written. Empty when the fence is in another
    /// language, holds no line, or holds one line that is not a stage: the caller then shows the
    /// text as written, so nothing is lost.</summary>
    public static IReadOnlyList<RunStage> Parse(string? language, string? text)
    {
        if (!string.Equals(language?.Trim(), Language, StringComparison.OrdinalIgnoreCase)) return [];

        var stages = new List<RunStage>();

        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (StageLine().Match(line) is not { Success: true } stage) return [];

            var (tone, status) = stage.Groups["status"].Value switch
            {
                "done" => (FlowStepTone.Done, "Done"),
                "skipped" => (FlowStepTone.Skipped, "Skipped"),
                _ => (FlowStepTone.Blocked, "Blocked")
            };

            stages.Add(new RunStage(stage.Groups["name"].Value, tone, status, stage.Groups["output"].Value));
        }

        return stages;
    }

    [GeneratedRegex("^(?<name>.+?) · (?<status>done|skipped|blocked): (?<output>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex StageLine();
}
