namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The file-type glyph: which drawing a name picks, and the iconography terms
/// every drawing keeps — the 24 grid, inherited ink, an explicit size, hidden
/// from assistive technology.
/// </summary>
public sealed class FileTypeIconTests
{
    [Theory]
    [InlineData("TreeView.cs", FileTypeKind.Code)]
    [InlineData("build.csx", FileTypeKind.Code)]
    [InlineData("TreeView.razor", FileTypeKind.Code)]
    [InlineData("app.js", FileTypeKind.Code)]
    [InlineData("build.mjs", FileTypeKind.Code)]
    [InlineData("index.ts", FileTypeKind.Code)]
    [InlineData("App.tsx", FileTypeKind.Code)]
    [InlineData("components.css", FileTypeKind.Code)]
    [InlineData("index.html", FileTypeKind.Code)]
    [InlineData("appsettings.json", FileTypeKind.Json)]
    [InlineData("README.md", FileTypeKind.Text)]
    [InlineData("page.mdx", FileTypeKind.Text)]
    [InlineData("notes.txt", FileTypeKind.Text)]
    [InlineData("logo.svg", FileTypeKind.Image)]
    [InlineData("shot.png", FileTypeKind.Image)]
    [InlineData("photo.jpg", FileTypeKind.Image)]
    [InlineData("photo.jpeg", FileTypeKind.Image)]
    [InlineData("spinner.gif", FileTypeKind.Image)]
    [InlineData("hero.webp", FileTypeKind.Image)]
    [InlineData("old.bmp", FileTypeKind.Image)]
    [InlineData("favicon.ico", FileTypeKind.Image)]
    [InlineData("ci.yml", FileTypeKind.Config)]
    [InlineData("compose.yaml", FileTypeKind.Config)]
    [InlineData("pyproject.toml", FileTypeKind.Config)]
    [InlineData("web.config", FileTypeKind.Config)]
    [InlineData("doc.xml", FileTypeKind.Config)]
    [InlineData("Backlog.csproj", FileTypeKind.Config)]
    [InlineData("Directory.Build.props", FileTypeKind.Config)]
    [InlineData("Directory.Build.targets", FileTypeKind.Config)]
    [InlineData("Backlog.slnx", FileTypeKind.Config)]
    [InlineData("publish.ps1", FileTypeKind.Terminal)]
    [InlineData("setup.sh", FileTypeKind.Terminal)]
    [InlineData("run.cmd", FileTypeKind.Terminal)]
    public void The_extension_picks_the_drawing(string fileName, FileTypeKind expected)
    {
        Assert.Equal(expected, FileTypeIcon.KindFor(fileName));
    }

    [Theory]
    [InlineData("README.MD", FileTypeKind.Text)]
    [InlineData("Logo.SVG", FileTypeKind.Image)]
    [InlineData("PUBLISH.Ps1", FileTypeKind.Terminal)]
    [InlineData(".arc42/05-building-block-view.md", FileTypeKind.Text)]
    [InlineData("src\\Core\\TreeView.cs", FileTypeKind.Code)]
    [InlineData(".json", FileTypeKind.Json)]
    [InlineData("json", FileTypeKind.Json)]
    [InlineData("YML", FileTypeKind.Config)]
    public void Case_folders_and_a_missing_dot_change_nothing(string fileName, FileTypeKind expected)
    {
        Assert.Equal(expected, FileTypeIcon.KindFor(fileName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("LICENSE")]
    [InlineData("notes.bin")]
    [InlineData("archive.tar.gz")]
    [InlineData("docs/Dockerfile")]
    public void An_unknown_or_missing_name_draws_the_plain_page(string? fileName)
    {
        Assert.Equal(FileTypeKind.File, FileTypeIcon.KindFor(fileName));
    }

    [Theory]
    [InlineData("a.cs", "code")]
    [InlineData("a.json", "json")]
    [InlineData("a.md", "text")]
    [InlineData("a.svg", "image")]
    [InlineData("a.yml", "config")]
    [InlineData("a.ps1", "terminal")]
    [InlineData(null, "file")]
    public void Every_drawing_is_an_outline_on_the_icon_grid(string? fileName, string kind)
    {
        using var context = new BunitContext();

        var svg = context.Render<FileTypeIcon>(parameters => parameters.Add(icon => icon.FileName, fileName)).Find("svg");

        Assert.Equal(kind, svg.GetAttribute("data-file-type"));
        Assert.Equal("0 0 24 24", svg.GetAttribute("viewBox"));
        Assert.Equal("none", svg.GetAttribute("fill"));
        Assert.Equal("currentColor", svg.GetAttribute("stroke"));
        Assert.Equal("2", svg.GetAttribute("stroke-width"));
        Assert.Equal("16", svg.GetAttribute("width"));
        Assert.Equal("16", svg.GetAttribute("height"));
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Equal("false", svg.GetAttribute("focusable"));
        Assert.NotEmpty(svg.Children);
        // Not even whitespace: the glyph sits inside a row whose text is its label.
        Assert.Equal(string.Empty, svg.TextContent);

        // No shape paints itself: the ink is the host's.
        foreach (var shape in svg.Children)
        {
            Assert.Null(shape.GetAttribute("fill"));
            Assert.Null(shape.GetAttribute("stroke"));
        }
    }

    [Fact]
    public void The_folder_is_an_outline_on_the_icon_grid_hidden_from_assistive_technology()
    {
        using var context = new BunitContext();

        var svg = context.Render<FolderIcon>(parameters => parameters
            .Add(icon => icon.CssClass, "tree__icon")
            .Add(icon => icon.TestId, "folder")).Find("svg");

        Assert.Equal("0 0 24 24", svg.GetAttribute("viewBox"));
        Assert.Equal("none", svg.GetAttribute("fill"));
        Assert.Equal("currentColor", svg.GetAttribute("stroke"));
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Equal("false", svg.GetAttribute("focusable"));
        Assert.Contains("folder-icon", svg.ClassList);
        Assert.Contains("tree__icon", svg.ClassList);
        Assert.Equal("folder", svg.GetAttribute("data-testid"));
    }
}
