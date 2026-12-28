using System.Diagnostics.CodeAnalysis;

using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Tasks.Domain;

/// <summary>
/// Immutable link to a downstream external artifact created from an entry.
/// Equality is by value.
/// </summary>
public sealed record ProjectionRef(string RepoId, string ExternalId, string TargetType);

/// <summary>
/// Immutable audit record of a prompt copy/use. Equality is by value.
/// </summary>
public sealed record UsageEvent(DateTimeOffset Timestamp, string Action);

/// <summary>
/// A task's pointer at a Devbook page, <c>&lt;path&gt;</c>, or one chapter of it,
/// <c>&lt;path&gt;#&lt;anchor&gt;</c>; equal by value after normalisation. The path is repository-relative
/// with <c>/</c>, without a leading <c>./</c> or <c>/</c> or quoting <c>[...]</c>; a first folder that is a
/// devbook area gains the <c>.devbook/</c> root, and a path starting with a dot is kept. A value with
/// neither a folder nor a <c>.md</c> ending is refused. A Brain note keeps its <c>#brain:</c> prefix, so
/// <see cref="Value"/> is <see cref="BrainNoteAddress"/>'s one spelling (local ADR 0092 §13).
/// </summary>
/// <remarks>Whether the page exists is not asked: a reference outlives a chapter's rename.
/// Feature: .devbook/domain/work/features.task.md#acceptance-from-scenario-parts</remarks>
public sealed record TaskDevbookReference
{
    private TaskDevbookReference(string path, string? anchor)
    {
        Path = path;
        Anchor = anchor;
    }

    /// <summary>The page, repository-relative, with <c>/</c> separators.</summary>
    public string Path { get; }

    /// <summary>The chapter's heading slug, or null when the reference names the
    /// whole page.</summary>
    public string? Anchor { get; }

    /// <summary>The normalised spelling, the one the task stores.</summary>
    public string Value => Anchor is null ? Path : $"{Path}#{Anchor}";

    /// <summary>Reads a written reference, or throws <see cref="ArgumentException"/>
    /// when it names no page.</summary>
    public static TaskDevbookReference Parse(string? text) =>
        TryParse(text, out var reference)
            ? reference
            : throw new ArgumentException(
                $"'{text}' is not a Devbook reference: it needs a path with a folder or a .md ending, optionally followed by #anchor.",
                nameof(text));

    /// <summary>Reads a written reference, answering false when it names no
    /// page.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out TaskDevbookReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var value = text.Trim();
        if (value.Length >= 2 && value[0] == '[' && value[^1] == ']') value = value[1..^1].Trim();

        // A note in the owner's Brain (local ADR 0092 §13): read by the Brain's
        // own rule and kept in its one spelling, the prefix included, so a reader
        // routes it to the Brain before it looks anything up. One that wears the
        // prefix and names no note is refused rather than kept as a repository path
        // it can never be.
        if (BrainNoteAddress.Is(value))
        {
            if (!BrainNoteAddress.TryParse(value, out var address)) return false;

            reference = new TaskDevbookReference(BrainNoteAddress.Prefix + address.Path, address.Slug);
            return true;
        }

        var hash = value.IndexOf('#', StringComparison.Ordinal);
        var path = (hash < 0 ? value : value[..hash]).Trim().Replace('\\', '/');
        var anchor = hash < 0 ? null : value[(hash + 1)..].Trim();

        while (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith('/'))
        {
            path = path.StartsWith('/') ? path[1..] : path[2..];
        }

        if (path.Length == 0) return false;
        if (!path.Contains('/', StringComparison.Ordinal) && !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;

        reference = new TaskDevbookReference(UnderDevbookRoot(path), string.IsNullOrEmpty(anchor) ? null : anchor);
        return true;
    }

    /// <summary>The devbook's own root, the one every adopted area sits under.</summary>
    public const string DevbookRoot = ".devbook/";

    /// <summary>The devbook areas a path may name as its first folder without the
    /// root in front of it.</summary>
    private static readonly HashSet<string> Areas = new(DevbookPaths.FolderNames.SelectMany(DevbookPaths.FolderSpellings), StringComparer.OrdinalIgnoreCase);

    private static string UnderDevbookRoot(string path)
    {
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && Areas.Contains(path[..slash]) ? DevbookRoot + path : path;
    }

    public override string ToString() => Value;
}

/// <summary>
/// Hours the person has set aside for a task on one day — a date and a number of
/// hours, never a start or an end. Equality is by value.
/// <para>
/// The person's own plan for the Calendar and nothing else: it is no estimate and
/// no measure, so the roadmap's pace and windows never read it. More than zero and
/// at most a whole day, in quarters of an hour, so a typed 2.4 is one the person
/// sees again as 2.5 rather than as a figure the editor cannot show.
/// </para>
/// </summary>
public sealed record PlannedHoursBlock
{
    /// <summary>The most one block can hold: the whole day.</summary>
    public const decimal MaxHours = PlannedHoursRules.MaxHours;

    private PlannedHoursBlock(DateOnly on, decimal hours)
    {
        On = on;
        Hours = hours;
    }

    /// <summary>The day the hours are set aside on.</summary>
    public DateOnly On { get; }

    /// <summary>How many hours, in quarters of an hour.</summary>
    public decimal Hours { get; }

    /// <summary>A planned-hours figure is kept in quarters of an hour, rounded to the nearest:
    /// <see cref="PlannedHoursRules.InQuarters"/>, which the command's rule adapter applies too.</summary>
    public static readonly Effect InQuarters = PlannedHoursRules.InQuarters;

    /// <summary>A block of <paramref name="hours"/> on <paramref name="on"/>, rounded to
    /// the nearest quarter of an hour, or null when that is no more than zero or more
    /// than <see cref="MaxHours"/>.</summary>
    public static PlannedHoursBlock? TryCreate(DateOnly on, decimal hours)
    {
        var kept = Quarters(hours);
        // The rule sits in Contracts, where the editor's planned-hours form asks it too.
        return PlannedHoursRules.WithinADay.Check(kept) ? new PlannedHoursBlock(on, kept) : null;
    }

    /// <summary>Why <see cref="TryCreate"/> made no block of <paramref name="hours"/>: the
    /// rule's own error, coded with its id and worded in its message, for the figure the
    /// block would have kept.</summary>
    public static Error Refusal(decimal hours) =>
        PlannedHoursRules.WithinADay.Enforce(Quarters(hours)) switch
        {
            Failure { Error: var refused } => refused,
            Ok => throw new ArgumentOutOfRangeException(nameof(hours), hours, "The rule keeps these hours; there is no refusal to word.")
        };

    /// <summary>The figure a block keeps of <paramref name="hours"/>, before the rule judges it.</summary>
    internal static decimal Kept(decimal hours) => Quarters(hours);

    private static decimal Quarters(decimal hours) => PlannedHoursRules.Kept(hours);

    /// <summary>As <see cref="TryCreate"/>, refusing a value out of range with an
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    public static PlannedHoursBlock Create(DateOnly on, decimal hours) =>
        TryCreate(on, hours)
        ?? throw new ArgumentOutOfRangeException(nameof(hours), hours, $"Planned hours are more than 0 and at most {MaxHours}.");
}
