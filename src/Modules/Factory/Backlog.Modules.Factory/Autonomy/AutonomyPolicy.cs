using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// The autonomy policy a repository commits in <c>.devbook/factory.json</c> (devbook ADR 0099 as
/// amended, local ADR 0094 §22): its limits, switches, stand-in reviewer and whether the merge queue
/// merges at Factory. The level and the protected paths are each person's and stay in the
/// autonomy record; the file never carries them.
/// </summary>
/// <param name="Limits">The limits that stop the repository's factory.</param>
/// <param name="Switches">The switches that send a change to the person.</param>
/// <param name="Reviewer">The stand-in reviewer.</param>
/// <param name="AutoMerge">Whether the merge queue merges at Factory.</param>
public sealed record AutonomyPolicy(AutonomyLimits Limits, AutonomySwitches Switches, AutonomyReviewer Reviewer, bool AutoMerge)
{
    /// <summary>The policy of a file that commits none: the default limits, every switch on, a
    /// reviewer on another provider, no auto-merge.</summary>
    public static AutonomyPolicy Default { get; } = new(new AutonomyLimits(), new AutonomySwitches(), new AutonomyReviewer(), AutoMerge: false);

    /// <summary>
    /// The policy <paramref name="configuration"/> commits under <c>autonomy</c>, each field it
    /// leaves out — or holds in a shape the contract refuses — at its default.
    /// </summary>
    public static AutonomyPolicy From(JsonObject? configuration)
    {
        if (configuration?["autonomy"] is not JsonObject autonomy) return Default;

        var limits = autonomy["limits"] as JsonObject;
        var switches = autonomy["switches"] as JsonObject;
        var reviewer = autonomy["reviewer"] as JsonObject;
        var defaults = Default;

        return new AutonomyPolicy(
            new AutonomyLimits(
                Text(limits, "dailyBudget"),
                Text(limits, "itemCap"),
                Number(limits, "agentsAtOnce", 1) ?? defaults.Limits.AgentsAtOnce,
                Number(limits, "openPullRequests", 1) ?? defaults.Limits.OpenPullRequests,
                Number(limits, "mergesPerDay", 0) ?? defaults.Limits.MergesPerDay,
                Number(limits, "pauseAfterFailures", 1) ?? defaults.Limits.PauseAfterFailures),
            new AutonomySwitches(
                Flag(switches, "protectedAreas") ?? defaults.Switches.ProtectedAreas,
                Flag(switches, "devbookChanges") ?? defaults.Switches.DevbookChanges,
                Flag(switches, "specApproval") ?? defaults.Switches.SpecApproval,
                Share(Text(switches, "spotCheck")) ?? defaults.Switches.SpotCheckShare),
            new AutonomyReviewer(
                Text(reviewer, "provider") ?? defaults.Reviewer.Provider,
                Text(reviewer, "ifUnavailable") ?? defaults.Reviewer.IfUnavailable),
            Flag(autonomy, "autoMerge") ?? defaults.AutoMerge);
    }

    /// <summary>The policy part of <paramref name="record"/>.</summary>
    public static AutonomyPolicy Of(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return new AutonomyPolicy(record.Limits, record.Switches, record.Reviewer, record.AutoMerge);
    }

    /// <summary><paramref name="record"/> with this policy, its level, protected paths and every
    /// stamp as they were.</summary>
    public AutonomyRecord ApplyTo(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return record with { Limits = Limits, Switches = Switches, Reviewer = Reviewer, AutoMerge = AutoMerge };
    }

    /// <summary>The policy as the contract's <c>autonomy</c> object: an unset budget left out,
    /// the spot check written <c>"NN%"</c>, and no level or protected paths.</summary>
    public JsonObject ToJson()
    {
        var limits = new JsonObject();
        if (Limits.DailyBudget is { } daily) limits["dailyBudget"] = daily;
        if (Limits.ItemCap is { } cap) limits["itemCap"] = cap;
        limits["agentsAtOnce"] = Limits.AgentsAtOnce;
        limits["openPullRequests"] = Limits.OpenPullRequests;
        limits["mergesPerDay"] = Limits.MergesPerDay;
        limits["pauseAfterFailures"] = Limits.PauseAfterFailures;

        return new JsonObject
        {
            ["limits"] = limits,
            ["switches"] = new JsonObject
            {
                ["protectedAreas"] = Switches.ProtectedAreas,
                ["devbookChanges"] = Switches.DevbookChanges,
                ["specApproval"] = Switches.SpecApproval,
                ["spotCheck"] = Switches.SpotCheckShare.ToString(CultureInfo.InvariantCulture) + "%",
            },
            ["reviewer"] = new JsonObject
            {
                ["provider"] = Reviewer.Provider,
                ["ifUnavailable"] = Reviewer.IfUnavailable,
            },
            ["autoMerge"] = AutoMerge,
        };
    }

    private static string? Text(JsonObject? holder, string name) =>
        holder?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static bool? Flag(JsonObject? holder, string name) =>
        holder?[name] is JsonValue value && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? value.GetValue<bool>() : null;

    private static int? Number(JsonObject? holder, string name, int minimum) =>
        holder?[name] is JsonValue value
        && value.GetValueKind() == JsonValueKind.Number
        && value.TryGetValue<int>(out var number)
        && number >= minimum
            ? number
            : null;

    /// <summary><c>"10%"</c> reads 10; anything the contract's <c>^(100|[1-9]?[0-9])%$</c> refuses
    /// reads null.</summary>
    private static int? Share(string? text) =>
        text is { Length: >= 2 and <= 4 }
        && text[^1] == '%'
        && text[..^1].All(char.IsAsciiDigit)
        && (text.Length == 2 || text[0] != '0')
        && int.TryParse(text[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var share)
        && share <= 100
            ? share
            : null;
}
