using Backlog.SharedKernel.Devbook;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// The conventional spelling of a devbook path, in the kernel so that a context
/// beside Devbook can compare a path the way Devbook does without referencing it
/// (local ADR 0092 §7): the devbook layout's <c>.devbook/&lt;folder&gt;/</c> becomes
/// the root layout's <c>.&lt;folder&gt;/</c>, and anything else only loses its
/// backslashes and its leading <c>./</c>.
/// </summary>
public class DevbookPathsTests
{
    [Theory]
    [InlineData(".devbook/arc42/05.md", ".arc42/05.md")]
    [InlineData("./.devbook/domain/x.md", ".domain/x.md")]
    [InlineData(".devbook/architecture/05.md", ".arc42/05.md")]
    [InlineData(".devbook\\Architecture\\adr\\0001.md", ".arc42/adr/0001.md")]
    [InlineData(".devbook/architecture", ".arc42")]
    [InlineData(".devbook/architecture-notes/x.md", ".devbook/architecture-notes/x.md")]
    [InlineData("architecture/x.md", "architecture/x.md")]
    [InlineData(".devbook/_meta/x", ".devbook/_meta/x")]
    [InlineData(".devbook\\tech\\shared.md", ".tech/shared.md")]
    [InlineData("work/standup.md", "work/standup.md")]
    public void A_devbook_layout_path_reads_in_the_root_layouts_spelling(string path, string expected) =>
        Assert.Equal(expected, DevbookPaths.ConventionalPath(path));

    [Theory]
    [InlineData("./.github\\copilot-instructions.md", ".github/copilot-instructions.md")]
    [InlineData("/.claude/rules/x.md", ".claude/rules/x.md")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Normalizing_keeps_the_dot_of_a_dot_folder(string? path, string expected) =>
        Assert.Equal(expected, DevbookPaths.NormalizeKeepingDotFolder(path));

    [Fact]
    public void The_devbook_folders_are_the_five_in_the_generators_order() =>
        Assert.Equal(["arc42", "domain", "tech", "design", "ai"], DevbookPaths.FolderNames);

    [Theory]
    [InlineData("arc42", new[] { "architecture", "arc42" })]
    [InlineData("architecture", new[] { "architecture", "arc42" })]
    [InlineData("domain", new[] { "domain" })]
    public void The_architecture_folder_is_read_first_under_its_current_name(string area, string[] expected) =>
        Assert.Equal(expected, DevbookPaths.FolderSpellings(area));

    [Theory]
    [InlineData("arc42", "architecture", true)]
    [InlineData("Architecture", "arc42", true)]
    [InlineData("domain", "domain", true)]
    [InlineData("domain", "arc42", false)]
    [InlineData(null, "arc42", false)]
    public void The_two_architecture_names_are_one_area(string? left, string? right, bool same) =>
        Assert.Equal(same, DevbookPaths.SameArea(left, right));

    /// <summary>A record's state is keyed by a digest of its path, so only the folder's name
    /// is folded and the layout is kept.</summary>
    [Theory]
    [InlineData(".devbook/architecture/adr/0001-x.md", ".devbook/arc42/adr/0001-x.md")]
    [InlineData(".devbook/arc42/adr/0001-x.md", ".devbook/arc42/adr/0001-x.md")]
    [InlineData(".arc42/adr/0001-x.md", ".arc42/adr/0001-x.md")]
    [InlineData("docs/architecture/adr/0001-x.md", "docs/architecture/adr/0001-x.md")]
    public void A_record_keeps_its_key_when_the_folder_is_renamed(string path, string expected) =>
        Assert.Equal(expected, DevbookPaths.RecordKeyPath(path));
}
