using System.Xml;
using System.Xml.Linq;

namespace Backlog.Mobile.UI.AppUpdate;

/// <summary>A release tag that carries a version: <c>v1.2.3</c> or <c>mobile-v0.1.N</c>.</summary>
public sealed record ReleaseTag(string Name, ApkVersion Version);

/// <summary>
/// Reads the tags out of a repository's <c>releases.atom</c>, which names each release
/// but not its assets.
/// </summary>
/// <remarks>Decision: .devbook/arc42/07-deployment-view.md#installation-and-updates-mobile</remarks>
public static class ReleaseTagFeed
{
    private const string TagPath = "/releases/tag/";

    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

    /// <summary>
    /// Reads the feed's version tags, highest version first; any other tag is left out.
    /// False when <paramref name="xml"/> is not an Atom feed. Never throws.
    /// </summary>
    public static bool TryRead(string xml, out IReadOnlyList<ReleaseTag> tags)
    {
        tags = [];

        try
        {
            // XmlReader's defaults refuse a DTD, which XDocument.Parse would process.
            using var reader = XmlReader.Create(new StringReader(xml));
            var root = XDocument.Load(reader).Root;
            if (root?.Name != Atom + "feed") return false;

            tags =
            [
                .. root.Elements(Atom + "entry")
                    .SelectMany(entry => entry.Elements(Atom + "link"))
                    .Select(link => TagOf(link.Attribute("href")?.Value))
                    .OfType<ReleaseTag>()
                    .OrderByDescending(tag => tag.Version.VersionCode)
            ];
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static ReleaseTag? TagOf(string? href)
    {
        var at = href?.LastIndexOf(TagPath, StringComparison.Ordinal) ?? -1;
        if (at < 0) return null;

        var name = href![(at + TagPath.Length)..];
        var display = name.StartsWith("mobile-v", StringComparison.Ordinal) ? name["mobile-v".Length..]
            : name.StartsWith('v') ? name[1..]
            : null;

        return ApkVersion.TryParse(display) is { } version ? new ReleaseTag(name, version) : null;
    }
}
