using JSdotNet.Domain.Entities;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.Testing.UnitTests.Sample;

/// <summary>
/// The sample aggregate the proof kit is proved on. <see cref="CounterProofs"/> proves every
/// rule for real; <see cref="CounterProofFixture"/> holds a proving test per verdict.
/// </summary>
internal sealed class Counter : AggregateRoot<int>
{
    public const int Limit = 3;

    // Numbers counters across the process: the hidden shared state the MISWIRED test trips on.
    private static int s_lastNumber;

    private Counter(int number, string name)
        : base(number) => Name = name;

    public string Name { get; private set; }

    public string? Note { get; private set; }

    public int Count { get; private set; }

    public DateOnly? StartedOn { get; private set; }

    public static Counter Create(string name) => new(Interlocked.Increment(ref s_lastNumber), name);

    /// <summary>Starts numbering again, so a test can run the MISWIRED fixture from a known state.</summary>
    public static void ResetNumbering() => Interlocked.Exchange(ref s_lastNumber, 0);

    public Result Increment(int step, DateOnly today)
    {
        if (CounterRules.StepIsPositive.Enforce(step) is Failure refusedStep)
        {
            return refusedStep;
        }

        if (CounterRules.StaysUnderLimit.Enforce(Count + step) is Failure overLimit)
        {
            return overLimit;
        }

        Count += step;
        CounterRules.FirstIncrementStampsStart.Apply(this, today, static (counter, day) => counter.StartedOn ??= day);
        return Result.Success();
    }

    public Result Rename(string? name)
    {
        if (CounterRules.NameIsSet.Enforce(name) is Failure error)
        {
            return error;
        }

        Name = name!;
        return Result.Success();
    }

    public Result SetNote(string? note)
    {
        if (CounterRules.NoteIsSet.Enforce(note) is Failure error)
        {
            return error;
        }

        Note = CounterRules.NoteIsTrimmed.Apply(note, 0, static (text, _) => text?.Trim());
        return Result.Success();
    }

    public Result Reset()
    {
        Count = 0;
        return Result.Success();
    }
}

/// <summary>The rules of <see cref="Counter"/>, declared once each.</summary>
internal static class CounterRules
{
    public static readonly Guard<int> StaysUnderLimit = Rule.Guard<int>(
        "sample.counter.stays-under-limit",
        count => count <= Counter.Limit,
        count => $"{count} is over the limit of {Counter.Limit}.");

    public static readonly Effect FirstIncrementStampsStart = Rule.Effect("sample.counter.first-increment-stamps-start");

    public static readonly Guard<string?> NameIsSet = Rule.Guard<string?>(
        "sample.counter.name-is-set",
        name => !string.IsNullOrWhiteSpace(name),
        "A counter needs a name.");

    public static readonly Guard<int> StepIsPositive = Rule.Guard<int>(
        "sample.counter.step-is-positive",
        step => step > 0,
        step => $"A step of {step} does not count up.");

    public static readonly Effect NoteIsTrimmed = Rule.Effect("sample.counter.note-is-trimmed");

    public static readonly Guard<string?> NoteIsSet = Rule.Guard<string?>(
        "sample.counter.note-is-set",
        note => note is not null,
        "A note needs text.");
}
