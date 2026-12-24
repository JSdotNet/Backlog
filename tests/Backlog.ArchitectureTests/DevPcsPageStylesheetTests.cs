using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>The Dev PCs window is dark to its edge: the stylesheets its head links clear the browser's
/// page margin, paint the page itself, and keep Blazor's error message hidden until there is an error.</summary>
/// <remarks>Read from the head's <c>index.html</c>, because the web harness links a stylesheet of its own
/// that the desktop window never loads.</remarks>
public class DevPcsPageStylesheetTests
{
    private const string ModuleContent = "_content/Backlog.Modules.DevPc.UI/";

    private static readonly string HeadPage =
        Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.DevPcs", "wwwroot", "index.html");

    private static readonly string ModuleWebRoot =
        Path.Combine(Repository.Root.FullName, "src", "Modules", "DevPc", "Backlog.Modules.DevPc.UI", "wwwroot");

    [Theory]
    [InlineData("body", "margin", "0")]
    [InlineData("body", "background", "var(--color-background)")]
    [InlineData("body", "color", "var(--color-text-primary)")]
    [InlineData("#blazor-error-ui", "display", "none")]
    [InlineData("#blazor-error-ui a", "color", "inherit")]
    public void The_dev_pcs_window_shows_no_browser_page_around_the_app(string selector, string property, string expected)
    {
        var css = string.Join('\n', Regex.Matches(File.ReadAllText(HeadPage), @"<link[^>]*href=""([^""]+\.css)""")
            .Select(match => match.Groups[1].Value)
            .Where(href => href.StartsWith(ModuleContent, StringComparison.Ordinal))
            .Select(href => File.ReadAllText(Path.Combine(ModuleWebRoot, href[ModuleContent.Length..]))));

        Assert.Equal(expected, CssRules.Effective(css, selector).GetValueOrDefault(property));
    }
}
