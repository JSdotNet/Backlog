using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.UI;

/// <summary>Which file set a value a step's run uses.</summary>
public enum FactorySettingSource
{
    /// <summary>Neither file: delivery's own default.</summary>
    None,

    /// <summary>The step itself, in <c>.devbook/factory.json</c>.</summary>
    FactoryFile,

    /// <summary>The phase map, in <c>.devbook/config.json</c>.</summary>
    StackConfig,
}

/// <summary>What runs a step.</summary>
public enum FactoryRunnerState
{
    Agent,
    Skill,

    /// <summary>The run's own session, with no agent and no skill named.</summary>
    InSession,

    /// <summary>An agent of its own that neither file names.</summary>
    DefaultAgent,

    /// <summary>The session of the step before it, on that step's settings.</summary>
    StepBefore,

    /// <summary>The phase map could not be read and the step names no runner itself.</summary>
    NotKnown,
}

/// <summary>Whether a step set <c>continue</c> runs in the session of the step before it.</summary>
public enum FactorySharing
{
    /// <summary>The step is not set <c>continue</c>.</summary>
    NotAsked,

    Shared,

    /// <summary>It resolves to another agent, model or effort, so it takes its own turn.</summary>
    OwnTurn,

    /// <summary>The phase map could not be read, so the two cannot be compared.</summary>
    NotKnown,
}

/// <summary>One value a run uses, as the page words it, and the file that set it.</summary>
public sealed record FactoryRunValue(string Text, FactorySettingSource Source = FactorySettingSource.None)
{
    public bool IsSet => Source != FactorySettingSource.None;

    /// <summary>The text, then the file that set it when one did.</summary>
    public string WithSource => IsSet ? $"{Text} {From(Source)}" : Text;

    /// <summary>"from config.json", or null for a value no file set.</summary>
    public static string? From(FactorySettingSource source) => source switch
    {
        FactorySettingSource.FactoryFile => "from " + Path.GetFileName(FactoryConfigurationFile.Path),
        FactorySettingSource.StackConfig => "from " + Path.GetFileName(FactoryConfigurationFile.StackConfigPath),
        _ => null,
    };
}

/// <summary>What one run of a step uses.</summary>
/// <param name="State">What runs it.</param>
/// <param name="Runner">The agent, the skill as its slash command, or the words for neither.</param>
/// <param name="Model">The model it is set to, which a step in the run's session does not use.</param>
/// <param name="Effort">The effort it is set to, which a step in the run's session does not use.</param>
/// <param name="InSession">Whether it runs in the run's own session, a skill's step included.</param>
public sealed record FactoryRun(
    FactoryRunnerState State,
    FactoryRunValue Runner,
    FactoryRunValue Model,
    FactoryRunValue Effort,
    bool InSession = false)
{
    /// <summary>Everything a file set and the run uses, in one line.</summary>
    public string Describe()
    {
        var parts = new List<string> { Runner.WithSource };
        if (InSession && State == FactoryRunnerState.Skill) parts.Add(FactoryStepRun.SessionText);
        if (Uses(Model)) parts.Add("model " + Model.WithSource);
        if (Uses(Effort)) parts.Add("effort " + Effort.WithSource);
        return string.Join(", ", parts);
    }

    /// <summary>Whether a file set <paramref name="value"/> and the run uses it.</summary>
    internal bool Uses(FactoryRunValue value) => value.IsSet && !InSession;
}

/// <summary>One line of the panel's readout: a field, the area or flow the value is for when they
/// differ, and the file that set it.</summary>
public sealed record FactoryRunLine(string Field, string? For, string Text, string? From);

/// <summary>
/// What a run uses for a step, as its card, its panel and the Grid word it: one
/// <see cref="FactoryRun"/>, or one per area or flow when those differ.
/// </summary>
/// <param name="Runs">Each way the step runs, with the area or flow it is for; the name is null
/// when there is only one.</param>
/// <param name="VariesBy">What the runs differ by: "area" or "flow".</param>
/// <param name="Sharing">Whether it runs in the session of the step before it.</param>
public sealed record FactoryStepRun(
    IReadOnlyList<(string? For, FactoryRun Run)> Runs,
    string VariesBy,
    FactorySharing Sharing = FactorySharing.NotAsked)
{
    public const string SessionText = "in the run's session";

    /// <summary>The runner on the card and in the Grid: "by area" or "by flow" when it differs.</summary>
    public string RunnerText => TextOf(run => run.Runner.Text);

    /// <summary>The model the run uses, or the words for one no file sets.</summary>
    public string ModelText => TextOf(run => Used(run, run.Model));

    /// <summary>The effort the run uses, or the words for one no file sets.</summary>
    public string EffortText => TextOf(run => Used(run, run.Effort));

    /// <summary>What runs the step, or null when it differs by area or flow.</summary>
    public FactoryRunnerState? State => Same(run => (run.State, run.Runner.Text)) ? Runs[0].Run.State : null;

    /// <summary>Whether every run of it is in the run's own session.</summary>
    public bool InSession => Runs.All(entry => entry.Run.InSession);

    /// <summary>Whether <see cref="RunnerText"/> is something a file set, rather than what
    /// applies when none does.</summary>
    public bool RunnerIsSet => Runs.Any(entry => entry.Run.Runner.IsSet);

    /// <summary>The model and effort a file set and the run uses, as "opus · high"; empty for
    /// neither.</summary>
    public string TuneText
    {
        get
        {
            var parts = new List<string>();
            foreach (var value in (Func<FactoryRun, FactoryRunValue>[])[run => run.Model, run => run.Effort])
            {
                if (!Runs.Any(entry => entry.Run.Uses(value(entry.Run)))) continue;
                if (Same(run => Used(run, value(run)))) parts.Add(Used(Runs[0].Run, value(Runs[0].Run)));
                else if (State is not null) parts.Add(Varied);
            }

            return string.Join(" · ", parts.Distinct());
        }
    }

    /// <summary>The file, or both, behind what the card shows; null when neither set any of it.</summary>
    public string? SourceText
    {
        get
        {
            var sources = Runs
                .SelectMany(entry => new[] { entry.Run.Model, entry.Run.Effort }.Where(entry.Run.Uses).Prepend(entry.Run.Runner))
                .Where(value => value.IsSet)
                .Select(value => value.Source)
                .Distinct()
                .ToList();
            return sources.Count > 1 ? "from both files" : FactoryRunValue.From(sources.FirstOrDefault());
        }
    }

    /// <summary>Every run in one line, each named by its area or flow: the card's title and what a
    /// screen reader hears.</summary>
    public string Detail => string.Join("; ", Runs.Select(entry =>
        entry.For is null ? entry.Run.Describe() : $"{entry.For}: {entry.Run.Describe()}"));

    /// <summary>The panel's readout: a line per field, or one per area where the field differs.</summary>
    public IReadOnlyList<FactoryRunLine> Lines()
    {
        var lines = new List<FactoryRunLine>();
        Add("Runs", run => run.Runner, run => run.InSession && run.State == FactoryRunnerState.Skill ? $"{run.Runner.Text}, {SessionText}" : run.Runner.Text);
        Add("Model", run => run.Model, run => Tuned(run, run.Model));
        Add("Effort", run => run.Effort, run => Tuned(run, run.Effort));
        return lines;

        static string Tuned(FactoryRun run, FactoryRunValue value) =>
            run.InSession && value.IsSet ? value.Text + ", not used" : value.Text;

        void Add(string field, Func<FactoryRun, FactoryRunValue> value, Func<FactoryRun, string> text)
        {
            if (Same(run => (value(run), text(run))))
            {
                lines.Add(new(field, null, text(Runs[0].Run), FactoryRunValue.From(value(Runs[0].Run).Source)));
                return;
            }

            lines.AddRange(Runs.Select(entry => new FactoryRunLine(field, entry.For, text(entry.Run), FactoryRunValue.From(value(entry.Run).Source))));
        }
    }

    /// <summary>The value's words for the run: a run in the session takes the session's.</summary>
    private static string Used(FactoryRun run, FactoryRunValue value) => run.InSession ? "session" : value.Text;

    private string Varied => "by " + VariesBy;

    private string TextOf(Func<FactoryRun, string> text) => Same(text) ? text(Runs[0].Run) : Varied;

    private bool Same<T>(Func<FactoryRun, T> value) => Runs.Select(entry => value(entry.Run)).Distinct().Count() == 1;
}
