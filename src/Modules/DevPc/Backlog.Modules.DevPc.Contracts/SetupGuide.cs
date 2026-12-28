using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>One part of the setup guide: a heading and the text under it, up to the next heading.</summary>
/// <param name="Heading">The heading as the guide writes it, without its <c>#</c> marks.</param>
/// <param name="Level">How many <c>#</c> marks the heading has: 1 for the title, 2 for a part, 3 for a step or problem.</param>
/// <param name="Anchor">The heading's anchor, as GitHub writes it, which a link inside the guide targets.</param>
/// <param name="Body">The Markdown under the heading, trimmed; empty for a heading with only headings under it.</param>
/// <param name="Links">The anchors of the other parts this part's text links to, in the order it names them.</param>
public sealed record SetupGuideSection(
    string Heading,
    int Level,
    string Anchor,
    string Body,
    IReadOnlyList<string> Links)
{
    /// <summary>Those of <see cref="Links"/> the part names as troubleshooting: on a line that starts with "When it
    /// fails, see".</summary>
    public IReadOnlyList<string> ProblemLinks { get; init; } = [];
}

/// <summary>
/// The setup guide, <c>.tools/developer-pc-guide.md</c>, cut into its headings so the app shows the part a
/// row's guide heading names. The text stays in the file; the app holds none of it.
/// </summary>
/// <param name="Sections">Every heading in the guide, in the guide's order.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app</remarks>
public sealed partial record SetupGuide(IReadOnlyList<SetupGuideSection> Sections)
{
    /// <summary>The guide's file name, beside the tool list in <c>.tools</c>.</summary>
    public const string FileName = "developer-pc-guide.md";

    /// <summary>Where a person reads the whole guide outside the app: the file on this repository's main branch.</summary>
    public const string WebAddress = "https://github.com/JSdotNet/Backlog/blob/main/.tools/developer-pc-guide.md";

    /// <summary>How a line that links a part's troubleshooting starts.</summary>
    private const string WhenItFails = "When it fails, see";

    /// <summary>A guide with no headings, for a list that came without one.</summary>
    public static SetupGuide Empty { get; } = new([]);

    /// <summary>The guide's title: its first level-1 heading; null when it has none.</summary>
    public string? Title => Sections.FirstOrDefault(section => section.Level == 1)?.Heading;

    /// <summary>Cuts <paramref name="markdown"/> into its headings. A <c>#</c> line inside a fenced code block is
    /// code, not a heading; text before the first heading belongs to no section.</summary>
    public static SetupGuide Parse(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return Empty;
        }

        var sections = new List<SetupGuideSection>();
        var anchors = new Dictionary<string, int>(StringComparer.Ordinal);
        (string Heading, int Level)? open = null;
        var body = new StringBuilder();
        string? fence = null;

        void Close()
        {
            if (open is { } heading)
            {
                var text = body.ToString().Trim('\r', '\n');
                sections.Add(new SetupGuideSection(heading.Heading, heading.Level, UniqueAnchor(heading.Heading), text, LinksIn(text))
                {
                    ProblemLinks = LinksIn(string.Join('\n', text.Split('\n').Where(line => line.TrimStart().StartsWith(WhenItFails, StringComparison.OrdinalIgnoreCase))))
                });
            }

            body.Clear();
        }

        string UniqueAnchor(string heading)
        {
            // GitHub numbers a repeated anchor -1, -2 and so on; a link to the second copy says so.
            var anchor = AnchorOf(heading);
            if (anchors.TryGetValue(anchor, out var seen))
            {
                anchors[anchor] = seen + 1;
                return $"{anchor}-{seen + 1}";
            }

            anchors[anchor] = 0;
            return anchor;
        }

        foreach (var line in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (fence is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = trimmed[..3];
            }
            else if (fence is not null && trimmed.StartsWith(fence, StringComparison.Ordinal))
            {
                fence = null;
            }
            else if (fence is null && HeadingLine().Match(line) is { Success: true } match)
            {
                Close();
                open = (ClosingMarks().Replace(match.Groups["text"].Value.Trim(), string.Empty).Trim(), match.Groups["marks"].Value.Length);
                continue;
            }

            if (open is not null)
            {
                body.Append(line).Append('\n');
            }
        }

        Close();
        return new SetupGuide(sections);
    }

    /// <summary>The part under <paramref name="heading"/>, matched without regard to case, spacing or the
    /// kind of apostrophe; null when the guide has no such heading or <paramref name="heading"/> is empty.</summary>
    public SetupGuideSection? Find(string? heading)
    {
        if (string.IsNullOrWhiteSpace(heading))
        {
            return null;
        }

        var wanted = Normalize(heading);
        return Sections.FirstOrDefault(section => string.Equals(Normalize(section.Heading), wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The part whose anchor is <paramref name="anchor"/>; null when none has it.</summary>
    public SetupGuideSection? FindAnchor(string anchor) =>
        Sections.FirstOrDefault(section => string.Equals(section.Anchor, anchor.TrimStart('#'), StringComparison.OrdinalIgnoreCase));

    /// <summary>The troubleshooting for the step under <paramref name="heading"/>: the parts its "When it fails, see"
    /// lines link to that have text of their own, in the order it links them. Empty when the heading is gone or has none.</summary>
    public IReadOnlyList<SetupGuideSection> ProblemsFor(string? heading) =>
        Find(heading) is { } step
            ? [.. step.ProblemLinks.Select(FindAnchor).OfType<SetupGuideSection>().Where(problem => problem.Body.Length > 0 && problem != step).Distinct()]
            : [];

    /// <summary>
    /// The guide's parts with text, split by who does them: a part a by-hand row names is the person's, a part only
    /// the app's rows name is the app's, a part another part links to for when it fails is troubleshooting, and the
    /// rest is the guide's own. A row that only checks leaves its part to the app when a script row names it too.
    /// </summary>
    /// <param name="rows">The list's rows, for the heading each names and whether the app or the person does it.</param>
    public SetupGuideOutline Outline(IEnumerable<DevToolInfo> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var person = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var app = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var checkedOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scripted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (row.Setup?.GuideHeading is not { } heading || Find(heading) is not { } section)
            {
                continue;
            }

            (!IsByHand(row) ? app : IsCheckOnly(row) ? checkedOnly : person).Add(section.Anchor);
            if (row.Setup.Script is not null)
            {
                scripted.Add(section.Anchor);
            }
        }

        person.UnionWith(checkedOnly.Except(scripted, StringComparer.OrdinalIgnoreCase));

        var linked = Sections.SelectMany(section => section.ProblemLinks).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var withText = Sections.Where(section => section.Body.Length > 0).ToList();

        return new SetupGuideOutline(
            [.. withText.Where(section => person.Contains(section.Anchor))],
            [.. withText.Where(section => app.Contains(section.Anchor) && !person.Contains(section.Anchor))],
            [.. withText.Where(section => linked.Contains(section.Anchor) && !person.Contains(section.Anchor) && !app.Contains(section.Anchor))],
            [.. withText.Where(section => !linked.Contains(section.Anchor) && !person.Contains(section.Anchor) && !app.Contains(section.Anchor))]);
    }

    /// <summary>Whether the person does <paramref name="row"/>: an application or setting the app does not install, which
    /// runs no script, whatever this PC can install now. A row of another kind is the app's: an MCP server has nothing to
    /// install, yet the run registers it.</summary>
    /// <remarks>Not the split the setup run's Review makes: an extension whose program is switched off is by hand there,
    /// and its part of the guide stays the app's.
    /// Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-the-guide-page-says-who-does-what</remarks>
    public static bool IsByHand(DevToolInfo row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row is { Kind: DevToolKind.Application, InstalledByApp: false, Setup: null or { Script: null } };
    }

    /// <summary>Whether <paramref name="row"/>, which is by hand, only looks at the PC: a command row with nothing to install.</summary>
    private static bool IsCheckOnly(DevToolInfo row) =>
        string.Equals(row.Source, DevToolConfiguration.ProviderName(DevToolProvider.Command), StringComparison.OrdinalIgnoreCase);

    /// <summary>The anchor GitHub gives <paramref name="heading"/>: lower case, spaces as hyphens, and only letters,
    /// digits, hyphens and underscores kept.</summary>
    public static string AnchorOf(string heading)
    {
        ArgumentNullException.ThrowIfNull(heading);

        var anchor = new StringBuilder(heading.Length);
        foreach (var c in heading.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                anchor.Append(c);
            }
            else if (c == ' ')
            {
                anchor.Append('-');
            }
        }

        return anchor.ToString();
    }

    private static string Normalize(string heading) =>
        Spaces().Replace(heading.Replace('\u2019', '\'').Replace('`', ' ').Trim(), " ").Trim();

    private static IReadOnlyList<string> LinksIn(string body) =>
        [.. AnchorLink().Matches(body).Select(match => match.Groups["anchor"].Value).Distinct(StringComparer.OrdinalIgnoreCase)];

    [GeneratedRegex(@"^(?<marks>#{1,6})[ \t]+(?<text>.+)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"\]\(#(?<anchor>[^)\s]+)\)")]
    private static partial Regex AnchorLink();

    /// <summary>A closing run of <c>#</c> after a space, which CommonMark drops; a <c>#</c> inside a word stays.</summary>
    [GeneratedRegex(@"\s+#+$")]
    private static partial Regex ClosingMarks();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

/// <summary>The guide's parts with text, split by who does them, each in the guide's order.</summary>
/// <param name="ByPerson">The parts a by-hand row names: what the person does.</param>
/// <param name="ByApp">The parts only the app's rows name: what the app does.</param>
/// <param name="Problems">The parts another part links to for when it fails: what to do then.</param>
/// <param name="Other">The rest: before the start, the check of the finished PC, upkeep and references.</param>
public sealed record SetupGuideOutline(
    IReadOnlyList<SetupGuideSection> ByPerson,
    IReadOnlyList<SetupGuideSection> ByApp,
    IReadOnlyList<SetupGuideSection> Problems,
    IReadOnlyList<SetupGuideSection> Other);

/// <summary>Reads the setup guide that came with the tool list the app has open.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app</remarks>
public interface ISetupGuideSource
{
    /// <summary>The guide beside the list the app has open; null when that list came without one or none is open.</summary>
    Task<SetupGuide?> ReadAsync(CancellationToken ct = default);
}
