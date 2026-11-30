using Backlog.SharedKernel.Storage;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// Where a path on this machine really is, and how two paths compare here: the file system's
/// own rule for case, and every link on the way — a junction, a symbolic link to a folder or a
/// file, a chain of them, a relative one — followed to the file it leads to, so a check that a
/// file sits inside a folder judges the file and not its spelling.
/// </summary>
public sealed class LocalPathsTests : IDisposable
{
    private readonly TemporaryDirectory _root = new("backlog-local-paths");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Paths_compare_by_the_file_systems_own_rule_for_case()
    {
        var ignoresCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        Assert.Equal(ignoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal, LocalPaths.Comparison);
        Assert.Equal(ignoresCase, LocalPaths.Comparer.Equals("Shots/Board.png", "shots/board.png"));
        Assert.True(LocalPaths.Comparer.Equals("shots/board.png", "shots/board.png"));
    }

    [Fact]
    public void A_file_reached_without_a_link_is_its_own_real_path()
    {
        var file = File("shots", "board.png");

        Assert.Equal(file, LocalPaths.RealPath(file));
    }

    [Fact]
    public void A_file_reached_through_a_linked_folder_is_the_file_in_the_folder_it_leads_to()
    {
        var file = File("elsewhere", "board.png");
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("linked", "board.png")));
    }

    [Fact]
    public void A_chain_of_linked_folders_is_followed_to_its_end()
    {
        var file = File("end", "board.png");
        DirectoryLinks.Create(_root.Combine("middle"), _root.Combine("end"));
        DirectoryLinks.Create(_root.Combine("start"), _root.Combine("middle"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("start", "board.png")));
    }

    [Fact]
    public void A_link_inside_a_linked_folder_is_followed_too()
    {
        var file = File("deep", "board.png");
        Directory.CreateDirectory(_root.Combine("outer"));
        DirectoryLinks.Create(_root.Combine("outer", "inner"), _root.Combine("deep"));
        DirectoryLinks.Create(_root.Combine("top"), _root.Combine("outer"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("top", "inner", "board.png")));
    }

    /// <summary>A relative link leads from the folder it sits in. Only a symbolic link can be
    /// relative; skipped where this machine will not make one without elevation.</summary>
    [Fact]
    public void A_relative_link_leads_from_the_folder_it_sits_in()
    {
        var file = File("elsewhere", "board.png");
        Directory.CreateDirectory(_root.Combine("shots"));
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("shots", "linked"), Path.Combine("..", "elsewhere"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("shots", "linked", "board.png")));
    }

    /// <summary>Skipped where this machine will not make a file link without elevation.</summary>
    [Fact]
    public void A_file_link_is_the_file_it_leads_to()
    {
        var file = File("elsewhere", "secret.key");
        Directory.CreateDirectory(_root.Combine("shots"));
        DirectoryLinks.CreateFileLinkOrSkip(_root.Combine("shots", "board.png"), file);

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("shots", "board.png")));
    }

    [Fact]
    public void Links_that_lead_to_each_other_have_no_real_path()
    {
        DirectoryLinks.Create(_root.Combine("ping"), _root.Combine("pong"));
        DirectoryLinks.Create(_root.Combine("pong"), _root.Combine("ping"));

        Assert.Null(LocalPaths.RealPath(_root.Combine("ping", "board.png")));
    }

    [Fact]
    public void A_missing_file_has_no_real_path()
    {
        Assert.Null(LocalPaths.RealPath(_root.Combine("shots", "gone.png")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("shots/board.png")]
    [InlineData("../board.png")]
    public void A_path_that_is_not_fully_qualified_has_no_real_path(string path)
    {
        Assert.Null(LocalPaths.RealPath(path));
    }

    /// <summary>A link to a network share is never followed: looking at the share would hand it
    /// this machine's credentials. Windows only; skipped where this machine will not make a
    /// symbolic link without elevation, or offers no share.</summary>
    [Fact]
    public void A_link_to_a_network_share_has_no_real_path()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        // This machine's own drive, as a share: a file that is really there, so only refusing the
        // link answers null.
        var file = File("elsewhere", "board.png");
        var share = @"\\localhost\" + file[0] + "$" + Path.GetDirectoryName(file)![2..];
        if (!Directory.Exists(share)) Assert.Skip("This machine does not offer its own drive as a share.");
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("share"), share);

        Assert.Null(LocalPaths.RealPath(_root.Combine("share", "board.png")));
    }

    /// <summary>A path on a network share handed in is never walked: looking at it would hand the
    /// share this machine's credentials. Windows only; skipped where this machine offers no share
    /// of its own drive.</summary>
    [Fact]
    public void A_path_on_a_network_share_has_no_real_path()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        var file = File("elsewhere", "board.png");
        var shared = @"\\localhost\" + file[0] + "$" + file[2..];
        if (!System.IO.File.Exists(shared)) Assert.Skip("This machine does not offer its own drive as a share.");

        Assert.Null(LocalPaths.RealPath(shared));
    }

    private string File(string folder, string name)
    {
        Directory.CreateDirectory(_root.Combine(folder));
        var path = _root.Combine(folder, name);
        System.IO.File.WriteAllBytes(path, [1]);
        return path;
    }
}
