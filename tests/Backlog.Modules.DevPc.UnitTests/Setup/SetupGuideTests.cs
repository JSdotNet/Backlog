using System.Text.Json.Nodes;
using Backlog.Tests;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The setup guide in the app (.devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app): a row's
/// guide heading finds its part of the guide, a heading that is gone finds nothing, a step's troubleshooting is
/// the problems its part links to, and the Guide page splits the parts by who does them.
/// </summary>
public sealed class SetupGuideTests
{
    private const string Guide = """
        # Developer PC setup

        Intro before the first part.

        ## Windows

        ### Create a Dev Drive

        - Open Disks & volumes.
        - Create a Dev Drive.

        ### Install Docker Desktop

        ```powershell
        # not a heading: a comment in a fenced block
        .\scripts\install-dockerdesktop.ps1
        ```

        When it fails, see [docker run hello-world fails](#docker-run-hello-world-fails) or [Missing](#not-in-this-guide).

        ### Move Docker's disk image to the Dev Drive

        Set the disk image location.

        ## Problems

        ### docker run hello-world fails

        - Start Docker Desktop.

        ## References

        - A link.
        """;

    [Theory]
    [InlineData("Create a Dev Drive")]
    [InlineData("create a dev drive")]
    [InlineData("  Create  a Dev   Drive ")]
    [InlineData("Move Docker\u2019s disk image to the Dev Drive")]
    public void A_rows_heading_finds_its_part_of_the_guide(string heading)
    {
        var section = SetupGuide.Parse(Guide).Find(heading);

        Assert.NotNull(section);
        Assert.Equal(3, section.Level);
    }

    [Fact]
    public void The_part_is_the_text_under_the_heading_up_to_the_next_heading()
    {
        var section = SetupGuide.Parse(Guide).Find("Create a Dev Drive");

        Assert.Equal("- Open Disks & volumes.\n- Create a Dev Drive.", section!.Body);
    }

    [Fact]
    public void A_hash_line_inside_a_fenced_block_is_not_a_heading()
    {
        var guide = SetupGuide.Parse(Guide);

        Assert.Null(guide.Find("not a heading: a comment in a fenced block"));
        Assert.Contains("install-dockerdesktop.ps1", guide.Find("Install Docker Desktop")!.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Install Docker Compose")]
    [InlineData("")]
    [InlineData(null)]
    public void A_heading_that_is_gone_finds_no_part_and_no_troubleshooting(string? heading)
    {
        var guide = SetupGuide.Parse(Guide);

        Assert.Null(guide.Find(heading));
        Assert.Empty(guide.ProblemsFor(heading));
    }

    [Fact]
    public void A_failed_steps_troubleshooting_is_the_problems_its_part_links_to()
    {
        var problems = SetupGuide.Parse(Guide).ProblemsFor("Install Docker Desktop");

        Assert.Equal(["docker run hello-world fails"], problems.Select(problem => problem.Heading));
    }

    [Fact]
    public void A_step_that_links_to_no_problem_has_no_troubleshooting()
    {
        Assert.Empty(SetupGuide.Parse(Guide).ProblemsFor("Create a Dev Drive"));
    }

    [Fact]
    public void A_link_outside_when_it_fails_see_is_not_troubleshooting()
    {
        var guide = SetupGuide.Parse("""
            ## Install the video tools

            A setup run installs the plugin itself ([below](#install-the-plugins)).

            ## Install the plugins

            Run the setup.
            """);

        Assert.Equal(["install-the-plugins"], guide.Find("Install the video tools")!.Links);
        Assert.Empty(guide.ProblemsFor("Install the video tools"));
        Assert.Empty(guide.Outline([]).Problems);
    }

    [Fact]
    public void The_guides_part_on_the_video_tools_has_no_troubleshooting()
    {
        var guide = SetupGuide.Parse(File.ReadAllText(RepositoryRoot.File(".tools", SetupGuide.FileName)));

        Assert.NotNull(guide.Find("Install the tools for watching videos"));
        Assert.Empty(guide.ProblemsFor("Install the tools for watching videos"));
    }

    [Theory]
    [InlineData("## Use C#", "Use C#")]
    [InlineData("## Install Git ##", "Install Git")]
    public void A_closing_run_of_hashes_is_not_part_of_the_heading(string line, string heading)
    {
        Assert.Equal(heading, Assert.Single(SetupGuide.Parse(line).Sections).Heading);
    }

    [Theory]
    [InlineData("Move Docker's disk image to the Dev Drive", "move-dockers-disk-image-to-the-dev-drive")]
    [InlineData("install-herdr says sh is not on PATH", "install-herdr-says-sh-is-not-on-path")]
    [InlineData("Turn on the Windows features for WSL 2", "turn-on-the-windows-features-for-wsl-2")]
    public void A_headings_anchor_is_the_one_GitHub_gives_it(string heading, string anchor)
    {
        Assert.Equal(anchor, SetupGuide.AnchorOf(heading));
    }

    [Fact]
    public void The_guide_page_splits_the_parts_by_who_does_them()
    {
        var outline = SetupGuide.Parse(Guide).Outline(
        [
            Row("dev-drive", "Create a Dev Drive", byHand: true),
            Row("docker", "Install Docker Desktop", byHand: false),
            Row("docker-disk", "Move Docker's disk image to the Dev Drive", byHand: true),
            Row("gone", "A heading the guide no longer has", byHand: true)
        ]);

        Assert.Equal(["Create a Dev Drive", "Move Docker's disk image to the Dev Drive"], outline.ByPerson.Select(section => section.Heading));
        Assert.Equal(["Install Docker Desktop"], outline.ByApp.Select(section => section.Heading));
        Assert.Equal(["docker run hello-world fails"], outline.Problems.Select(section => section.Heading));
        Assert.Equal(["Developer PC setup", "References"], outline.Other.Select(section => section.Heading));
    }

    /// <summary>An extension is not installable while VS Code is not there; the app still installs it.</summary>
    [Fact]
    public void A_part_is_the_apps_whatever_this_pc_can_install_now()
    {
        var extension = Row("csharp", "Install Docker Desktop", byHand: false) with { Installable = false, InstalledByApp = true };

        var outline = SetupGuide.Parse(Guide).Outline([extension]);

        Assert.Equal(["Install Docker Desktop"], outline.ByApp.Select(section => section.Heading));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_part_a_script_does_is_the_apps_though_a_check_only_row_names_it_too(bool checkFirst)
    {
        var script = Row("caches", "Install Docker Desktop", byHand: true) with
        {
            Source = "command",
            Setup = new DevToolSetupStep([], NeedsAdmin: false, NeedsRestart: false, "caches.ps1", null, "Install Docker Desktop")
        };
        var check = Row("nuget-cache", "Install Docker Desktop", byHand: true) with { Source = "command" };

        var outline = SetupGuide.Parse(Guide).Outline(checkFirst ? [check, script] : [script, check]);

        Assert.Equal(["Install Docker Desktop"], outline.ByApp.Select(section => section.Heading));
    }

    [Fact]
    public void A_part_a_manual_row_names_stays_the_persons_beside_a_script()
    {
        var script = Row("check", "Install Docker Desktop", byHand: true) with
        {
            Setup = new DevToolSetupStep([], NeedsAdmin: false, NeedsRestart: false, "check.ps1", null, "Install Docker Desktop")
        };
        var manual = Row("first-run", "Install Docker Desktop", byHand: true) with { ConfirmedByHand = true };

        var outline = SetupGuide.Parse(Guide).Outline([script, manual]);

        Assert.Equal(["Install Docker Desktop"], outline.ByPerson.Select(section => section.Heading));
    }

    /// <summary>Nothing installs such a server, yet the setup run registers it by its command.</summary>
    [Fact]
    public void A_part_an_mcp_server_names_is_the_apps()
    {
        var server = Row("aspire", "Install Docker Desktop", byHand: true) with { Key = "mcp:aspire", Kind = DevToolKind.McpServer };

        var outline = SetupGuide.Parse(Guide).Outline([server]);

        Assert.Empty(outline.ByPerson);
        Assert.Equal(["Install Docker Desktop"], outline.ByApp.Select(section => section.Heading));
    }

    [Fact]
    public void Every_guide_heading_the_tool_list_names_is_in_the_guide()
    {
        var guide = SetupGuide.Parse(File.ReadAllText(RepositoryRoot.File(".tools", SetupGuide.FileName)));
        var list = JsonNode.Parse(File.ReadAllText(RepositoryRoot.File(".tools", "ai-tools.json")))!;

        var named = list.AsObject()
            .Select(pair => pair.Value)
            .OfType<JsonArray>()
            .SelectMany(rows => rows.OfType<JsonObject>())
            .Select(row => row["guideHeading"]?.GetValue<string>())
            .OfType<string>()
            .Distinct()
            .ToList();

        Assert.NotEmpty(named);
        Assert.All(named, heading => Assert.True(guide.Find(heading) is not null, $"The guide has no heading \"{heading}\"."));
    }

    [Fact]
    public void Every_link_inside_the_guide_reaches_one_of_its_headings()
    {
        var guide = SetupGuide.Parse(File.ReadAllText(RepositoryRoot.File(".tools", SetupGuide.FileName)));

        var links = guide.Sections.SelectMany(section => section.Links).Distinct().ToList();

        Assert.NotEmpty(links);
        Assert.All(links, anchor => Assert.True(guide.FindAnchor(anchor) is not null, $"No heading has the anchor #{anchor}."));
    }

    private static DevToolInfo Row(string id, string heading, bool byHand) =>
        new($"app:{id}", DevToolKind.Application, id, byHand ? "manual" : "winget", ConfiguredEnabled: true, Installed: false, "not installed", "1.0", "Not installed")
        {
            Hosts = DevToolHosts.None,
            Installable = !byHand,
            Setup = new DevToolSetupStep([], NeedsAdmin: false, NeedsRestart: false, null, null, heading)
        };
}
