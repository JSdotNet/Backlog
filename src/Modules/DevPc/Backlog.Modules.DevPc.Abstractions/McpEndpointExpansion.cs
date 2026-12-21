using System.Text.RegularExpressions;

namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// The placeholders a catalog entry may carry, and the one thing that fills them in: the literal
/// default each spells. Nothing is read from this machine or its environment (local ADR 0012,
/// Deviations); Backlog's own server, whose port and helper are this machine's, is registered
/// from Backlog's Settings instead (local ADR 0103).
/// </summary>
/// <remarks><c>${NAME:-default}</c> is the <c>.mcp.json</c> syntax, so a line pasted out of a
/// <c>.mcp.json</c> works unaltered. A name with no default stays literal and is named in
/// <see cref="McpExpansion.Problem"/>, never half-expanded into a registration.</remarks>
internal static partial class McpPlaceholders
{
    /// <summary>
    /// One string with its placeholders filled in from their defaults, and the first one that
    /// could not be.
    /// </summary>
    internal static McpExpansion Expand(string? text)
    {
        var subject = text ?? string.Empty;

        if (!subject.Contains("${", StringComparison.Ordinal))
        {
            return new McpExpansion(subject, null);
        }

        string? unresolved = null;

        var expanded = PlaceholderRegex().Replace(subject, match =>
        {
            // The literal default the file itself carries, for any name. It reads nothing off
            // this machine: it is text out of the same document. An empty default is not a
            // default: `${PORT:-}` resolving to "" would describe the row as
            // `http://127.0.0.1:/mcp` with nothing reported against it.
            if (match.Groups["default"].Value is { Length: > 0 } fallback && !string.IsNullOrWhiteSpace(fallback))
            {
                return fallback;
            }

            // Left exactly as the file spelled it. The caller fails the row on
            // Problem rather than registering a half-expanded string.
            unresolved ??= match.Groups["name"].Value;
            return match.Value;
        });

        // A `${` the pattern above did not match at all — `${}`, or an unclosed
        // one. There is no name to report, so the text is reported instead: it is
        // still a string that must not be registered.
        if (unresolved is null && expanded.Contains("${", StringComparison.Ordinal))
        {
            unresolved = expanded;
        }

        return new McpExpansion(expanded, unresolved);
    }

    /// <summary><c>${NAME}</c> and <c>${NAME:-default}</c>, and nothing else. The
    /// name is restricted to the shape an environment variable has so that a
    /// stray <c>${</c> in a URL fails the row rather than silently matching half
    /// of it.</summary>
    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::-(?<default>[^}]*))?\}")]
    private static partial Regex PlaceholderRegex();
}

/// <summary>
/// What an expansion produced, and whether it may be used.
///
/// <para><see cref="Unresolved"/> is the whole point: a caller that only looked at
/// <see cref="Text"/> would register a string still carrying <c>${</c>.</para>
/// </summary>
internal sealed record McpExpansion(string Text, string? Unresolved)
{
    /// <summary>Whether every placeholder was filled in. The only state in which
    /// <see cref="Text"/> may be registered.</summary>
    internal bool Resolved => Unresolved is null;

    /// <summary>Why the row cannot be registered, in the words the person reading
    /// the pane needs.</summary>
    internal string? Problem => Unresolved switch
    {
        null => null,
        var name => $"\"{name}\" is not something this build fills in. A placeholder takes the default it spells, ${{NAME:-default}}, and never an environment variable."
    };
}
