using System.Text.RegularExpressions;
using Backlog.UI.Components.Devbook;
using Backlog.SharedKernel.Markdown;

namespace Backlog.UI.Components.Diagrams;

/// <summary>What a context listens to from another: a row of its dependency
/// tables in which the other context is the supplier of a published language.</summary>
/// <param name="Context">The supplying context, as the row names it.</param>
/// <param name="Name">The event or contract the row names first in code — <c>ItemTriaged</c> —
/// or null when the mechanism names none of its own.</param>
/// <param name="How">The row's integration mechanism, as plain text.</param>
/// <param name="Why">What the row says the relationship is for, as plain text.</param>
public sealed record DomainEventSubscription(string Context, string? Name, string How, string Why);

/// <summary>One payload field of an event: <c>- `task_id` - task identifier.</c></summary>
public sealed record DomainEventField(string Name, string Meaning);

/// <summary>A consumer as the <em>Consumers</em> list names it: the context, and
/// what the rest of the line says it does with the event.</summary>
public sealed record DomainEventConsumer(string Name, string? What);

/// <summary>A move of a lifecycle that raises an event: the states it leaves and
/// reaches, by the labels the diagram gives them — "Ready", "In progress".</summary>
public sealed record DomainEventMove(string From, string To)
{
    /// <summary>Where the Domain page draws the lifecycle the move is on, or null
    /// when the move was not read from a domain file. Not part of what the move
    /// is: two moves between the same states are one move however many diagrams
    /// draw it.</summary>
    public DomainMovePlace? Place { get; init; }

    public bool Equals(DomainEventMove? other) =>
        other is not null && string.Equals(From, other.From, StringComparison.Ordinal) && string.Equals(To, other.To, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(From, To);
}

/// <summary>The lifecycle a move is drawn on, as the Domain page finds it.</summary>
/// <param name="DocumentPath">The domain file, as the host spells it.</param>
/// <param name="UnitKey">The unit of that file whose chapter draws it
/// (<see cref="DomainUnit.Key"/>).</param>
/// <param name="Flow">Its place among the diagrams the unit draws
/// (<see cref="DomainFlows.InChapter"/>) — what a "How it moves" link focuses.</param>
public sealed record DomainMovePlace(string DocumentPath, string UnitKey, int Flow)
{
    /// <summary>The unit's reference: the file and the unit's anchor.</summary>
    public string Reference => $"{DocumentPath}#{UnitKey}";
}

/// <summary>
/// The Events tab's index and detail, read out of the chapters as written
/// (<c>.devbook/domain/devbook/features.md#domain-view-by-unit</c>): when an event fires, who consumes it, its payload as
/// rows, and what the context listens to from its dependency tables.
/// </summary>
public static partial class DomainEventIndex
{
    /// <summary>When the event is raised: the summary after its "Published when" —
    /// <em>a Task changes Task Status</em> — or the summary itself.</summary>
    public static string When(DomainEventContract contract)
    {
        var summary = DomainUnits.Plain(contract.Summary).Trim().TrimEnd('.');
        var match = WhenLead().Match(summary);
        return match.Success ? summary[match.Length..].Trim() : summary;
    }

    /// <summary>Each bullet of the <em>Consumers</em> list, its wrapped lines
    /// joined: the name up to its first dash, or a comma before a lower-case word,
    /// and the rest. Empty when the section is prose rather than a list.</summary>
    public static IReadOnlyList<DomainEventConsumer> Consumers(DomainEventContract contract)
    {
        if (contract.Consumers is null) return [];

        var bullets = new List<string>();
        foreach (var raw in contract.Consumers.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) bullets.Add(line[2..]);
            else if (line.Length > 0 && bullets.Count > 0) bullets[^1] += " " + line;
        }

        var result = new List<DomainEventConsumer>();
        foreach (var bullet in bullets)
        {
            var text = DomainUnits.Plain(bullet).Trim().TrimEnd('.');
            var split = ConsumerSplit().Match(text);
            if (!split.Success)
            {
                result.Add(new DomainEventConsumer(text, null));
                continue;
            }

            var what = text[(split.Index + split.Length)..].Trim();
            result.Add(new DomainEventConsumer(text[..split.Index].Trim(), what.Length > 0 ? what : null));
        }

        return result;
    }

    /// <summary>The <em>Payload</em> list as rows, or null when a line of it is not
    /// a backticked name and its meaning — then the chapter's list shows as written.</summary>
    public static IReadOnlyList<DomainEventField>? Payload(DomainEventContract contract)
    {
        if (contract.Payload is null) return null;

        // A bullet's wrapped lines are part of it.
        var bullets = new List<string>();
        foreach (var raw in contract.Payload.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || bullets.Count == 0) bullets.Add(line);
            else bullets[^1] += " " + line;
        }

        var result = new List<DomainEventField>();
        foreach (var bullet in bullets)
        {
            var match = PayloadLine().Match(bullet);
            if (!match.Success) return null;
            result.Add(new DomainEventField(match.Groups["name"].Value, match.Groups["meaning"].Value.Trim()));
        }

        return result.Count == 0 ? null : result;
    }

    /// <summary>
    /// What the context listens to: every row of <c>dependencies.md</c>'s tables whose
    /// pattern names another context as the supplier of a published language —
    /// <c>OHS + Published Language (Inbox = supplier)</c> — in the order written.
    /// </summary>
    /// <param name="context">The context's name as its map writes it.</param>
    /// <param name="slug">The context's folder, so a table that shortens the name —
    /// <c>(Release = supplier)</c> in <c>release/</c> for a context its map calls Release
    /// Planning — is still read as its own.</param>
    public static IReadOnlyList<DomainEventSubscription> Listens(string? dependencies, string context, string? slug = null)
    {
        if (string.IsNullOrWhiteSpace(dependencies)) return [];

        var result = new List<DomainEventSubscription>();
        string[]? header = null;
        foreach (var raw in dependencies.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith('|'))
            {
                header = null;
                continue;
            }

            var cells = Cells(line);
            if (header is null)
            {
                header = [.. cells.Select(c => c.ToLowerInvariant())];
                continue;
            }

            if (cells.All(c => Rule().IsMatch(c))) continue;

            var pattern = Cell(header, cells, "pattern");
            var supplier = pattern is null ? null : Supplier().Match(pattern);
            if (supplier is not { Success: true } || !pattern!.Contains("Published Language", StringComparison.OrdinalIgnoreCase)) continue;

            var name = supplier.Groups["name"].Value.Trim();
            if (IsSelf(name, context, slug)) continue;

            var how = Cell(header, cells, "mechanism") ?? string.Empty;
            var why = Cell(header, cells, "why") ?? Cell(header, cells, "relies") ?? string.Empty;
            var published = Publishes().Match(how);
            result.Add(new DomainEventSubscription(
                name,
                published.Success ? published.Groups["name"].Value : null,
                DomainUnits.Plain(how).Trim(),
                DomainUnits.Plain(why).Trim()));
        }

        return result;
    }

    /// <summary>No event fires on any move.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<DomainEventMove>> NoMoves { get; } = new Dictionary<string, IReadOnlyList<DomainEventMove>>();

    /// <summary>
    /// The moves each event fires on: every transition of a <c>stateDiagram-v2</c>
    /// the context's aggregate and domain-service chapters draw whose label names
    /// the event, by the event's name, each move once, in source order. Prose saying a move "would emit" an
    /// event is not read, nor a flowchart's edges or a note: only a transition.
    /// Each move carries where it is first drawn (<see cref="DomainEventMove.Place"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<DomainEventMove>> Moves(IEnumerable<DomainChapterFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var moves = new Dictionary<string, List<DomainEventMove>>(StringComparer.Ordinal);
        foreach (var (diagram, place) in files.SelectMany(Lifecycles))
        {
            foreach (var transition in diagram.Transitions)
            {
                if (transition.Event is not { } raised) continue;
                var move = new DomainEventMove(Name(diagram, transition.From), Name(diagram, transition.To)) { Place = place };
                if (!moves.TryGetValue(raised.Name, out var list)) moves[raised.Name] = list = [];
                if (!list.Contains(move)) list.Add(move);
            }
        }
        return moves.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<DomainEventMove>)pair.Value, StringComparer.Ordinal);
    }

    // Each unit's lifecycles with their place among the diagrams it draws, as
    // the Domain page keys and orders them.
    private static IEnumerable<(DomainFlowDiagram Diagram, DomainMovePlace Place)> Lifecycles(DomainChapterFile file) =>
        DomainUnits.Of(file)
            .Where(unit => unit.Kind is DomainUnitKind.Aggregate or DomainUnitKind.DomainService)
            .SelectMany(unit => DomainFlows.InChapter(unit.Chapter)
                .Select((flow, index) => (flow.Figure, Place: new DomainMovePlace(file.Path, unit.Key, index))))
            .Where(flow => flow.Figure is DomainFlowDiagram)
            .Select(flow => ((DomainFlowDiagram)flow.Figure, flow.Place));

    private static string Name(DomainFlowDiagram diagram, string id) => diagram.State(id) switch
    {
        { Kind: DomainFlowStateKind.Start } => "Start",
        { Kind: DomainFlowStateKind.End } => "End",
        var state => state.Label
    };

    private static bool IsSelf(string name, string context, string? slug) =>
        string.Equals(name, context, StringComparison.OrdinalIgnoreCase)
        || context.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)
        || (slug is { Length: > 0 } && string.Equals(HeadingAnchor.Of(name), slug, StringComparison.OrdinalIgnoreCase));

    private static string? Cell(string[] header, IReadOnlyList<string> cells, string column)
    {
        var index = Array.FindIndex(header, h => h.Contains(column, StringComparison.Ordinal));
        return index >= 0 && index < cells.Count && cells[index].Length > 0 ? cells[index] : null;
    }

    private static List<string> Cells(string line)
    {
        var inner = line.Trim().Trim('|');
        return [.. inner.Split('|').Select(c => c.Trim())];
    }

    [GeneratedRegex(@"^(Published|Raised|Emitted)(\s+by\s+\S+)?\s+(when|after|once)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex WhenLead();

    [GeneratedRegex(@"\s+[—–-](?:\s+|$)|,\s+(?=[a-z])")]
    private static partial Regex ConsumerSplit();

    [GeneratedRegex(@"^[-*]\s+`(?<name>[^`]+)`\s*[—–:-]\s*(?<meaning>.+)$")]
    private static partial Regex PayloadLine();

    [GeneratedRegex(@"\((?<name>[^()=]+?)\s*=\s*supplier\)", RegexOptions.IgnoreCase)]
    private static partial Regex Supplier();

    [GeneratedRegex(@"^Publishes\s+`(?<name>[^`]+)`", RegexOptions.IgnoreCase)]
    private static partial Regex Publishes();

    [GeneratedRegex(@"^:?-{3,}:?$")]
    private static partial Regex Rule();
}
