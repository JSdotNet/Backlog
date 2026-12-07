using Backlog.SharedKernel.Devbook;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// What a review folder may be (local ADR 0077 §1): a path inside the repository,
/// outside its devbook and backlog folder, spelled one way — the requirement
/// <c>.devbook/domain/devbook/requirements.md#requirement-a-review-folder-is-a-path-inside-the-repository</c>
/// and its four scenarios.
/// </summary>
public sealed class ReviewFolderPathTests
{
    [Theory]
    [InlineData(@"defaults\guides\", "defaults/guides")]
    [InlineData("defaults/", "defaults")]
    [InlineData("  docs/review  ", "docs/review")]
    [InlineData("defaults", "defaults")]
    [InlineData(".github/docs", ".github/docs")]
    public void A_path_inside_the_repository_is_saved_with_forward_slashes_and_no_trailing_slash(string input, string expected)
    {
        Assert.True(ReviewFolderPath.TryNormalize(input, [], out var path, out var reason));

        Assert.Equal(expected, path);
        Assert.Null(reason);
    }

    [Theory]
    [InlineData("../other-repo/docs")]
    [InlineData("defaults/../../other")]
    [InlineData("./defaults")]
    [InlineData("defaults/./guides")]
    [InlineData("defaults//guides")]
    public void A_path_with_a_dot_dot_dot_or_empty_segment_is_refused(string input) =>
        AssertRefused(input, "A review folder is a path inside the repository: it cannot have a '.', '..' or empty part.");

    [Theory]
    [InlineData("/defaults")]
    [InlineData(@"\defaults")]
    [InlineData(@"C:\repos\app-defaults\defaults")]
    [InlineData("C:defaults")]
    [InlineData("//server/share/defaults")]
    public void An_absolute_or_rooted_path_is_refused(string input) =>
        AssertRefused(input, "A review folder is a path inside the repository, not an absolute one.");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("/")]
    [InlineData(".")]
    public void The_repository_itself_is_refused(string? input) =>
        Assert.False(ReviewFolderPath.TryNormalize(input, [], out _, out _));

    [Fact]
    public void An_empty_path_names_the_repository_itself() =>
        AssertRefused("  ", "Name a folder inside the repository, not the repository itself.");

    [Theory]
    [InlineData(".devbook")]
    [InlineData(".devbook/arc42")]
    [InlineData(@".Devbook\domain\devbook")]
    [InlineData(".arc42")]
    [InlineData(".arc42/adr")]
    [InlineData(".domain")]
    [InlineData(".tech")]
    [InlineData(".design")]
    [InlineData(".ai")]
    public void A_folder_of_the_devbook_is_refused(string input) =>
        AssertRefused(input, "That folder is already part of the devbook.");

    [Theory]
    [InlineData(".backlog")]
    [InlineData(".backlog/work")]
    public void The_backlog_folder_is_refused(string input) =>
        AssertRefused(input, "That folder is the backlog's own.");

    [Theory]
    [InlineData(".git")]
    [InlineData(".git/hooks")]
    [InlineData("defaults/.git")]
    [InlineData("defaults/.GIT/x")]
    public void A_folder_the_devbook_never_reads_is_refused(string input) =>
        AssertRefused(input, "The devbook never reads '.git'.");

    [Theory]
    [InlineData("Defaults")]
    [InlineData(@"defaults\")]
    [InlineData("DEFAULTS/")]
    public void A_folder_the_repository_already_lists_is_refused_in_any_case(string input) =>
        AssertRefused(input, "That folder is already listed.", existing: ["defaults"]);

    [Fact]
    public void A_folder_beside_or_inside_a_listed_one_is_not_a_duplicate()
    {
        Assert.True(ReviewFolderPath.TryNormalize("defaults/guides", ["defaults"], out var inside, out _));
        Assert.True(ReviewFolderPath.TryNormalize("defaults-old", ["defaults"], out var beside, out _));

        Assert.Equal("defaults/guides", inside);
        Assert.Equal("defaults-old", beside);
    }

    [Fact]
    public void A_folder_whose_name_only_starts_like_the_devbook_is_accepted()
    {
        Assert.True(ReviewFolderPath.TryNormalize(".devbooks", [], out var path, out _));

        Assert.Equal(".devbooks", path);
    }

    [Theory]
    [InlineData("defaults", "defaults/guides/setup.md", true)]
    [InlineData("defaults", @"Defaults\guides\setup.md", true)]
    [InlineData("defaults", "defaults", false)]
    [InlineData("defaults", "defaults-old/setup.md", false)]
    [InlineData("defaults/guides", "defaults/setup.md", false)]
    public void A_file_is_inside_a_review_folder_only_under_its_whole_segments(string folder, string file, bool inside) =>
        Assert.Equal(inside, ReviewFolderPath.Contains(folder, file));

    [Theory]
    [InlineData("defaults", "defaults/guides/setup.md", "guides/setup.md")]
    [InlineData(" defaults/ ", @"Defaults\guides\setup.md", "guides/setup.md")]
    [InlineData("defaults/guides", "/defaults/guides/setup.md", "setup.md")]
    [InlineData("defaults", "defaults-old/setup.md", null)]
    [InlineData("defaults", "defaults", null)]
    public void The_path_inside_a_review_folder_is_read_from_both_spellings(string folder, string file, string? within) =>
        Assert.Equal(within, ReviewFolderPath.Within(folder, file));

    [Theory]
    [InlineData("defaults", "Defaults/", true)]
    [InlineData("defaults/guides", @" defaults\guides\ ", true)]
    [InlineData("defaults", "defaults/guides", false)]
    [InlineData("defaults", "", false)]
    [InlineData("", null, false)]
    public void Two_spellings_name_the_same_folder_without_regard_to_case_or_separators(string? a, string? b, bool same) =>
        Assert.Equal(same, ReviewFolderPath.Same(a, b));

    private static void AssertRefused(string? input, string expected, IReadOnlyCollection<string>? existing = null)
    {
        Assert.False(ReviewFolderPath.TryNormalize(input, existing ?? [], out var path, out var reason));

        Assert.Null(path);
        Assert.Equal(expected, reason);
    }
}
