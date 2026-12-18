using System.Text.RegularExpressions;

namespace Backlog.Infrastructure.Web.Html;

/// <summary>
/// A tag's attributes read as a bag — the one way a tag a page wrote is read, by this
/// project and the adapters that read pages over it — since attribute order and quoting
/// are the author's. Values come back as written; a caller that needs the text decodes it.
/// </summary>
public static partial class HtmlAttributes
{
    /// <summary>First occurrence wins, and a repeated attribute — untrusted
    /// markup does that — is not an exception.</summary>
    public static Dictionary<string, string> Of(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match attribute in Attribute().Matches(tag))
        {
            attributes.TryAdd(attribute.Groups["name"].Value, attribute.Groups["value"].Value);
        }

        return attributes;
    }

    /// <summary>One attribute, quoted either way or not at all. The unquoted
    /// form stops at whitespace or the tag's end.</summary>
    [GeneratedRegex(@"(?<name>[\w:-]+)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>/]+))")]
    private static partial Regex Attribute();
}
